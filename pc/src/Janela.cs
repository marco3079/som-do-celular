// Janela: a tela principal mostra os modos de uso; cada modo tem sua aba, com a saída no PC à direita.
using System;
using System.Drawing;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SomDoCelular
{
    class MainForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        readonly Player player;
        readonly Server server;
        readonly Config cfg;
        readonly string scheme;
        readonly Bt bt = new Bt();
        readonly Versao versao = new Versao();
        CableInput cable;

        readonly Aba[] tabs = new Aba[4];
        readonly Panel[] pages = new Panel[4]; // início, rede, Bluetooth, cabo
        readonly Cartao outCard = new Cartao();
        readonly Modo[] modes = new Modo[3];
        readonly Label nowText = new Label(), nowInfo = new Label();
        readonly Lista net = new Lista(), dev = new Lista(), input = new Lista(), btList = new Lista();
        readonly LinkLabel link = new LinkLabel(), verText = new LinkLabel();
        readonly Label status = new Label(), stats = new Label(), btText = new Label(), volText = new Label(), bufText = new Label();
        readonly Deslizante vol = new Deslizante(), buf = new Deslizante();
        readonly Botao btGo = new Botao { Primary = true }, refresh = new Botao();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Timer timer = new Timer();
        readonly Font strong = new Font("Segoe UI Semibold", 10.5f);
        DateTime nextCheck = DateTime.MaxValue;
        int ticks, refreshed;
        bool[,] qr;
        string url = "", lastDefault = "";
        bool quitting, loading = true;

        public MainForm(Player p, Server s, Config c, bool tls)
        {
            player = p; server = s; cfg = c; scheme = tls ? "https" : "http";
            Text = "Som do Celular";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(736, 556);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tema.Back; ForeColor = Tema.Ink;
            DoubleBuffered = true;
            Icon = MakeIcon();

            // Cabeçalho
            Put(this, new Label { Text = "Som do Celular", Font = new Font("Segoe UI Semibold", 14f) }, 62, 20, 240, 30);
            status.TextAlign = ContentAlignment.MiddleRight; status.AutoEllipsis = true;
            Put(this, status, 312, 20, 400, 30);

            string[] names = { "Início", "Wi-Fi / rede", "Bluetooth", "Cabo" };
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                pages[i] = i == 0 ? new Panel() : new Cartao();
                pages[i].Visible = false;
                Put(this, pages[i], 24, 126, i == 0 ? 688 : 336, 384);
                tabs[i] = new Aba { Text = names[i] };
                Put(this, tabs[i], 24 + i * 112, 68, 108, 40);
                tabs[i].CheckedChanged += delegate
                {
                    pages[n].Visible = tabs[n].Checked;
                    outCard.Visible = !tabs[0].Checked;
                };
            }

            // Tela principal
            string[] about = { "Leia o QR Code com a câmera e envie o som pela página ou pelo app.", "Todo o som de mídia do celular, sem instalar app.", "O som da saída de fone, sem usar a rede." };
            for (int i = 0; i < 3; i++)
            {
                int n = i + 1;
                modes[i] = new Modo(i, names[n], about[i]);
                modes[i].Click += delegate { tabs[n].Checked = true; tabs[n].Focus(); };
                Put(pages[0], modes[i], i * 235, 0, 218, 220);
            }
            var now = new Cartao();
            Put(pages[0], now, 0, 238, 688, 146);
            Title(now, "Agora");
            nowText.Font = new Font("Segoe UI Semibold", 13f); nowText.AutoEllipsis = true; nowText.UseMnemonic = false;
            Put(now, nowText, 17, 46, 654, 30);
            nowInfo.ForeColor = Tema.Soft; nowInfo.AutoEllipsis = true; nowInfo.UseMnemonic = false;
            Put(now, nowInfo, 17, 82, 654, 46);

            // Rede
            Panel a = pages[1];
            Title(a, "Conectar pela rede");
            Note(a, "Aponte a câmera do celular para o código.", 40, 20);
            a.Paint += PaintQr;
            link.LinkColor = Tema.Accent; link.ActiveLinkColor = Tema.Ink; link.TextAlign = ContentAlignment.MiddleCenter;
            link.LinkClicked += delegate { Clipboard.SetText(url); link.Text = "Link copiado"; };
            Put(a, link, 20, 312, 296, 22);
            Put(a, net, 20, 340, 296, 30);

            // Bluetooth
            a = pages[2];
            Title(a, "Conectar por Bluetooth");
            Note(a, "Toca todo o som de mídia do celular, sem app.\n\n1. Pareie o celular com este PC no Windows.\n2. Escolha o celular abaixo e conecte.\n\nO som sai no dispositivo padrão do Windows, sem usar as opções ao lado.", 40, 140);
            Note(a, "Celular", 190, 20);
            Put(a, btList, 20, 212, 296, 30);
            btGo.Click += delegate { BtClick(); };
            Put(a, btGo, 20, 254, 296, 34);
            btText.AutoEllipsis = true;
            Put(a, btText, 17, 300, 296, 60);

            // Cabo
            a = pages[3];
            Title(a, "Conectar por cabo");
            Note(a, "Toca o que sai pela saída de fone do celular.\n\n1. Ligue o cabo na entrada de áudio do PC.\n2. Escolha essa entrada abaixo.", 40, 100);
            Note(a, "Entrada de áudio", 150, 20);
            Put(a, input, 20, 172, 296, 30);

            // Saída, comum a todos os modos
            a = outCard;
            Put(this, a, 376, 126, 336, 384);
            Title(a, "Saída no PC");
            Note(a, "Tocar em", 48, 20);
            Put(a, dev, 20, 70, 296, 30);
            Note(a, "Volume", 118, 20);
            Track(a, vol, volText, "Volume", 118, 0, 100, cfg.Int("volume", 100, 0, 100));
            Note(a, "Buffer mínimo", 176, 20);
            Track(a, buf, bufText, "Buffer mínimo", 176, 3, 60, cfg.Int("buffer", 5, 3, 60));
            stats.ForeColor = Tema.Soft;
            Put(a, stats, 17, 238, 296, 80);
            refresh.Text = "Atualizar dispositivos";
            refresh.Click += delegate { RefreshAll(); };
            Put(a, refresh, 20, 334, 296, 34);

            // Rodapé
            verText.ActiveLinkColor = Tema.Ink; verText.LinkColor = Tema.Accent; verText.ForeColor = Tema.Soft;
            verText.LinkClicked += delegate
            {
                if (versao.State == "nova") System.Diagnostics.Process.Start(versao.Page);
                else versao.Check();
            };
            Put(this, verText, 24, 523, 380, 20);
            Put(this, new Label { Text = "Fechar mantém o programa na bandeja.", ForeColor = Tema.Soft, TextAlign = ContentAlignment.TopRight }, 412, 523, 300, 20);

            net.SelectedIndexChanged += delegate { if (net.SelectedItem != null) MakeUrl(); };
            LoadDevices();
            tabs[0].Checked = true;
            dev.SelectedIndexChanged += delegate
            {
                if (loading) return;
                player.DeviceId = ((AudioDevice)dev.SelectedItem).Id;
                cfg.Set("saida", player.DeviceId);
                player.Reopen();
            };
            input.SelectedIndexChanged += delegate
            {
                if (loading) return;
                if (cable != null) { cable.Stop(); cable = null; }
                var d = (AudioDevice)input.SelectedItem;
                if (d.Id != "") cable = new CableInput(player, d);
            };
            vol.ValueChanged += delegate { ApplyTracks(); };
            buf.ValueChanged += delegate { ApplyTracks(); };
            ApplyTracks();
            loading = false;

            bt.AutoId = cfg.Get("bluetooth", "");
            bt.Changed += delegate { Ui(ShowBt); };
            server.Bluetooth = act =>
            {
                if (act != "") Ui(() => BtAction(act));
                else if (bt.State != "conectado" && bt.State != "conectando") { var t = bt.Check(); }
                return bt.Json();
            };
            ShowBt();
            versao.Changed += delegate { Ui(ShowVersion); };
            server.Version = versao.Json;
            ShowVersion();
            Shown += delegate { var t = bt.Check(); versao.Check(); nextCheck = DateTime.UtcNow.AddDays(1); };

            tray.Icon = Icon; tray.Text = "Som do Celular"; tray.Visible = true;
            MakeMenu();
            tray.DoubleClick += delegate { Reveal(); };

            timer.Interval = 500;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            Tick();
        }

        // Executa na janela o que vem da rede, do Bluetooth ou da verificação de versão.
        void Ui(Action a)
        {
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { } // a janela acabou de fechar
        }

        // ---- montagem ----
        static void Put(Control where, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); where.Controls.Add(c); }
        void Title(Control where, string t) { Put(where, new Label { Text = t, Font = strong }, 17, 14, 302, 24); }
        static void Note(Control where, string t, int y, int h) { Put(where, new Label { Text = t, ForeColor = Tema.Soft }, 17, y, 302, h); }

        static void Track(Control where, Deslizante t, Label text, string name, int y, int min, int max, int v)
        {
            t.Min = min; t.Max = max; t.Value = v; t.AccessibleName = name;
            text.TextAlign = ContentAlignment.TopRight;
            Put(where, text, 219, y, 100, 20);
            text.BringToFront();
            Put(where, t, 16, y + 22, 304, 24);
        }

        void ApplyTracks()
        {
            player.Volume = vol.Value * vol.Value / 10000f;
            player.MinBufferMs = buf.Value;
            volText.Text = vol.Value + "%";
            bufText.Text = buf.Value + " ms";
            if (loading) return;
            cfg.Set("volume", vol.Value.ToString());
            cfg.Set("buffer", buf.Value.ToString());
        }

        // ---- dispositivos ----
        // Relê redes, saídas e entradas, mantendo o que estava escolhido.
        void LoadDevices()
        {
            var ip = net.SelectedItem == null ? null : ((Net)net.SelectedItem).Ip;
            string inId = input.SelectedItem == null ? "" : ((AudioDevice)input.SelectedItem).Id;
            bool was = loading;
            loading = true;
            net.Items.Clear(); dev.Items.Clear(); input.Items.Clear();

            foreach (var n in Net.All()) net.Items.Add(n);
            if (net.Items.Count == 0) net.Items.Add(new Net { Ip = IPAddress.Loopback, Label = "sem rede" });
            int at = 0;
            for (int i = 0; i < net.Items.Count; i++) if (((Net)net.Items[i]).Ip.Equals(ip)) at = i;
            net.SelectedIndex = at;

            dev.Items.Add(new AudioDevice { Id = "", Name = "Padrão do Windows" });
            input.Items.Add(new AudioDevice { Id = "", Name = "Desligada" });
            try
            {
                foreach (var d in Devices.List(Devices.Render)) dev.Items.Add(d);
                foreach (var d in Devices.List(Devices.Capture)) input.Items.Add(d);
            }
            catch (Exception e) { MessageBox.Show("Não consegui listar os dispositivos de áudio.\n" + e.Message, Text); }
            if (!Pick(dev, player.DeviceId))
            {
                dev.Items.Add(new AudioDevice { Id = player.DeviceId, Name = "O dispositivo escolhido está desligado" });
                dev.SelectedIndex = dev.Items.Count - 1;
            }
            if (!Pick(input, inId))
            {
                input.SelectedIndex = 0;
                if (cable != null) { cable.Stop(); cable = null; }
            }
            loading = was;
        }

        static bool Pick(ComboBox c, string id)
        {
            for (int i = 0; i < c.Items.Count; i++)
                if (((AudioDevice)c.Items[i]).Id == id) { c.SelectedIndex = i; return true; }
            return false;
        }

        void RefreshAll()
        {
            LoadDevices();
            if (player.Error != "") player.Reopen();
            bt.Refresh();
            refresh.Text = "Dispositivos atualizados";
            refreshed = 4; // 2 s
        }

        // ---- versão ----
        void ShowVersion()
        {
            string s = versao.State;
            string t = "Versão " + Versao.Texto + " · " + (s == "nova" ? "Nova versão disponível. " : s == "em-dia" ? "Atualizada. " : s == "falhou" ? "Não foi possível verificar. " : "Verificando...");
            string a = s == "nova" ? "Baixar a " + versao.Nova : s == "verificando" ? "" : "Verificar de novo";
            verText.Text = t + a;
            verText.LinkArea = new LinkArea(t.Length, a.Length);
        }

        // ---- Bluetooth ----
        void ShowBt()
        {
            string sel = btList.SelectedItem is BtDevice ? ((BtDevice)btList.SelectedItem).Id : bt.AutoId;
            btList.Items.Clear();
            foreach (var d in bt.Devices) { btList.Items.Add(d); if (d.Id == sel) btList.SelectedItem = d; }
            if (btList.SelectedIndex < 0 && btList.Items.Count > 0) btList.SelectedIndex = 0;
            bool on = bt.State == "conectado", any = btList.Items.Count > 0;
            btList.Enabled = bt.State == "pronto" && any;
            btGo.Enabled = bt.State != "conectando" && bt.State != "verificando" && bt.State != "antigo" && bt.State != "sem";
            btGo.Text = on ? "Desconectar" : bt.State == "desligado" ? "Ligar o Bluetooth" : any || !btGo.Enabled ? "Conectar" : "Parear um celular";
            btText.ForeColor = on ? Tema.Accent : Tema.Soft;
            btText.Text = on ? "Tocando: " + bt.Connected
                : bt.State == "sem" ? "Este PC está sem adaptador Bluetooth."
                : bt.State == "desligado" ? "O Bluetooth do Windows está desligado."
                : bt.State == "antigo" ? "Precisa do Windows 10 versão 2004 ou mais novo."
                : bt.State == "conectando" ? "Conectando..."
                : bt.State == "verificando" ? "Verificando..."
                : bt.Error != "" ? bt.Error : any ? "Pronto para conectar." : "Nenhum celular pareado.";
            if (on && cfg.Get("bluetooth", "") != bt.AutoId) cfg.Set("bluetooth", bt.AutoId);
        }

        void BtClick()
        {
            if (bt.State == "conectado") BtAction("sair");
            else if (bt.State == "pronto" && btList.SelectedItem != null) BtAction(btList.SelectedIndex.ToString());
            else System.Diagnostics.Process.Start("ms-settings:bluetooth");
        }

        void BtAction(string act)
        {
            int i;
            var l = bt.Devices;
            if (act == "atualizar") RefreshAll();
            else if (act == "sair") { bt.AutoId = ""; cfg.Set("bluetooth", ""); bt.Disconnect(); }
            else if (int.TryParse(act, out i) && i >= 0 && i < l.Count) { var t = bt.Connect(l[i].Id); }
        }

        // ---- acesso ----
        void MakeUrl()
        {
            // O código vai depois do "#": o navegador nunca o envia em pedidos nem em Referer.
            url = scheme + "://" + ((Net)net.SelectedItem).Ip + ":" + server.Port + "/#" + cfg.Get("codigo", "");
            link.Text = scheme + "://" + ((Net)net.SelectedItem).Ip + ":" + server.Port;
            qr = Qr.Encode(url);
            pages[1].Invalidate();
        }

        void ChangeCode()
        {
            if (MessageBox.Show("Gerar um código novo? Os celulares conectados precisarão ler o QR de novo. O programa vai reiniciar.",
                Text, MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            cfg.Set("codigo", Config.NewToken());
            Program.Restart = true;
            quitting = true;
            Close();
        }

        void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        void Tick()
        {
            server.ReapIdle();
            // Seguir a troca do dispositivo padrão do Windows (ex.: ligar o headset).
            if (player.Active && player.DeviceId == "")
            {
                string d = null;
                try { d = Devices.DefaultId(Devices.Render); } catch { }
                if (lastDefault != "" && d != null && d != lastDefault) player.Reopen();
                if (d != null) lastDefault = d;
            }
            if (cable != null && !cable.Running)
            {
                string err = cable.Error;
                cable = null;
                input.SelectedIndex = 0;
                if (err != "") tray.ShowBalloonTip(4000, Text, "Entrada por cabo: " + err, ToolTipIcon.Warning);
            }
            if (DateTime.UtcNow > nextCheck) { nextCheck = DateTime.UtcNow.AddDays(1); versao.Check(); }
            if (refreshed > 0 && --refreshed == 0) refresh.Text = "Atualizar dispositivos";
            if (!Visible) return;
            if (++ticks % 10 == 0) { var t = bt.Check(); } // adaptador ligado ou retirado

            string src = player.Source;
            bool viaBt = src == "" && bt.State == "conectado";
            status.ForeColor = src == "" && !viaBt ? Tema.Soft : Tema.Accent;
            status.Text = "●  " + (viaBt ? "Bluetooth: " + bt.Connected : src == "" ? "Aguardando o celular" : src);
            stats.Text = player.Error != "" ? player.Error : viaBt ? "Tocando direto pelo Windows." : src == "" ? "Nada tocando." :
                string.Format("Buffer: {0:0.0} ms\nSaída: {1:0.0} ms\nCortes: {2}\nSem contar o celular e a rede.", player.BufferMs, player.OutputMs, player.Underruns);
            if (pages[0].Visible) ShowHome(src, viaBt);
        }

        void ShowHome(string src, bool viaBt)
        {
            bool cabo = cable != null, rede = src != "" && !cabo;
            modes[0].Show(rede ? "Tocando" : "Pronto", rede);
            modes[1].Show(viaBt ? "Tocando" : bt.State == "conectado" ? "Conectado" : bt.State == "sem" ? "Sem adaptador no PC" : bt.State == "desligado" ? "Desligado no Windows"
                : bt.State == "antigo" ? "Windows sem suporte" : bt.State == "conectando" ? "Conectando..." : bt.State == "verificando" ? "Verificando..."
                : btList.Items.Count > 0 ? "Pronto para conectar" : "Nenhum celular pareado", bt.State == "conectado");
            modes[2].Show(cabo ? "Tocando" : "Entrada desligada", cabo);

            nowText.ForeColor = src == "" && !viaBt ? Tema.Ink : Tema.Accent;
            nowText.Text = viaBt ? "Bluetooth: " + bt.Connected : src == "" ? "Aguardando o celular" : src;
            nowInfo.Text = player.Error != "" ? player.Error
                : viaBt ? "Tocando direto pelo Windows, no dispositivo padrão."
                : src == "" ? "Escolha acima como ligar o celular ao PC.\nSaída: " + dev.SelectedItem
                : string.Format("Saída: {0} · Volume {1}%\nBuffer {2:0.0} ms + saída {3:0.0} ms · cortes: {4}", dev.SelectedItem, vol.Value, player.BufferMs, player.OutputMs, player.Underruns);
        }

        // ---- menu do ícone perto do relógio ----
        void MakeMenu()
        {
            var menu = new ContextMenuStrip { Renderer = new VisualMenu(), Font = Font, ShowImageMargin = true, ShowCheckMargin = false };
            var title = new ItemTitulo("Som do Celular");
            title.Click += delegate { Reveal(); };
            var pc = new ToolStripMenuItem("", null, delegate { Clipboard.SetText(url); tray.ShowBalloonTip(3000, Text, "Link copiado. Ele dá acesso ao som deste PC: não compartilhe.", ToolTipIcon.Info); });
            pc.ToolTipText = "Copiar o link de acesso";
            var modes = Sub("Conectar o celular");
            for (int i = 1; i < tabs.Length; i++)
            {
                int n = i;
                modes.DropDownItems.Add(tabs[i].Text, null, delegate { tabs[n].Checked = true; Reveal(); });
            }
            var outs = Sub("Tocar em");
            var vols = Sub("Volume");
            var pref = Sub("Preferências");
            pref.DropDownItems.Add("Atualizar dispositivos", null, delegate { RefreshAll(); });
            pref.DropDownItems.Add("Trocar código de acesso...", null, delegate { ChangeCode(); });
            var ver = pref.DropDownItems.Add("", null, delegate { if (versao.State == "nova") System.Diagnostics.Process.Start(versao.Page); else versao.Check(); });

            menu.Items.AddRange(new ToolStripItem[] { title, new ToolStripSeparator(), pc, modes, new ToolStripSeparator(), outs, vols, new ToolStripSeparator(), pref });
            menu.Items.Add("Sobre...", null, delegate { About(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, delegate { quitting = true; Close(); });
            foreach (ToolStripItem i in menu.Items) if (i is ToolStripMenuItem && i != title) i.Padding = new Padding(0, 3, 0, 3);

            // Tudo é relido ao abrir, então o menu nunca mostra um estado antigo.
            menu.Opening += delegate
            {
                bool viaBt = player.Source == "" && bt.State == "conectado";
                title.Checked = player.Source != "" || viaBt;
                title.State = viaBt ? "Bluetooth: " + bt.Connected : title.Checked ? player.Source : "Aguardando o celular";
                pc.Text = "Este PC: " + Environment.MachineName + " (" + ((Net)net.SelectedItem).Ip + ")";
                ver.Text = versao.State == "nova" ? "Baixar a versão " + versao.Nova : "Verificar versão";
                outs.DropDownItems.Clear(); vols.DropDownItems.Clear();
                for (int i = 0; i < dev.Items.Count; i++)
                {
                    int n = i;
                    outs.DropDownItems.Add(new ToolStripMenuItem(dev.Items[i].ToString().Replace("&", "&&"), null, delegate { dev.SelectedIndex = n; }) { Checked = i == dev.SelectedIndex });
                }
                foreach (int v in new[] { 100, 75, 50, 25, 0 })
                {
                    int n = v;
                    vols.DropDownItems.Add(new ToolStripMenuItem(v == 0 ? "Mudo" : v + "%", null, delegate { vol.Value = n; }) { Checked = v == vol.Value });
                }
            };
            tray.ContextMenuStrip = menu;
            // Botão esquerdo abre o mesmo menu; só este método interno o fecha ao clicar fora.
            var show = typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            tray.MouseUp += (o, e) => { if (e.Button == MouseButtons.Left && show != null) show.Invoke(tray, null); };
        }

        static ToolStripMenuItem Sub(string t)
        {
            var m = new ToolStripMenuItem(t);
            ((ToolStripDropDownMenu)m.DropDown).Renderer = new VisualMenu();
            return m;
        }

        void About()
        {
            if (MessageBox.Show("Som do Celular " + Versao.Texto + "\n\nToca no PC o som do celular, pela rede, por Bluetooth ou por cabo.\n\nAbrir a página do projeto no GitHub?",
                "Sobre", MessageBoxButtons.YesNo, MessageBoxIcon.None, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                System.Diagnostics.Process.Start("https://github.com/marco3079/som-do-celular");
        }

        // ---- desenho ----
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float k = g.DpiX / 96f;
            using (var p = new Pen(Tema.Line)) g.DrawLine(p, 0, (int)(108 * k), ClientSize.Width, (int)(108 * k));
            g.TranslateTransform(24 * k, 21 * k);
            g.ScaleTransform(k * 28 / 32, k * 28 / 32);
            Bars(g);
        }

        void PaintQr(object sender, PaintEventArgs e)
        {
            if (qr == null) return;
            float k = e.Graphics.DpiX / 96f;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            int cell = Math.Max(2, (int)(246 * k) / 41);
            int side = cell * 41, x = (pages[1].ClientSize.Width - side) / 2, y = (int)(64 * k);
            e.Graphics.FillRectangle(Brushes.White, x, y, side, side);
            for (int r = 0; r < 33; r++)
                for (int c = 0; c < 33; c++)
                    if (qr[r, c]) e.Graphics.FillRectangle(Brushes.Black, x + (c + 4) * cell, y + (r + 4) * cell, cell, cell);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            DwmSetWindowAttribute(Handle, 20, ref on, 4); // barra de título escura; o Windows antigo ignora
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            tray.Visible = false;
            if (cable != null) cable.Stop();
            server.Bluetooth = delegate { return "{}"; };
            server.Version = delegate { return "{}"; };
            bt.Dispose();
            base.OnFormClosing(e);
        }

        // t em segundos anima as barras; negativo desenha o ícone parado.
        public static void Bars(Graphics g, float t = -1)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var a = new SolidBrush(Tema.Accent))
                for (int i = 0; i < 5; i++)
                {
                    float h = new[] { 10, 22, 30, 18, 8 }[i];
                    if (t >= 0) h = 8 + 22 * (float)Math.Pow(Math.Sin(t * 3.2 - i * 0.6), 2);
                    g.FillRectangle(a, 2 + i * 6, 16 - h / 2, 4, h);
                }
        }

        public static Icon MakeIcon()
        {
            using (var b = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(b)) { Bars(g); return Icon.FromHandle(b.GetHicon()); }
        }
    }
}
