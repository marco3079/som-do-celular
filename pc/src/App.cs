// Janela, bandeja e configuração.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Som do Celular")]
[assembly: AssemblyProduct("Som do Celular")]
[assembly: AssemblyDescription("Toca no PC o som do celular, pela rede, por cabo ou por Bluetooth.")]
[assembly: AssemblyCompany("marco3079")]
[assembly: AssemblyCopyright("https://github.com/marco3079/som-do-celular")]
[assembly: AssemblyVersion("1.2.1.0")]

namespace SomDoCelular
{
    class Config
    {
        readonly string file;
        readonly Dictionary<string, string> d = new Dictionary<string, string>();
        public readonly string Dir;

        public Config(string dir)
        {
            Dir = dir;
            Directory.CreateDirectory(dir);
            file = Path.Combine(dir, "config.txt");
            if (File.Exists(file))
                foreach (var l in File.ReadAllLines(file))
                {
                    int i = l.IndexOf('=');
                    if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
                }
            if (Get("codigo", "").Length < 16) Set("codigo", NewToken());
        }

        public static string NewToken()
        {
            const string abc = "abcdefghjkmnpqrstuvwxyz23456789"; // 31 símbolos, sem os parecidos
            var b = new byte[1];
            var c = new char[16];
            using (var rng = RandomNumberGenerator.Create())
                for (int i = 0; i < c.Length;)
                {
                    rng.GetBytes(b);
                    if (b[0] < 248) c[i++] = abc[b[0] % 31];
                }
            return new string(c);
        }

        public string Get(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
        public int Int(string k, int def, int min, int max)
        {
            int v;
            return int.TryParse(Get(k, ""), out v) ? Math.Max(min, Math.Min(max, v)) : def;
        }
        public void Set(string k, string v)
        {
            d[k] = v;
            var l = new List<string>();
            foreach (var p in d) l.Add(p.Key + "=" + p.Value);
            File.WriteAllLines(file, l.ToArray());
        }
    }

    class Net
    {
        public IPAddress Ip;
        public string Label;
        public int Score;
        public override string ToString() { return Ip + "  (" + Label + ")"; }

        public static List<Net> All()
        {
            var r = new List<Net>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = n.GetIPProperties();
                string desc = (n.Name + " " + n.Description).ToLowerInvariant();
                bool ts = desc.Contains("tailscale");
                bool virt = desc.Contains("virtual") || desc.Contains("vethernet") || desc.Contains("vpn") || desc.Contains("hyper-v");
                foreach (var u in p.UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork || u.Address.ToString().StartsWith("169.254.")) continue;
                    int s = virt ? 0 : ts ? 1 : p.GatewayAddresses.Count > 0 ? 3 : 2;
                    r.Add(new Net { Ip = u.Address, Label = ts ? "Tailscale: fora de casa" : n.Name, Score = s });
                }
            }
            r.Sort((a, b) => b.Score.CompareTo(a.Score));
            return r;
        }
    }

    class MainForm : Form
    {
        readonly Player player;
        readonly Server server;
        readonly Config cfg;
        readonly string scheme;
        readonly ComboBox net = new ComboBox(), dev = new ComboBox(), input = new ComboBox();
        readonly LinkLabel link = new LinkLabel();
        readonly Label status = new Label(), stats = new Label();
        readonly TrackBar vol = new TrackBar(), buf = new TrackBar();
        readonly Label bufText = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        CableInput cable;
        readonly Bt bt = new Bt();
        readonly ComboBox btList = new ComboBox();
        readonly Button btGo = new Button();
        readonly Label btText = new Label();
        int ticks;
        bool[,] qr;
        string url = "", lastDefault = "";
        bool quitting, loading = true;
        static readonly Color Back = Color.FromArgb(18, 20, 26), Card = Color.FromArgb(30, 33, 42), Ink = Color.FromArgb(236, 238, 243), Soft = Color.FromArgb(160, 166, 180), Accent = Color.FromArgb(94, 214, 160);

        public MainForm(Player p, Server s, Config c, bool tls)
        {
            player = p; server = s; cfg = c; scheme = tls ? "https" : "http";
            Text = "Som do Celular";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(360, 728);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Back; ForeColor = Ink;
            DoubleBuffered = true;
            Icon = MakeIcon();

            Caption("Aponte a câmera do celular para o código", 16, 12, 328);
            link.SetBounds(16, 296, 328, 22);
            link.LinkColor = Accent; link.ActiveLinkColor = Ink; link.TextAlign = ContentAlignment.MiddleCenter;
            link.LinkClicked += delegate { Clipboard.SetText(url); link.Text = "Link copiado"; };
            Controls.Add(link);

            Caption("Rede", 16, 328, 100);
            Combo(net, 350);
            Caption("Tocar em", 16, 384, 100);
            Combo(dev, 406);
            Caption("Entrada por cabo", 16, 440, 200);
            Combo(input, 462);

            Caption("Bluetooth: todo o som do celular", 16, 496, 328);
            Combo(btList, 518);
            btList.Width = 220;
            btGo.SetBounds(244, 517, 100, 27);
            btGo.FlatStyle = FlatStyle.Flat; btGo.BackColor = Card; btGo.FlatAppearance.BorderColor = Soft;
            btGo.Click += delegate { BtClick(); };
            Controls.Add(btGo);
            btText.SetBounds(16, 548, 328, 20); btText.ForeColor = Soft; btText.AutoEllipsis = true;
            Controls.Add(btText);

            Caption("Volume", 16, 576, 80);
            Track(vol, 96, 572, 0, 100, cfg.Int("volume", 100, 0, 100));
            Caption("Buffer mín.", 16, 610, 80);
            Track(buf, 96, 606, 3, 60, cfg.Int("buffer", 5, 3, 60));
            bufText.SetBounds(296, 610, 56, 20); bufText.ForeColor = Soft; Controls.Add(bufText);

            status.SetBounds(16, 648, 328, 24);
            status.Font = new Font("Segoe UI Semibold", 11f);
            status.AutoEllipsis = true;
            Controls.Add(status);
            stats.SetBounds(16, 674, 328, 44); stats.ForeColor = Soft; Controls.Add(stats);

            foreach (var n in Net.All()) net.Items.Add(n);
            if (net.Items.Count == 0) net.Items.Add(new Net { Ip = IPAddress.Loopback, Label = "sem rede" });
            net.SelectedIndexChanged += delegate { MakeUrl(); };
            net.SelectedIndex = 0;

            dev.Items.Add(new AudioDevice { Id = "", Name = "Padrão do Windows" });
            input.Items.Add(new AudioDevice { Id = "", Name = "Desligada" });
            try
            {
                foreach (var d in Devices.List(Devices.Render)) dev.Items.Add(d);
                foreach (var d in Devices.List(Devices.Capture)) input.Items.Add(d);
            }
            catch (Exception e) { status.Text = e.Message; }
            dev.SelectedIndex = 0; input.SelectedIndex = 0;
            for (int i = 1; i < dev.Items.Count; i++)
                if (((AudioDevice)dev.Items[i]).Id == player.DeviceId) dev.SelectedIndex = i;
            dev.SelectedIndexChanged += delegate
            {
                player.DeviceId = ((AudioDevice)dev.SelectedItem).Id;
                cfg.Set("saida", player.DeviceId);
                player.Reopen();
            };
            input.SelectedIndexChanged += delegate
            {
                if (cable != null) { cable.Stop(); cable = null; }
                var d = (AudioDevice)input.SelectedItem;
                if (d.Id != "") cable = new CableInput(player, d);
            };
            vol.ValueChanged += delegate { ApplyTracks(); };
            buf.ValueChanged += delegate { ApplyTracks(); };
            ApplyTracks();
            loading = false;

            bt.AutoId = cfg.Get("bluetooth", "");
            bt.Changed += delegate { if (IsHandleCreated) BeginInvoke((Action)ShowBt); };
            server.Bluetooth = act =>
            {
                if (act != "" && IsHandleCreated) BeginInvoke((Action)(() => BtAction(act)));
                else if (bt.State != "conectado" && bt.State != "conectando") { var t = bt.Check(); }
                return bt.Json();
            };
            ShowBt();
            Shown += delegate { var t = bt.Check(); };

            tray.Icon = Icon; tray.Text = "Som do Celular"; tray.Visible = true;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir", null, delegate { Reveal(); });
            menu.Items.Add("Trocar código de acesso", null, delegate { ChangeCode(); });
            menu.Items.Add("Sair", null, delegate { quitting = true; Close(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Reveal(); };

            timer.Interval = 500;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            Tick();
        }

        void Caption(string t, int x, int y, int w)
        {
            var l = new Label { Text = t, ForeColor = Soft };
            l.SetBounds(x, y, w, 20);
            Controls.Add(l);
        }

        void Combo(ComboBox c, int y)
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Card; c.ForeColor = Ink;
            c.SetBounds(16, y, 328, 26);
            Controls.Add(c);
        }

        void Track(TrackBar t, int x, int y, int min, int max, int v)
        {
            t.AutoSize = false; t.TickStyle = TickStyle.None;
            t.Minimum = min; t.Maximum = max; t.Value = v;
            t.SetBounds(x, y, 200, 28);
            Controls.Add(t);
        }

        void ApplyTracks()
        {
            player.Volume = vol.Value * vol.Value / 10000f;
            player.MinBufferMs = buf.Value;
            bufText.Text = buf.Value + " ms";
            if (loading) return;
            cfg.Set("volume", vol.Value.ToString());
            cfg.Set("buffer", buf.Value.ToString());
        }

        void ShowBt()
        {
            string sel = btList.SelectedItem is BtDevice ? ((BtDevice)btList.SelectedItem).Id : bt.AutoId;
            btList.Items.Clear();
            foreach (var d in bt.Devices) { btList.Items.Add(d); if (d.Id == sel) btList.SelectedItem = d; }
            if (btList.SelectedIndex < 0 && btList.Items.Count > 0) btList.SelectedIndex = 0;
            bool on = bt.State == "conectado", any = btList.Items.Count > 0;
            btList.Enabled = bt.State == "pronto" && any;
            btGo.Enabled = bt.State != "conectando" && bt.State != "verificando" && bt.State != "antigo" && bt.State != "sem";
            btGo.Text = on ? "Desconectar" : bt.State == "desligado" ? "Ligar" : any ? "Conectar" : "Parear";
            btText.ForeColor = on ? Accent : Soft;
            btText.Text = on ? "Tocando: " + bt.Connected
                : bt.State == "sem" ? "Este PC está sem adaptador Bluetooth."
                : bt.State == "desligado" ? "O Bluetooth do Windows está desligado."
                : bt.State == "antigo" ? "Precisa do Windows 10 versão 2004 ou mais novo."
                : bt.State == "conectando" ? "Conectando..."
                : bt.State == "verificando" ? "Verificando..."
                : bt.Error != "" ? bt.Error : any ? "Pronto para conectar." : "Pareie o celular nas configurações do Windows.";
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
            if (act == "sair") { bt.AutoId = ""; cfg.Set("bluetooth", ""); bt.Disconnect(); }
            else if (int.TryParse(act, out i) && i >= 0 && i < l.Count) { var t = bt.Connect(l[i].Id); }
        }

        void MakeUrl()
        {
            // O código vai depois do "#": o navegador nunca o envia em pedidos nem em Referer.
            url = scheme + "://" + ((Net)net.SelectedItem).Ip + ":" + server.Port + "/#" + cfg.Get("codigo", "");
            link.Text = scheme + "://" + ((Net)net.SelectedItem).Ip + ":" + server.Port;
            qr = Qr.Encode(url);
            Invalidate();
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
            if (!Visible) return;
            if (++ticks % 10 == 0) { var t = bt.Check(); } // adaptador ligado ou retirado
            string src = player.Source;
            status.ForeColor = src == "" ? Soft : Accent;
            status.Text = src == "" ? "Aguardando o celular" : src;
            stats.Text = player.Error != "" ? player.Error : src == "" ? "Fechar a janela mantém o programa na bandeja." :
                string.Format("Buffer {0:0.0} ms + saída {1:0.0} ms · cortes: {2}\nSem contar o celular e a rede.", player.BufferMs, player.OutputMs, player.Underruns);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (qr == null) return;
            float k = CurrentAutoScaleDimensions.Width / 96f;
            int cell = Math.Max(2, (int)(250 * k) / 41);
            int side = cell * 41, x = (ClientSize.Width - side) / 2, y = (int)(38 * k);
            e.Graphics.FillRectangle(Brushes.White, x, y, side, side);
            for (int r = 0; r < 33; r++)
                for (int c = 0; c < 33; c++)
                    if (qr[r, c]) e.Graphics.FillRectangle(Brushes.Black, x + (c + 4) * cell, y + (r + 4) * cell, cell, cell);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            tray.Visible = false;
            if (cable != null) cable.Stop();
            server.Bluetooth = delegate { return "{}"; };
            bt.Dispose();
            base.OnFormClosing(e);
        }

        static Icon MakeIcon()
        {
            using (var b = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var a = new SolidBrush(Accent))
                    for (int i = 0; i < 5; i++)
                    {
                        int h = new[] { 10, 22, 30, 18, 8 }[i];
                        g.FillRectangle(a, 2 + i * 6, 16 - h / 2, 4, h);
                    }
                return Icon.FromHandle(b.GetHicon());
            }
        }
    }

    static class Program
    {
        public static bool Restart;

        [STAThread]
        static int Main(string[] argv)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SomDoCelular");
            bool tls = true, hidden = false;
            string outName = null;
            int port = 0;
            for (int i = 0; i < argv.Length; i++)
            {
                if (argv[i] == "--sem-tls") tls = false;
                else if (argv[i] == "--minimizado") hidden = true;
                else if (argv[i] == "--dados" && i + 1 < argv.Length) dir = Path.GetFullPath(argv[++i]);
                else if (argv[i] == "--porta" && i + 1 < argv.Length) int.TryParse(argv[++i], out port);
                else if (argv[i] == "--saida" && i + 1 < argv.Length) outName = argv[++i];
            }

            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var cfg = new Config(dir);
            if (port == 0) port = cfg.Int("porta", 48010, 1024, 65535);

            using (var one = new Mutex(false, "SomDoCelular-" + port))
            {
                bool mine;
                try { mine = one.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) { MessageBox.Show("O Som do Celular já está aberto. Procure o ícone perto do relógio."); return 1; }

                var player = new Player { DeviceId = cfg.Get("saida", "") };
                if (outName != null)
                    foreach (var d in Devices.List(Devices.Render))
                        if (d.Name.IndexOf(outName, StringComparison.OrdinalIgnoreCase) >= 0) player.DeviceId = d.Id;
                Server server;
                try
                {
                    var ips = new List<IPAddress>();
                    foreach (var n in Net.All()) ips.Add(n.Ip);
                    server = new Server(player, cfg.Get("codigo", ""), tls ? Certs.Load(cfg.Dir, ips) : null);
                    server.Start(port);
                }
                catch (Exception e)
                {
                    MessageBox.Show("Não consegui abrir a porta " + port + ".\n" + e.Message, "Som do Celular");
                    return 2;
                }
                player.Start();
                var form = new MainForm(player, server, cfg, tls);
                if (hidden) { form.WindowState = FormWindowState.Minimized; form.Shown += delegate { form.Hide(); }; }
                Application.Run(form);
                server.Stop();
                player.Stop();
                one.ReleaseMutex();
            }
            if (Restart) Application.Restart();
            return 0;
        }
    }
}
