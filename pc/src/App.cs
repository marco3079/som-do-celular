// Configuração, redes do PC e início do programa.
using System;
using System.Collections.Generic;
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
[assembly: AssemblyVersion("1.3.0.0")]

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
