package com.marco3079.somdocelular;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.graphics.drawable.GradientDrawable;
import android.media.projection.MediaProjectionConfig;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.net.URI;
import java.util.ArrayList;

public final class MainActivity extends Activity {
    private static final int CAPTURA = 1, PERMISSOES = 2;
    private static final int TINTA = 0xFFECEEF3, SUAVE = 0xFFA0A6B4, VERDE = 0xFF5ED6A0, CARTAO = 0xFF2C303C;

    private final Handler relogio = new Handler(Looper.getMainLooper());
    private SharedPreferences dados;
    private EditText endereco;
    private TextView estado;
    private Button botao;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        dados = getSharedPreferences("dados", MODE_PRIVATE);

        LinearLayout tela = new LinearLayout(this);
        tela.setOrientation(LinearLayout.VERTICAL);
        int m = dp(24);
        tela.setPadding(m, m, m, m);
        texto(tela, "Som do Celular", 26, TINTA);
        texto(tela, "Todo o som do celular sai no PC. Abra o programa no PC, leia o QR Code com a câmera e toque em \"Abrir no app\".", 16, SUAVE);

        texto(tela, "Endereço do PC", 14, SUAVE);
        endereco = new EditText(this);
        endereco.setHint("Preenchido pelo QR Code");
        endereco.setSingleLine(true);
        endereco.setTextColor(TINTA);
        endereco.setHintTextColor(SUAVE);
        endereco.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        endereco.setText(dados.getString("destino", ""));
        tela.addView(endereco);

        botao = botao(tela, VERDE, 0xFF0C1A13);
        botao.setOnClickListener(v -> alternar());
        Button testar = botao(tela, CARTAO, TINTA);
        testar.setText("Testar conexão");
        testar.setOnClickListener(v -> testar());

        estado = texto(tela, "", 16, TINTA);
        texto(tela, "Alguns apps, como os de streaming com proteção, não deixam o Android capturar o som deles. Ligações também não são capturadas.", 14, SUAVE);

        ScrollView rolagem = new ScrollView(this);
        rolagem.setFillViewport(true);
        rolagem.addView(tela);
        rolagem.setOnApplyWindowInsetsListener((v, i) -> {
            if (Build.VERSION.SDK_INT >= 30) {
                android.graphics.Insets s = i.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                v.setPadding(s.left, s.top, s.right, s.bottom);
            } else {
                v.setPadding(i.getSystemWindowInsetLeft(), i.getSystemWindowInsetTop(), i.getSystemWindowInsetRight(), i.getSystemWindowInsetBottom());
            }
            return i;
        });
        setContentView(rolagem);
        receberLink(getIntent());
    }

    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); receberLink(i); }

    private void receberLink(Intent i) {
        String s = i == null ? null : i.getDataString();
        if (s == null) return;
        i.setData(null);
        if (Conexao.ler(s) == null) { estado.setText("O link do PC está incompleto. Leia o QR Code de novo."); return; }
        endereco.setText(s);
        dados.edit().putString("destino", s).apply();
        testar();
    }

    @Override protected void onResume() { super.onResume(); relogio.post(atualizar); }
    @Override protected void onPause() { super.onPause(); relogio.removeCallbacks(atualizar); }

    private final Runnable atualizar = new Runnable() {
        @Override public void run() {
            botao.setText(Transmissao.ativa ? "Parar" : "Enviar o som para o PC");
            if (Transmissao.ativa || !Transmissao.estado.isEmpty()) {
                estado.setText(Transmissao.estado);
                if (!Transmissao.ativa) Transmissao.estado = "";
            }
            relogio.postDelayed(this, 400);
        }
    };

    private URI destino() {
        String s = endereco.getText().toString();
        URI u = Conexao.ler(s);
        if (u == null) estado.setText("Leia o QR Code do PC ou cole o endereço completo, com o código no final.");
        else dados.edit().putString("destino", s.trim()).apply();
        return u;
    }

    private void testar() {
        URI u = destino();
        if (u == null || Transmissao.ativa) return;
        estado.setText("Testando…");
        new Thread(() -> {
            String r;
            try (Conexao c = new Conexao(u)) {
                c.enviar(Conexao.TESTE, null, 0, 0);
                r = String.format(java.util.Locale.ROOT, "PC encontrado (resposta em %.0f ms)", c.receber().idaVolta);
            } catch (Exception e) {
                r = "O PC não respondeu. Confira se o programa está aberto, se o Firewall do Windows o permite e se os dois estão na mesma rede.";
            }
            String t = r;
            runOnUiThread(() -> { if (!Transmissao.ativa) estado.setText(t); });
        }).start();
    }

    private void alternar() {
        if (Transmissao.ativa) { startService(new Intent(this, Transmissao.class).setAction(Transmissao.PARAR)); return; }
        if (destino() == null) return;
        ArrayList<String> faltam = new ArrayList<>();
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) faltam.add(Manifest.permission.RECORD_AUDIO);
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
                && !dados.getBoolean("pediuNotificacao", false)) {
            faltam.add(Manifest.permission.POST_NOTIFICATIONS);
            dados.edit().putBoolean("pediuNotificacao", true).apply();
        }
        if (faltam.isEmpty()) pedirCaptura();
        else requestPermissions(faltam.toArray(new String[0]), PERMISSOES);
    }

    @Override public void onRequestPermissionsResult(int pedido, String[] nomes, int[] r) {
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) pedirCaptura();
        else estado.setText("O Android exige a permissão de áudio para capturar o som. O microfone não é usado.");
    }

    private void pedirCaptura() {
        MediaProjectionManager p = getSystemService(MediaProjectionManager.class);
        Intent i = Build.VERSION.SDK_INT >= 34
                ? p.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay())
                : p.createScreenCaptureIntent();
        startActivityForResult(i, CAPTURA);
    }

    @Override protected void onActivityResult(int pedido, int r, Intent i) {
        if (pedido != CAPTURA) return;
        if (r != RESULT_OK || i == null) { estado.setText("Captura cancelada."); return; }
        startForegroundService(new Intent(this, Transmissao.class)
                .putExtra("codigo", r).putExtra("dados", i).putExtra("destino", dados.getString("destino", "")));
    }

    private int dp(int v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    private TextView texto(LinearLayout t, String s, int tam, int cor) {
        TextView v = new TextView(this);
        v.setText(s); v.setTextSize(tam); v.setTextColor(cor);
        v.setPadding(0, dp(12), 0, 0);
        t.addView(v);
        return v;
    }

    private Button botao(LinearLayout t, int fundo, int cor) {
        Button b = new Button(this);
        GradientDrawable g = new GradientDrawable();
        g.setColor(fundo); g.setCornerRadius(dp(10));
        b.setBackground(g); b.setTextColor(cor); b.setAllCaps(false); b.setTextSize(16);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, dp(52));
        p.topMargin = dp(12);
        t.addView(b, p);
        return b;
    }
}
