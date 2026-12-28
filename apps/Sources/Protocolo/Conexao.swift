import CryptoKit
import Foundation
import Network
import Security

/// Endereço do PC lido do QR Code: somdocelular://ip:porta/#codigo
public struct Destino {
    public let host: String, porta: UInt16, codigo: String

    public init?(_ texto: String) {
        guard let u = URLComponents(string: texto.trimmingCharacters(in: .whitespacesAndNewlines)),
              u.scheme == "somdocelular" || u.scheme == "https",
              let h = u.host, !h.isEmpty, let p = u.port, let porta = UInt16(exactly: p),
              let c = u.fragment, c.count >= 16 else { return nil }
        host = h; self.porta = porta; codigo = c
    }

    // Keychain compartilhado: o app grava e a extensão de transmissão lê.
    // Sem indicar o grupo, o iOS usa o primeiro de keychain-access-groups, igual nos dois.
    private static let item: [CFString: Any] = [
        kSecClass: kSecClassGenericPassword,
        kSecAttrService: "SomDoCelular",
        kSecAttrAccount: "destino",
    ]

    public static var salvo: String {
        get {
            var busca = item, r: CFTypeRef?
            busca[kSecReturnData] = true
            guard SecItemCopyMatching(busca as CFDictionary, &r) == errSecSuccess, let d = r as? Data else { return "" }
            return String(decoding: d, as: UTF8.self)
        }
        set {
            SecItemDelete(item as CFDictionary)
            var novo = item
            novo[kSecValueData] = Data(newValue.utf8)
            novo[kSecAttrAccessible] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
            SecItemAdd(novo as CFDictionary, nil)
        }
    }
}

/// Protocolo UDP do PC: cabeçalho de 16 bytes, PCM e 8 bytes de HMAC-SHA256.
public final class Conexao: @unchecked Sendable {
    public enum Tipo: UInt8 { case audio = 1, fim = 3, teste = 5 }
    public struct Resposta { public let outraFonte: Bool, idaVoltaMs: Double }

    private let rede: NWConnection
    private let chave: SymmetricKey
    private let fila = DispatchQueue(label: "rede", qos: .userInteractive)
    private let sessao = UInt32.random(in: 1...UInt32.max)
    private var seq: UInt32 = 0
    private var enviadoEm = [UInt64](repeating: 0, count: 1024)
    public var aoResponder: ((Resposta) -> Void)?

    public init(_ d: Destino) {
        chave = SymmetricKey(data: Data(d.codigo.utf8))
        let p = NWParameters.udp
        p.serviceClass = .interactiveVoice
        rede = NWConnection(host: NWEndpoint.Host(d.host), port: NWEndpoint.Port(rawValue: d.porta)!, using: p)
    }

    public func iniciar() {
        rede.start(queue: fila)
        receber()
    }

    public func enviar(_ tipo: Tipo, pcm: Data = Data(), taxa: UInt32 = 0, blocoMs: UInt32 = 0) {
        fila.async { [self] in
            seq &+= 1
            var b = Data(capacity: 24 + pcm.count)
            b.append(contentsOf: [0x53, 0x43, 1, tipo.rawValue])
            for v in [sessao, seq, taxa | min(blocoMs, 120) << 24] {
                withUnsafeBytes(of: v.littleEndian) { b.append(contentsOf: $0) }
            }
            b.append(pcm)
            b.append(contentsOf: HMAC<SHA256>.authenticationCode(for: b, using: chave).prefix(8))
            enviadoEm[Int(seq & 1023)] = DispatchTime.now().uptimeNanoseconds
            rede.send(content: b, completion: .idempotent)
        }
    }

    /// Envia o que estiver na fila e fecha.
    public func encerrar() {
        fila.asyncAfter(deadline: .now() + 0.2) { [rede] in rede.cancel() }
    }

    private func receber() {
        rede.receiveMessage { [weak self] dados, _, _, erro in
            guard let self else { return }
            if let dados { tratar([UInt8](dados)) }
            if case .cancelled = rede.state { return }
            if erro == nil { receber() }
            else { fila.asyncAfter(deadline: .now() + 0.5) { [weak self] in self?.receber() } }
        }
    }

    private func tratar(_ b: [UInt8]) {
        guard b.count == 24, b[0] == 0x53, b[1] == 0x43 else { return }
        let mac = HMAC<SHA256>.authenticationCode(for: Data(b[0..<16]), using: chave)
        guard Array(mac.prefix(8)) == Array(b[16..<24]), u32(b, 4) == sessao else { return }
        let ns = DispatchTime.now().uptimeNanoseconds &- enviadoEm[Int(u32(b, 8) & 1023)]
        aoResponder?(Resposta(outraFonte: b[3] == 4, idaVoltaMs: Double(ns) / 1e6))
    }

    private func u32(_ b: [UInt8], _ i: Int) -> UInt32 {
        UInt32(b[i]) | UInt32(b[i + 1]) << 8 | UInt32(b[i + 2]) << 16 | UInt32(b[i + 3]) << 24
    }
}
