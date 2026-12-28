package com.marco3079.somdocelular;

import android.app.Activity;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioPlaybackCaptureConfiguration;
import android.media.AudioRecord;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.net.wifi.WifiManager;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.os.Process;
import java.net.SocketTimeoutException;
import java.net.URI;
import java.util.Locale;

/** Captura o som dos outros apps e envia ao PC enquanto a notificação estiver ativa. */
public final class Transmissao extends Service {
    static final String PARAR = "parar";
    static final int TAXA = 48000, FRAMES = 240; // 5 ms por pacote

    static volatile boolean ativa;
    static volatile String estado = "";

    private volatile boolean rodando;
    private MediaProjection projecao;
    private PowerManager.WakeLock cpu;
    private WifiManager.WifiLock wifi;

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent i, int flags, int id) {
        if (i == null || PARAR.equals(i.getAction())) { encerrar("Parado"); return START_NOT_STICKY; }
        if (rodando) return START_NOT_STICKY;
        startForeground(1, notificacao(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
        try {
            URI destino = Conexao.ler(i.getStringExtra("destino"));
            projecao = getSystemService(MediaProjectionManager.class)
                    .getMediaProjection(i.getIntExtra("codigo", Activity.RESULT_CANCELED), (Intent) i.getParcelableExtra("dados"));
            projecao.registerCallback(new MediaProjection.Callback() {
                @Override public void onStop() { encerrar("Captura encerrada pelo Android"); }
            }, new Handler(Looper.getMainLooper()));
            cpu = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "somdocelular:envio");
            cpu.acquire(12 * 60 * 60 * 1000L);
            wifi = ((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE))
                    .createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "somdocelular");
            wifi.acquire();
            rodando = ativa = true;
            estado = "Conectando…";
            new Thread(() -> capturar(destino), "captura").start();
        } catch (Exception e) {
            encerrar("Não foi possível capturar o som: " + e.getMessage());
        }
        return START_NOT_STICKY;
    }

    private void capturar(URI destino) {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO);
        AudioRecord rec = null;
        String fim = "Parado";
        try (Conexao c = new Conexao(destino)) {
            AudioFormat formato = new AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(TAXA).setChannelMask(AudioFormat.CHANNEL_IN_STEREO).build();
            int min = AudioRecord.getMinBufferSize(TAXA, AudioFormat.CHANNEL_IN_STEREO, AudioFormat.ENCODING_PCM_16BIT);
            rec = new AudioRecord.Builder().setAudioFormat(formato)
                    .setBufferSizeInBytes(Math.max(min, FRAMES * 4 * 2))
                    .setAudioPlaybackCaptureConfig(new AudioPlaybackCaptureConfiguration.Builder(projecao)
                            .addMatchingUsage(AudioAttributes.USAGE_MEDIA)
                            .addMatchingUsage(AudioAttributes.USAGE_GAME)
                            .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN).build())
                    .build();
            rec.startRecording();
            Thread ouvir = new Thread(() -> ouvir(c), "respostas");
            ouvir.start();
            short[] pcm = new short[FRAMES * 2];
            while (rodando) {
                int n = rec.read(pcm, 0, pcm.length);
                if (n < 0) throw new IllegalStateException("captura interrompida (" + n + ")");
                try {
                    c.enviar(Conexao.AUDIO, pcm, n, TAXA);
                } catch (java.io.IOException e) {
                    estado = "Sem conexão com o PC. Tentando de novo…"; // o Wi-Fi pode voltar
                }
            }
            try { c.enviar(Conexao.FIM, pcm, 0, TAXA); } catch (java.io.IOException e) { /* o PC encerra sozinho em 3 s */ }
        } catch (SecurityException e) {
            fim = "Falta a permissão de áudio para capturar o som.";
        } catch (Exception e) {
            fim = "Erro: " + e.getMessage();
        } finally {
            if (rec != null) rec.release();
            if (rodando) encerrar(fim);
        }
    }

    private void ouvir(Conexao c) {
        while (rodando) {
            try {
                Conexao.Resposta r = c.receber();
                if (r.tipo == Conexao.OUTRA_FONTE) { encerrar("Outro aparelho assumiu o som"); return; }
                estado = String.format(Locale.ROOT, "Tocando no PC\nRede %.0f ms · buffer %.0f ms · saída %.0f ms", r.idaVolta / 2, r.buffer, r.saida);
            } catch (SocketTimeoutException e) {
                estado = "O PC não responde. Confira se o programa está aberto e na mesma rede.";
            } catch (Exception e) {
                if (!rodando) return;
                try { Thread.sleep(500); } catch (InterruptedException x) { return; }
            }
        }
    }

    private synchronized void encerrar(String motivo) {
        rodando = ativa = false;
        estado = motivo;
        if (projecao != null) { MediaProjection p = projecao; projecao = null; p.stop(); }
        if (cpu != null && cpu.isHeld()) cpu.release();
        if (wifi != null && wifi.isHeld()) wifi.release();
        stopForeground(STOP_FOREGROUND_REMOVE);
        stopSelf();
    }

    @Override public void onDestroy() { if (rodando) encerrar("Parado"); }

    private Notification notificacao() {
        getSystemService(NotificationManager.class).createNotificationChannel(
                new NotificationChannel("envio", "Transmissão", NotificationManager.IMPORTANCE_LOW));
        PendingIntent parar = PendingIntent.getService(this, 1, new Intent(this, Transmissao.class).setAction(PARAR), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent abrir = PendingIntent.getActivity(this, 2, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, "envio").setSmallIcon(R.drawable.ic_barras)
                .setContentTitle("Enviando o som para o PC").setContentIntent(abrir).setOngoing(true)
                .addAction(new Notification.Action.Builder(null, "Parar", parar).build()).build();
    }
}
