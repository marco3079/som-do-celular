// Rede: HTTPS + WebSocket para a página web e UDP autenticado para os apps, na mesma porta.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace SomDoCelular
{
    class Server
    {
        const int MaxConns = 24, MaxBody = 65536;
        readonly Player player;
        readonly string token;
        readonly X509Certificate2 cert; // null = HTTP só em localhost (testes ou "tailscale serve")
        readonly Dictionary<string, KeyValuePair<string, byte[]>> files = new Dictionary<string, KeyValuePair<string, byte[]>>();
        TcpListener tcp;
        Socket udp;
        int conns;
        volatile bool stop;
        public int Port;
        // Bluetooth: devolve o estado em JSON; o texto diz a ação ("", "sair", "atualizar" ou o número do aparelho).
        public Func<string, string> Bluetooth = delegate { return "{}"; };
        public Func<string> Version = delegate { return "{}"; };

        public Server(Player p, string token, X509Certificate2 cert)
        {
            player = p; this.token = token; this.cert = cert;
            Add("/", "text/html; charset=utf-8", "index.html");
            // A página sabe de qual versão veio e percebe quando o programa for trocado.
            var page = files["/"];
            files["/"] = new KeyValuePair<string, byte[]>(page.Key, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(page.Value).Replace("{{VERSAO}}", Versao.Texto)));
            Add("/w.js", "text/javascript; charset=utf-8", "w.js");
        }

        void Add(string path, string type, string res)
        {
            using (var s = typeof(Server).Assembly.GetManifestResourceStream(res))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                files[path] = new KeyValuePair<string, byte[]>(type, m.ToArray());
            }
        }

        public void Start(int port)
        {
            var ip = cert == null ? IPAddress.Loopback : IPAddress.Any;
            tcp = new TcpListener(ip, port);
            tcp.Start(16);
            Port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udp.ReceiveBufferSize = 65536;
            // Sem isto, um ICMP "porta fechada" derruba o próximo ReceiveFrom.
            udp.IOControl(-1744830452, new byte[4], null);
            udp.Bind(new IPEndPoint(ip, Port));
            new Thread(AcceptLoop) { IsBackground = true, Name = "tcp" }.Start();
            new Thread(UdpLoop) { IsBackground = true, Name = "udp", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void Stop()
        {
            stop = true;
            try { tcp.Stop(); } catch { }
            try { udp.Close(); } catch { }
        }

        void AcceptLoop()
        {
            while (!stop)
            {
                TcpClient c;
                try { c = tcp.AcceptTcpClient(); }
                catch { if (stop) return; Thread.Sleep(50); continue; }
                if (Interlocked.Increment(ref conns) > MaxConns) { Interlocked.Decrement(ref conns); c.Close(); continue; }
                new Thread(() =>
                {
                    try { Handle(c); }
                    catch { } // conexão caiu ou enviou lixo: só encerra esta conexão
                    finally { c.Close(); Interlocked.Decrement(ref conns); }
                }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
            }
        }

        void Handle(TcpClient c)
        {
            c.NoDelay = true;
            c.ReceiveTimeout = 10000;
            c.SendTimeout = 3000;
            Stream s = c.GetStream();
            if (cert != null)
            {
                var ssl = new SslStream(s, false);
                ssl.AuthenticateAsServer(cert, false, SslProtocols.Tls12 | (SslProtocols)12288, false);
                s = ssl;
            }
            using (s)
            {
                var r = new Reader(s);
                while (!stop && Request(r, s, c)) { }
            }
        }

        // Atende uma requisição. Devolve true para manter a conexão aberta.
        bool Request(Reader r, Stream s, TcpClient c)
        {
            string first = r.Line();
            if (string.IsNullOrEmpty(first)) return false;
            var parts = first.Split(' ');
            if (parts.Length < 3) return false;
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; ; i++)
            {
                string l = r.Line();
                if (l.Length == 0) break;
                if (i > 60) return false;
                int k = l.IndexOf(':');
                if (k > 0) h[l.Substring(0, k)] = l.Substring(k + 1).Trim();
            }
            int q = parts[1].IndexOf('?');
            string path = q < 0 ? parts[1] : parts[1].Substring(0, q);
            var args = Query(q < 0 ? "" : parts[1].Substring(q + 1));

            string len;
            int body = 0;
            if (h.TryGetValue("Content-Length", out len) && (!int.TryParse(len, out body) || body < 0 || body > MaxBody)) return false;

            if (path == "/bt" || path == "/versao")
            {
                r.Skip(body);
                if (!SameText(Get(args, "k"), token)) { Reply(s, "403 Forbidden", "text/plain", new byte[0]); return false; }
                if (path == "/versao") { Reply(s, "200 OK", "application/json", Encoding.ASCII.GetBytes(Version())); return true; }
                string act = parts[0] == "POST" ? Get(args, "c") : "";
                Reply(s, "200 OK", "application/json", Encoding.ASCII.GetBytes(Bluetooth(act)));
                return true;
            }
            if (path == "/ws" || path == "/a")
            {
                if (!SameText(Get(args, "k"), token)) { r.Skip(body); Reply(s, "403 Forbidden", "text/plain", new byte[0]); return false; }
                int rate;
                if (!int.TryParse(Get(args, "r"), out rate) || rate < 8000 || rate > 192000) return false;
                string name = "Página web (" + ((IPEndPoint)c.Client.RemoteEndPoint).Address + ")";
                if (path == "/ws") { WebSocket(r, s, h, rate, name); return false; }
                return Post(r, s, args, body, rate, name);
            }

            r.Skip(body);
            KeyValuePair<string, byte[]> f;
            if (parts[0] == "GET" && files.TryGetValue(path, out f)) Reply(s, "200 OK", f.Key, f.Value);
            else Reply(s, "404 Not Found", "text/plain", new byte[0]);
            return true;
        }

        static void Reply(Stream s, string status, string type, byte[] body)
        {
            byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type +
                "\r\nContent-Length: " + body.Length +
                "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n\r\n");
            var all = new byte[head.Length + body.Length];
            Buffer.BlockCopy(head, 0, all, 0, head.Length);
            Buffer.BlockCopy(body, 0, all, head.Length, body.Length);
            s.Write(all, 0, all.Length);
            s.Flush();
        }

        string Stats()
        {
            return player.BufferMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                   player.OutputMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "|" + player.Underruns;
        }

        // ---- WebSocket ----
        void WebSocket(Reader r, Stream s, Dictionary<string, string> h, int rate, string name)
        {
            string key;
            if (!h.TryGetValue("Sec-WebSocket-Key", out key)) return;
            string acc;
            using (var sha = SHA1.Create())
                acc = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + acc + "\r\n\r\n");
            s.Write(head, 0, head.Length);
            s.Flush();

            var me = new object();
            var buf = new byte[MaxBody];
            var mask = new byte[4];
            player.Begin(me, name);
            try
            {
                while (!stop)
                {
                    int b0 = r.Byte(), b1 = r.Byte();
                    int op = b0 & 15, n = b1 & 127;
                    if ((b0 & 0x80) == 0 || (b1 & 0x80) == 0) return;
                    if (n == 126) n = r.Byte() << 8 | r.Byte();
                    else if (n == 127) return;
                    r.Read(mask, 4);
                    r.Read(buf, n);
                    for (int i = 0; i < n; i++) buf[i] ^= mask[i & 3];
                    if (op == 2) { if (!player.Write16(me, buf, 0, n / 4, rate)) { Frame(s, 8, new byte[] { 0x0F, 0xA0 }); return; } } // 4000: outra fonte assumiu
                    else if (op == 1 && n < 64) Frame(s, 1, Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(buf, 0, n) + "|" + Stats()));
                    else if (op == 9 && n < 126) { var p = new byte[n]; Buffer.BlockCopy(buf, 0, p, 0, n); Frame(s, 10, p); }
                    else if (op == 8) return;
                }
            }
            finally { player.End(me); }
        }

        static void Frame(Stream s, int op, byte[] p)
        {
            var f = new byte[p.Length + 2];
            f[0] = (byte)(0x80 | op); f[1] = (byte)p.Length;
            Buffer.BlockCopy(p, 0, f, 2, p.Length);
            s.Write(f, 0, f.Length);
            s.Flush();
        }

        // ---- POST: reserva para navegadores que recusam WebSocket com certificado próprio ----
        class PostSource { public string Id; }
        PostSource post;

        bool Post(Reader r, Stream s, Dictionary<string, string> args, int body, int rate, string name)
        {
            string id = Get(args, "s");
            var buf = new byte[body];
            r.Read(buf, body);
            PostSource me;
            lock (this)
            {
                if (Get(args, "i") == "1") { post = new PostSource { Id = id }; player.Begin(post, name); }
                me = post;
            }
            bool ok = me != null && me.Id == id && player.Write16(me, buf, 0, body / 4, rate);
            Reply(s, ok ? "200 OK" : "409 Conflict", "text/plain", Encoding.ASCII.GetBytes(Stats()));
            return ok;
        }

        // Fontes sem conexão (POST e UDP) terminam por silêncio na rede.
        public void ReapIdle()
        {
            object p = post, u = udpSource;
            if (player.IdleMs < 3000) return;
            if (p != null) player.End(p);
            if (u != null) player.End(u);
        }

        // ---- UDP dos apps ----
        // Tipos: 1 áudio, 3 fim, 5 teste de conexão; respostas: 2 tocando, 4 outra fonte assumiu.
        // Os 8 bits altos da taxa dizem quantos ms de áudio o app entrega por vez (iPhone: ~23).
        // "SC" 1 tipo | sessão u32 | sequência u32 | taxa u32 | PCM16 estéreo LE | HMAC-SHA256 (8 bytes)
        class UdpSource { public uint Session, Seq; public long LastReply; }
        UdpSource udpSource;

        void UdpLoop()
        {
            var buf = new byte[2048];
            var seen = new Dictionary<uint, uint>(); // última sequência por sessão, contra repetição
            using (var mac = new HMACSHA256(Encoding.ASCII.GetBytes(token)))
                while (!stop)
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n;
                    try { n = udp.ReceiveFrom(buf, ref from); }
                    catch { if (stop) return; continue; }
                    if (n < 24 || buf[0] != 'S' || buf[1] != 'C' || buf[2] != 1 || (buf[3] != 1 && buf[3] != 3 && buf[3] != 5)) continue;
                    byte[] sum = mac.ComputeHash(buf, 0, n - 8);
                    int diff = 0;
                    for (int i = 0; i < 8; i++) diff |= sum[i] ^ buf[n - 8 + i];
                    if (diff != 0) continue;

                    uint ses = BitConverter.ToUInt32(buf, 4), seq = BitConverter.ToUInt32(buf, 8);
                    if (buf[3] == 5) { ReplyUdp(mac, buf, 2, from); continue; }
                    int rate = BitConverter.ToInt32(buf, 12) & 0xFFFFFF, hint = buf[15];
                    if (rate < 8000 || rate > 192000) continue;
                    uint last;
                    bool known = seen.TryGetValue(ses, out last);
                    if (known && seq <= last) continue; // atrasado ou repetido
                    if (!known && seen.Count > 4096) seen.Clear();
                    seen[ses] = seq;

                    var src = udpSource;
                    if (src == null || src.Session != ses)
                    {
                        src = new UdpSource { Session = ses, Seq = seq - 1 };
                        udpSource = src;
                        player.Begin(src, "App (" + ((IPEndPoint)from).Address + ")");
                    }
                    else if (!player.IsOwner(src) && !player.Active) player.Begin(src, "App (" + ((IPEndPoint)from).Address + ")");

                    if (buf[3] == 3) { player.End(src); continue; } // o app encerrou
                    int frames = (n - 24) / 4;
                    uint lost = seq - src.Seq - 1;
                    if (lost > 0 && lost <= 8) player.WriteSilence(src, (int)lost * frames, rate);
                    src.Seq = seq;
                    player.HintMs = hint;
                    bool mine = player.Write16(src, buf, 16, frames, rate);

                    long now = Environment.TickCount;
                    if (now - src.LastReply > 500 || now < src.LastReply)
                    {
                        src.LastReply = now;
                        ReplyUdp(mac, buf, mine ? 2 : 4, from);
                    }
                }
        }

        void ReplyUdp(HMACSHA256 mac, byte[] req, int type, EndPoint to)
        {
            var o = new byte[24];
            o[0] = (byte)'S'; o[1] = (byte)'C'; o[2] = 1; o[3] = (byte)type;
            Buffer.BlockCopy(req, 4, o, 4, 8); // sessão e sequência: o app calcula ida e volta
            BitConverter.GetBytes((ushort)(player.BufferMs * 10)).CopyTo(o, 12);
            BitConverter.GetBytes((ushort)(player.OutputMs * 10)).CopyTo(o, 14);
            Buffer.BlockCopy(mac.ComputeHash(o, 0, 16), 0, o, 16, 8);
            try { udp.SendTo(o, to); } catch (SocketException) { }
        }

        // ---- utilitários ----
        static string Get(Dictionary<string, string> d, string k) { string v; return d.TryGetValue(k, out v) ? v : ""; }

        static Dictionary<string, string> Query(string q)
        {
            var d = new Dictionary<string, string>();
            foreach (var p in q.Split('&'))
            {
                int i = p.IndexOf('=');
                if (i > 0) d[p.Substring(0, i)] = Uri.UnescapeDataString(p.Substring(i + 1));
            }
            return d;
        }

        static bool SameText(string a, string b)
        {
            int d = a.Length ^ b.Length;
            for (int i = 0; i < a.Length && i < b.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        class Reader
        {
            readonly Stream s;
            readonly byte[] b = new byte[16384];
            int p, n;
            public Reader(Stream s) { this.s = s; }

            public int Byte()
            {
                if (p == n) { n = s.Read(b, 0, b.Length); p = 0; if (n <= 0) { n = 0; throw new EndOfStreamException(); } }
                return b[p++];
            }

            public void Read(byte[] d, int len)
            {
                int o = 0;
                while (o < len)
                {
                    if (p == n) { d[o++] = (byte)Byte(); continue; }
                    int k = Math.Min(len - o, n - p);
                    Buffer.BlockCopy(b, p, d, o, k);
                    p += k; o += k;
                }
            }

            public void Skip(int len) { while (len-- > 0) Byte(); }

            public string Line()
            {
                var sb = new StringBuilder();
                while (true)
                {
                    int c = Byte();
                    if (c == '\n') return sb.ToString().TrimEnd('\r');
                    if (sb.Length > 8192) throw new InvalidDataException();
                    sb.Append((char)c);
                }
            }
        }
    }

    static class Certs
    {
        // Certificado próprio desta instalação, com os IPs atuais. A chave privada não sai do PC.
        public static X509Certificate2 Load(string dir, List<IPAddress> ips)
        {
            string file = Path.Combine(dir, "certificado.pfx"), tag = Path.Combine(dir, "certificado.txt");
            ips.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
            string want = string.Join(",", ips);
            if (File.Exists(file) && File.Exists(tag) && File.ReadAllText(tag) == want)
            {
                try
                {
                    var old = new X509Certificate2(file, "", X509KeyStorageFlags.UserKeySet);
                    if (old.NotAfter > DateTime.Now.AddDays(7)) return old;
                }
                catch (CryptographicException) { }
            }
            using (var rsa = new RSACng(2048))
            {
                var req = new CertificateRequest("CN=Som do Celular", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var san = new SubjectAlternativeNameBuilder();
                san.AddDnsName("localhost");
                san.AddIpAddress(IPAddress.Loopback);
                foreach (var ip in ips) san.AddIpAddress(ip);
                req.CertificateExtensions.Add(san.Build());
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
                using (var c = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(390)))
                    File.WriteAllBytes(file, c.Export(X509ContentType.Pfx, ""));
                File.WriteAllText(tag, want);
            }
            return new X509Certificate2(file, "", X509KeyStorageFlags.UserKeySet);
        }
    }
}
