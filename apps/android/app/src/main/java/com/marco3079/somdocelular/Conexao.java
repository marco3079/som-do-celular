package com.marco3079.somdocelular;

import java.io.Closeable;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetSocketAddress;
import java.net.URI;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

/** Protocolo UDP do PC: cabeçalho de 16 bytes, PCM e 8 bytes de HMAC-SHA256. */
final class Conexao implements Closeable {
    static final int AUDIO = 1, FIM = 3, TESTE = 5, TOCANDO = 2, OUTRA_FONTE = 4;

    /** Lê somdocelular://ip:porta/#codigo ou https://ip:porta/#codigo. Devolve null se for inválido. */
    static URI ler(String texto) {
        try {
            URI u = new URI(texto.trim());
            boolean esquema = "somdocelular".equals(u.getScheme()) || "https".equals(u.getScheme());
            if (!esquema || u.getHost() == null || u.getPort() <= 0) return null;
            return u.getFragment() == null || u.getFragment().length() < 16 ? null : u;
        } catch (Exception e) {
            return null;
        }
    }

    private final DatagramSocket socket = new DatagramSocket();
    private final Mac macEnvio, macResposta;
    private final int sessao;
    private final long[] enviadoEm = new long[1024];
    private int seq;

    Conexao(URI u) throws Exception {
        SecretKeySpec chave = new SecretKeySpec(u.getFragment().getBytes(StandardCharsets.US_ASCII), "HmacSHA256");
        macEnvio = Mac.getInstance("HmacSHA256");
        macEnvio.init(chave);
        macResposta = Mac.getInstance("HmacSHA256");
        macResposta.init(chave);
        sessao = new java.security.SecureRandom().nextInt();
        socket.connect(new InetSocketAddress(u.getHost(), u.getPort()));
        socket.setTrafficClass(0xB8); // prioridade de voz no Wi-Fi
        socket.setSoTimeout(1500);
    }

    synchronized void enviar(int tipo, short[] pcm, int amostras, int taxa) throws Exception {
        byte[] b = new byte[24 + amostras * 2];
        ByteBuffer bb = ByteBuffer.wrap(b).order(ByteOrder.LITTLE_ENDIAN);
        bb.put((byte) 'S').put((byte) 'C').put((byte) 1).put((byte) tipo).putInt(sessao).putInt(++seq).putInt(taxa);
        for (int i = 0; i < amostras; i++) bb.putShort(pcm[i]);
        macEnvio.update(b, 0, b.length - 8);
        System.arraycopy(macEnvio.doFinal(), 0, b, b.length - 8, 8);
        enviadoEm[seq & 1023] = System.nanoTime();
        socket.send(new DatagramPacket(b, b.length));
    }

    static final class Resposta {
        int tipo;
        float idaVolta, buffer, saida;
    }

    /** Espera uma resposta válida; lança SocketTimeoutException se o PC não responder. */
    Resposta receber() throws Exception {
        byte[] b = new byte[64];
        while (true) {
            DatagramPacket p = new DatagramPacket(b, b.length);
            socket.receive(p);
            if (p.getLength() != 24 || b[0] != 'S' || b[1] != 'C') continue;
            macResposta.update(b, 0, 16);
            if (!Arrays.equals(Arrays.copyOf(macResposta.doFinal(), 8), Arrays.copyOfRange(b, 16, 24))) continue;
            ByteBuffer bb = ByteBuffer.wrap(b).order(ByteOrder.LITTLE_ENDIAN);
            if (bb.getInt(4) != sessao) continue;
            Resposta r = new Resposta();
            r.tipo = b[3];
            r.idaVolta = (System.nanoTime() - enviadoEm[bb.getInt(8) & 1023]) / 1e6f;
            r.buffer = (bb.getShort(12) & 0xFFFF) / 10f;
            r.saida = (bb.getShort(14) & 0xFFFF) / 10f;
            return r;
        }
    }

    @Override public void close() { socket.close(); }
}
