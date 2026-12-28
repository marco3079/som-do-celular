// Teste de ponta a ponta: envia cliques pela rede e mede quando eles saem no dispositivo de áudio.
// Uso: Teste.exe qr <texto>
//      Teste.exe lat base 0 - <saida>   (atraso do proprio dispositivo, sem o programa)
//      Teste.exe lat <udp|ws> <porta> <codigo> <parte do nome da saida> [segundos]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SomDoCelular
{
    static class Teste
    {
        const int Rate = 48000, Pack = 240;
        static readonly List<long> sent = new List<long>(), heard = new List<long>();
        static volatile bool stop;
        static volatile string fail = "";

        static int Main(string[] a)
        {
            if (a[0] == "qr")
            {
                var m = Qr.Encode(a[1]);
                for (int r = 0; r < 33; r++)
                {
                    var sb = new StringBuilder();
                    for (int c = 0; c < 33; c++) sb.Append(m[r, c] ? '1' : '0');
                    Console.WriteLine(sb);
                }
                return 0;
            }
            string id = null;
            foreach (var d in Devices.List(Devices.Render)) if (d.Name.Contains(a[4])) id = d.Id;
            if (id == null) { Console.WriteLine("saida nao encontrada"); return 1; }
            var t = new Thread(() => Listen(id)) { Priority = ThreadPriority.Highest };
            t.Start();
            Thread.Sleep(300);
            if (a[1] == "base") Base(id, a.Length > 5 ? int.Parse(a[5]) : 10);
            else Send(a[1] == "udp", int.Parse(a[2]), a[3], a.Length > 5 ? int.Parse(a[5]) : 10);
            Thread.Sleep(400);
            stop = true; t.Join();
            if (fail != "") { Console.WriteLine("falha na captura: " + fail); return 1; }

            var ms = new List<double>();
            foreach (long s in sent)
                foreach (long h in heard)
                    if (h > s) { double v = (h - s) * 1000.0 / Stopwatch.Frequency; if (v < 200) ms.Add(v); break; }
            ms.Sort();
            Console.WriteLine("cliques enviados: {0}, ouvidos: {1}", sent.Count, heard.Count);
            if (ms.Count == 0) return 1;
            Console.WriteLine("atraso ms: min {0:0.0}  mediana {1:0.0}  p95 {2:0.0}  max {3:0.0}", ms[0], ms[ms.Count / 2], ms[(int)(ms.Count * .95)], ms[ms.Count - 1]);
            return 0;
        }

        static unsafe void Listen(string id)
        {
            try
            {
                using (var s = new WasapiStream(id, Devices.Render, true))
                {
                    var cc = (IAudioCaptureClient)s.Service;
                    s.Client.Start();
                    long mute = 0;
                    while (!stop)
                    {
                        s.Ready.WaitOne(20);
                        IntPtr p; int n, fl; long pos, qpc;
                        while (cc.GetBuffer(out p, out n, out fl, out pos, out qpc) == 0 && n > 0)
                        {
                            float* f = (float*)p;
                            if ((fl & 2) == 0)
                                for (int i = 0; i < n; i++)
                                    if (Math.Abs(f[i * s.Channels]) > 0.2f)
                                    {
                                        // qpc vem em unidades de 100 ns
                                        long at = (long)(qpc / 1e7 * Stopwatch.Frequency) + (long)i * Stopwatch.Frequency / s.Rate;
                                        if (at > mute) { heard.Add(at); mute = at + Stopwatch.Frequency / 10; }
                                        break;
                                    }
                            cc.ReleaseBuffer(n);
                        }
                    }
                }
            }
            catch (Exception e) { fail = e.Message; }
        }

        // Toca cliques direto no dispositivo, com o menor buffer, para descontar o atraso dele.
        static unsafe void Base(string id, int secs)
        {
            using (var s = new WasapiStream(id, Devices.Render, false))
            {
                var rc = (IAudioRenderClient)s.Service;
                Console.WriteLine("periodo {0} frames, taxa {1}, buffer {2}", s.PeriodFrames, s.Rate, s.BufferFrames);
                int want = Math.Min(s.BufferFrames, s.PeriodFrames * 2);
                long next = Stopwatch.GetTimestamp() + Stopwatch.Frequency, end = next + secs * Stopwatch.Frequency;
                bool on = false;
                while (Stopwatch.GetTimestamp() < end)
                {
                    int pad; s.Client.GetCurrentPadding(out pad);
                    int n = want - pad;
                    if (n > 0)
                    {
                        IntPtr p; rc.GetBuffer(n, out p);
                        float* f = (float*)p;
                        bool click = Stopwatch.GetTimestamp() >= next && n >= 48;
                        for (int i = 0; i < n * s.Channels; i++) f[i] = click && i < 48 * s.Channels ? 0.75f : 0;
                        if (click) { sent.Add(Stopwatch.GetTimestamp()); next += Stopwatch.Frequency / 4; }
                        rc.ReleaseBuffer(n, 0);
                    }
                    if (!on) { s.Client.Start(); on = true; }
                    s.Ready.WaitOne(100);
                }
            }
        }

        static void Send(bool udp, int port, string token, int secs)
        {
            var mac = new HMACSHA256(Encoding.ASCII.GetBytes(token));
            UdpClient u = null; Stream s = null;
            if (udp) { u = new UdpClient(); u.Connect("127.0.0.1", port); }
            else
            {
                var c = new TcpClient("127.0.0.1", port) { NoDelay = true };
                var ssl = new SslStream(c.GetStream(), false, delegate { return true; });
                ssl.AuthenticateAsClient("localhost", null, System.Security.Authentication.SslProtocols.Tls12, false);
                s = ssl;
                byte[] h = Encoding.ASCII.GetBytes("GET /ws?k=" + token + "&r=48000 HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
                s.Write(h, 0, h.Length);
                var r = new byte[1024];
                int k = s.Read(r, 0, r.Length);
                string resp = Encoding.ASCII.GetString(r, 0, k);
                if (!resp.StartsWith("HTTP/1.1 101") || !resp.Contains("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=")) throw new Exception("handshake: " + resp);
            }
            uint ses = (uint)DateTime.UtcNow.Subtract(new DateTime(1970, 1, 1)).TotalSeconds;
            long t0 = Stopwatch.GetTimestamp();
            int total = secs * Rate / Pack;
            for (int i = 0; i < total; i++)
            {
                long due = t0 + (long)((double)i * Pack / Rate * Stopwatch.Frequency);
                while (Stopwatch.GetTimestamp() < due) Thread.SpinWait(50);
                var pcm = new byte[Pack * 4];
                if (i >= 200 && i % 50 == 0) // um clique a cada 250 ms, depois de 1 s
                {
                    for (int k = 0; k < 48; k++) { pcm[k * 4 + 1] = 0x60; pcm[k * 4 + 3] = 0x60; }
                    sent.Add(Stopwatch.GetTimestamp());
                }
                if (udp)
                {
                    var b = new byte[24 + pcm.Length];
                    b[0] = (byte)'S'; b[1] = (byte)'C'; b[2] = 1; b[3] = 1;
                    BitConverter.GetBytes(ses).CopyTo(b, 4);
                    BitConverter.GetBytes((uint)i + 1).CopyTo(b, 8);
                    BitConverter.GetBytes(Rate).CopyTo(b, 12);
                    pcm.CopyTo(b, 16);
                    Buffer.BlockCopy(mac.ComputeHash(b, 0, b.Length - 8), 0, b, b.Length - 8, 8);
                    u.Send(b, b.Length);
                }
                else
                {
                    var b = new byte[8 + pcm.Length]; // máscara zero: conteúdo igual
                    b[0] = 0x82; b[1] = 0xFE; b[2] = (byte)(pcm.Length >> 8); b[3] = (byte)pcm.Length;
                    pcm.CopyTo(b, 8);
                    s.Write(b, 0, b.Length);
                }
            }
            if (udp)
            {
                var ep = new System.Net.IPEndPoint(0, 0);
                byte[] r = null;
                while (u.Available > 0) r = u.Receive(ref ep);
                if (r != null && r.Length == 24) Console.WriteLine("status do PC: buffer {0} ms, saida {1} ms", BitConverter.ToUInt16(r, 12) / 10.0, BitConverter.ToUInt16(r, 14) / 10.0);
            }
            if (s != null) s.Close();
        }
    }
}
