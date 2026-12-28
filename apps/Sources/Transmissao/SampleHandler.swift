import AudioToolbox
import CoreMedia
import Foundation
import Protocolo
import ReplayKit

/// Recebe do iOS o som dos outros apps durante a Transmissão de Tela. O vídeo é ignorado.
@objc(SampleHandler)
final class SampleHandler: RPBroadcastSampleHandler {
    private var conexao: Conexao?
    private let quadros = 240

    override func broadcastStarted(withSetupInfo setupInfo: [String: NSObject]?) {
        guard let d = Destino(Destino.salvo) else {
            erro("Abra o app Som do Celular e leia o QR Code do PC antes de transmitir.")
            return
        }
        let c = Conexao(d)
        c.aoResponder = { [weak self] r in
            if r.outraFonte { self?.erro("Outro aparelho assumiu o som no PC.") }
        }
        c.iniciar()
        conexao = c
    }

    override func broadcastFinished() {
        conexao?.enviar(.fim, taxa: 48000)
        conexao?.encerrar()
        conexao = nil
    }

    private func erro(_ texto: String) {
        finishBroadcastWithError(NSError(domain: "SomDoCelular", code: 1, userInfo: [NSLocalizedDescriptionKey: texto]))
    }

    override func processSampleBuffer(_ s: CMSampleBuffer, with tipo: RPSampleBufferType) {
        guard tipo == .audioApp, let c = conexao,
              let f = CMSampleBufferGetFormatDescription(s),
              let a = CMAudioFormatDescriptionGetStreamBasicDescription(f)?.pointee,
              a.mFormatID == kAudioFormatLinearPCM, a.mSampleRate >= 8000 else { return }
        var bloco: CMBlockBuffer?
        let lista = AudioBufferList.allocate(maximumBuffers: 2)
        defer { free(lista.unsafeMutablePointer) }
        guard CMSampleBufferGetAudioBufferListWithRetainedBlockBuffer(
            s, bufferListSizeNeededOut: nil, bufferListOut: lista.unsafeMutablePointer,
            bufferListSize: AudioBufferList.sizeInBytes(maximumBuffers: 2),
            blockBufferAllocator: nil, blockBufferMemoryAllocator: nil,
            flags: 0, blockBufferOut: &bloco) == noErr else { return }

        let pcm = estereo16(lista, a, CMSampleBufferGetNumSamples(s))
        let taxa = UInt32(a.mSampleRate)
        let ms = UInt32(pcm.count / 4) * 1000 / taxa + 1
        var i = 0
        while i < pcm.count {
            let fim = min(i + quadros * 4, pcm.count)
            c.enviar(.audio, pcm: pcm.subdata(in: i..<fim), taxa: taxa, blocoMs: ms)
            i = fim
        }
    }

    /// O iOS costuma entregar PCM 16 bits big-endian; aqui tudo vira 16 bits little-endian estéreo.
    private func estereo16(_ l: UnsafeMutableAudioBufferListPointer, _ a: AudioStreamBasicDescription, _ n: Int) -> Data {
        let float = a.mFormatFlags & kAudioFormatFlagIsFloat != 0
        let big = a.mFormatFlags & kAudioFormatFlagIsBigEndian != 0
        let separados = a.mFormatFlags & kAudioFormatFlagIsNonInterleaved != 0
        let canais = Int(a.mChannelsPerFrame), bytes = Int(a.mBitsPerChannel) / 8
        guard canais > 0, l.count > 0, (float && bytes == 4) || (!float && bytes == 2) else { return Data() }

        func amostra(_ canal: Int, _ i: Int) -> Int16 {
            let c = min(canal, canais - 1)
            let b = l[separados ? min(c, l.count - 1) : 0]
            let pos = (separados ? i : i * canais + c) * bytes
            guard let p = b.mData, pos + bytes <= Int(b.mDataByteSize) else { return 0 }
            if float {
                var v = p.loadUnaligned(fromByteOffset: pos, as: UInt32.self)
                if big { v = v.byteSwapped }
                return Int16(max(-1, min(1, Float(bitPattern: v))) * 32767)
            }
            let v = p.loadUnaligned(fromByteOffset: pos, as: Int16.self)
            return big ? v.byteSwapped : v
        }
        var out = Data(count: n * 4)
        out.withUnsafeMutableBytes { d in
            for i in 0..<n {
                d.storeBytes(of: amostra(0, i).littleEndian, toByteOffset: i * 4, as: Int16.self)
                d.storeBytes(of: amostra(1, i).littleEndian, toByteOffset: i * 4 + 2, as: Int16.self)
            }
        }
        return out
    }
}
