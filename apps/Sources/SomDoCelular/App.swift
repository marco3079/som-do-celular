import Protocolo
import ReplayKit
import SwiftUI

@main
struct SomDoCelularApp: App {
    var body: some Scene { WindowGroup { Tela().preferredColorScheme(.dark) } }
}

struct Tela: View {
    @State private var endereco = Destino.salvo
    @State private var estado = ""
    @State private var teste: Conexao?
    @State private var rodada = 0

    private let verde = Color(red: 0.37, green: 0.84, blue: 0.63)

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Som do Celular").font(.largeTitle.bold())
                Text("Todo o som do iPhone sai no PC. Abra o programa no PC, leia o QR Code com a câmera e toque em \"Abrir no app\".")
                    .foregroundStyle(.secondary)

                Text("Endereço do PC").font(.subheadline).foregroundStyle(.secondary)
                TextField("Preenchido pelo QR Code", text: $endereco)
                    .textInputAutocapitalization(.never).autocorrectionDisabled().keyboardType(.URL)
                    .padding(12).background(Color(white: 0.16), in: RoundedRectangle(cornerRadius: 10))
                    .onSubmit(testar)

                Button("Testar conexão", action: testar)
                    .frame(maxWidth: .infinity, minHeight: 50)
                    .background(Color(white: 0.2), in: RoundedRectangle(cornerRadius: 10))
                    .foregroundStyle(.white)

                if Destino(Destino.salvo) != nil {
                    HStack(spacing: 12) {
                        BotaoTransmitir().frame(width: 60, height: 60)
                        Text("Toque no círculo e escolha Iniciar Transmissão. Para parar, toque nele de novo.")
                    }
                }
                if !estado.isEmpty { Text(estado).foregroundStyle(verde) }
                Text("O iOS usa a Transmissão de Tela para liberar o som. O app ignora a imagem e envia só o áudio, direto para o seu PC. Alguns apps com proteção e as ligações não são capturados.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            .padding(24)
        }
        .onOpenURL { u in
            endereco = u.absoluteString
            testar()
        }
    }

    /// Também faz o iOS pedir a permissão de rede local, que a extensão não consegue pedir.
    private func testar() {
        guard let d = Destino(endereco) else {
            estado = "Leia o QR Code do PC ou cole o endereço completo, com o código no final."
            return
        }
        Destino.salvo = endereco
        estado = "Testando…"
        teste?.encerrar()
        rodada += 1
        let esta = rodada
        let c = Conexao(d)
        c.aoResponder = { r in
            DispatchQueue.main.async {
                guard esta == rodada else { return }
                estado = "PC encontrado (resposta em \(Int(r.idaVoltaMs)) ms)"
                teste?.encerrar()
                teste = nil
            }
        }
        teste = c
        c.iniciar()
        // Repete por alguns segundos: a pessoa pode estar respondendo ao pedido de rede local.
        for i in 0..<12 {
            DispatchQueue.main.asyncAfter(deadline: .now() + Double(i) * 0.7) {
                guard esta == rodada, teste != nil else { return }
                if i < 11 { teste?.enviar(.teste); return }
                estado = "O PC não respondeu. Confira se o programa está aberto, se os dois estão na mesma rede e se a Rede Local está ativada para este app em Ajustes."
                teste?.encerrar()
                teste = nil
            }
        }
    }
}

/// Botão do sistema que inicia a transmissão já com a nossa extensão escolhida.
struct BotaoTransmitir: UIViewRepresentable {
    func makeUIView(context: Context) -> RPSystemBroadcastPickerView {
        let v = RPSystemBroadcastPickerView(frame: CGRect(x: 0, y: 0, width: 60, height: 60))
        v.preferredExtension = "com.marco3079.somdocelular.transmissao"
        v.showsMicrophoneButton = false
        for b in v.subviews.compactMap({ $0 as? UIButton }) {
            b.imageView?.tintColor = UIColor(red: 0.37, green: 0.84, blue: 0.63, alpha: 1)
            b.accessibilityLabel = "Iniciar ou parar a transmissão"
        }
        return v
    }
    func updateUIView(_ v: RPSystemBroadcastPickerView, context: Context) {}
}
