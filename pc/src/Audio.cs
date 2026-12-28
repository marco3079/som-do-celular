// Motor de áudio: WASAPI compartilhado no menor período que o driver aceitar.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SomDoCelular
{
    #region COM
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection list);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice dev);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out int n);
        void Item(int i, out IMMDevice dev);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out int n);
        void GetAt(int i, out PropKey k);
        void GetValue(ref PropKey k, out PropVariant v);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropKey { public Guid Fmt; public int Pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Vt; public ushort R1, R2, R3; public IntPtr P; public IntPtr P2; }

    // IAudioClient + IAudioClient2 + IAudioClient3, na ordem da vtable.
    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient3
    {
        [PreserveSig] int Initialize(int share, int flags, long buffer, long period, IntPtr fmt, IntPtr session);
        void GetBufferSize(out int frames);
        void GetStreamLatency(out long t);
        void GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int share, IntPtr fmt, IntPtr closest);
        void GetMixFormat(out IntPtr fmt);
        void GetDevicePeriod(out long def, out long min);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr h);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void IsOffloadCapable(int cat, out int yes);
        void SetClientProperties(IntPtr p);
        void GetBufferSizeLimits(IntPtr fmt, int ev, out long min, out long max);
        [PreserveSig] int GetSharedModeEnginePeriod(IntPtr fmt, out int def, out int fund, out int min, out int max);
        [PreserveSig] int GetCurrentSharedModeEnginePeriod(out IntPtr fmt, out int cur);
        [PreserveSig] int InitializeSharedAudioStream(int flags, int period, IntPtr fmt, IntPtr session);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        void GetBuffer(int frames, out IntPtr data);
        void ReleaseBuffer(int frames, int flags);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long qpc);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }
    #endregion

    class AudioDevice
    {
        public string Id, Name;
        public override string ToString() { return Name; }
    }

    static class Native
    {
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int idx);
        [DllImport("avrt.dll")]
        public static extern bool AvRevertMmThreadCharacteristics(IntPtr h);
        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PropVariant v);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
    }

    static class Devices
    {
        public const int Render = 0, Capture = 1;

        public static IMMDeviceEnumerator Enumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        public static List<AudioDevice> List(int flow)
        {
            var r = new List<AudioDevice>();
            var en = Enumerator();
            IMMDeviceCollection col; int n;
            en.EnumAudioEndpoints(flow, 1, out col);
            col.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d; string id; IPropertyStore ps; PropVariant v;
                col.Item(i, out d);
                d.GetId(out id);
                d.OpenPropertyStore(0, out ps);
                var key = new PropKey { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
                ps.GetValue(ref key, out v);
                string name = v.Vt == 31 ? Marshal.PtrToStringUni(v.P) : id;
                Native.PropVariantClear(ref v);
                r.Add(new AudioDevice { Id = id, Name = name });
            }
            return r;
        }

        public static string DefaultId(int flow)
        {
            IMMDevice d; string id;
            if (Enumerator().GetDefaultAudioEndpoint(flow, 0, out d) != 0) return null;
            d.GetId(out id);
            return id;
        }
    }

    // Um stream WASAPI aberto. Usado para tocar, para a entrada por cabo e para os testes (loopback).
    class WasapiStream : IDisposable
    {
        public IAudioClient3 Client;
        public object Service;
        public int Rate, Channels, Bits, BufferFrames, PeriodFrames;
        public bool IsFloat;
        public string DeviceId;
        public readonly AutoResetEvent Ready = new AutoResetEvent(false);

        public WasapiStream(string id, int flow, bool loopback)
        {
            var en = Devices.Enumerator();
            IMMDevice dev;
            int hr = string.IsNullOrEmpty(id) ? en.GetDefaultAudioEndpoint(flow, 0, out dev) : en.GetDevice(id, out dev);
            if (hr != 0) throw new InvalidOperationException("Dispositivo de áudio indisponível");
            dev.GetId(out DeviceId);

            Open(dev);
            IntPtr fmt;
            Client.GetMixFormat(out fmt);
            try
            {
                Channels = Marshal.ReadInt16(fmt, 2);
                Rate = Marshal.ReadInt32(fmt, 4);
                Bits = Marshal.ReadInt16(fmt, 14);
                int tag = (ushort)Marshal.ReadInt16(fmt, 0);
                IsFloat = tag == 3 || (tag == 0xFFFE && Marshal.ReadInt32(fmt, 24) == 3);
                if (!(IsFloat && Bits == 32) && Bits != 16)
                    throw new InvalidOperationException("Formato de áudio não suportado");

                const int EVENT = 0x40000, LOOPBACK = 0x20000;
                int def, fund, min, max;
                bool ok = false;
                if (!loopback && Client.GetSharedModeEnginePeriod(fmt, out def, out fund, out min, out max) == 0)
                {
                    ok = Client.InitializeSharedAudioStream(EVENT, min, fmt, IntPtr.Zero) == 0;
                    PeriodFrames = min;
                }
                if (!ok)
                {
                    // Um cliente cuja inicialização falhou não pode ser reaproveitado.
                    Marshal.ReleaseComObject(Client);
                    Open(dev);
                    hr = Client.Initialize(0, loopback ? EVENT | LOOPBACK : EVENT, 0, 0, fmt, IntPtr.Zero);
                    if (hr != 0) Marshal.ThrowExceptionForHR(hr);
                    long d, m;
                    Client.GetDevicePeriod(out d, out m);
                    PeriodFrames = (int)(d * Rate / 10000000);
                }
            }
            finally { Marshal.FreeCoTaskMem(fmt); }

            Client.GetBufferSize(out BufferFrames);
            Client.SetEventHandle(Ready.SafeWaitHandle.DangerousGetHandle());
            var iid = flow == Devices.Render && !loopback ? typeof(IAudioRenderClient).GUID : typeof(IAudioCaptureClient).GUID;
            Client.GetService(ref iid, out Service);
        }

        void Open(IMMDevice dev)
        {
            object o;
            var iid = typeof(IAudioClient3).GUID;
            dev.Activate(ref iid, 23, IntPtr.Zero, out o);
            Client = (IAudioClient3)o;
        }

        public void Dispose()
        {
            try { Client.Stop(); } catch { }
            if (Service != null) Marshal.ReleaseComObject(Service);
            if (Client != null) Marshal.ReleaseComObject(Client);
            Ready.Dispose();
        }
    }

    // Recebe som de UMA fonte por vez (a última a conectar) e toca com o menor buffer estável.
    class Player
    {
        const int Cap = 1 << 16, Mask = Cap - 1;
        readonly float[] ring = new float[Cap * 2];
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        long wr;                // próximo frame a escrever
        double rd;              // posição fracionária de leitura
        int srcRate = 48000;
        double avgFill, target; // em frames da fonte
        float gain, lastL, lastR;
        bool playing;
        object owner;
        volatile bool reopen, stop;
        long lastData;
        int goodFrames;

        public volatile float Volume = 1f;
        public volatile int MinBufferMs = 5, HintMs;
        public volatile string DeviceId = "";
        public volatile string Source = "";
        public volatile string Error = "";
        public volatile int Underruns;
        public volatile float BufferMs, OutputMs;

        public void Start()
        {
            var t = new Thread(Run) { IsBackground = true, Name = "audio", Priority = ThreadPriority.Highest };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        public void Stop() { stop = true; wake.Set(); }
        public void Reopen() { reopen = true; }
        public bool Active { get { return owner != null; } }

        public void Begin(object who, string name)
        {
            lock (gate)
            {
                owner = who; Source = name;
                playing = false; wr = 0; rd = 0; Underruns = 0; HintMs = 0;
                target = 0; avgFill = 0;
                lastData = Environment.TickCount;
            }
            wake.Set();
        }

        public bool IsOwner(object who) { return ReferenceEquals(owner, who); }

        public void End(object who)
        {
            lock (gate) if (ReferenceEquals(owner, who)) { owner = null; Source = ""; playing = false; }
        }

        // PCM 16 bits little-endian estéreo. Devolve false se outra fonte assumiu.
        public bool Write16(object who, byte[] b, int off, int frames, int rate)
        {
            lock (gate)
            {
                if (!Accept(who, rate)) return false;
                for (int i = 0; i < frames; i++, off += 4)
                {
                    int p = (int)(wr & Mask) * 2;
                    ring[p] = (short)(b[off] | b[off + 1] << 8) / 32768f;
                    ring[p + 1] = (short)(b[off + 2] | b[off + 3] << 8) / 32768f;
                    wr++;
                }
                return true;
            }
        }

        public bool WriteSilence(object who, int frames, int rate)
        {
            lock (gate)
            {
                if (!Accept(who, rate)) return false;
                for (int i = 0; i < frames; i++, wr++)
                {
                    int p = (int)(wr & Mask) * 2;
                    ring[p] = 0; ring[p + 1] = 0;
                }
                return true;
            }
        }

        bool Accept(object who, int rate)
        {
            if (!ReferenceEquals(owner, who)) return false;
            if (rate != srcRate) { srcRate = rate; wr = 0; rd = 0; playing = false; target = 0; }
            lastData = Environment.TickCount;
            return true;
        }

        void Run()
        {
            while (!stop)
            {
                // Sem fonte conectada o dispositivo fica fechado: custo zero durante o jogo.
                if (owner == null) { wake.WaitOne(); continue; }
                try { Session(); Error = ""; }
                catch (Exception e) { Error = e.Message; Thread.Sleep(500); }
            }
        }

        unsafe void Session()
        {
            reopen = false;
            int task = 0;
            IntPtr mm = Native.AvSetMmThreadCharacteristicsW("Pro Audio", ref task);
            using (var s = new WasapiStream(DeviceId, Devices.Render, false))
            {
                var rc = (IAudioRenderClient)s.Service;
                int want = Math.Min(s.BufferFrames, s.PeriodFrames * 2);
                OutputMs = want * 1000f / s.Rate;
                gain = 0;
                bool started = false;
                try
                {
                    while (!stop && !reopen)
                    {
                        int pad;
                        s.Client.GetCurrentPadding(out pad);
                        int n = want - pad;
                        if (n > 0)
                        {
                            IntPtr p;
                            rc.GetBuffer(n, out p);
                            Fill(p, n, s);
                            rc.ReleaseBuffer(n, 0);
                        }
                        if (!started) { s.Client.Start(); started = true; }
                        if (!s.Ready.WaitOne(1000)) throw new InvalidOperationException("A saída de áudio parou de responder");
                        if (owner == null && gain < 0.001f) break;
                    }
                }
                finally { if (mm != IntPtr.Zero) Native.AvRevertMmThreadCharacteristics(mm); }
            }
        }

        unsafe void Fill(IntPtr dst, int n, WasapiStream s)
        {
            float* f = (float*)dst;
            short* i16 = (short*)dst;
            int ch = s.Channels;
            float vol = Volume;
            lock (gate)
            {
                double minT = Math.Max(MinBufferMs, HintMs) * srcRate / 1000.0;
                double need = (double)n * srcRate / s.Rate + 4;
                if (target < Math.Max(minT, need)) target = Math.Max(minT, need);

                double fill = wr - rd;
                if (!playing && owner != null && fill >= target)
                {
                    rd = wr - target; // descarta o que envelheceu esperando
                    if (rd < 1) rd = 1;
                    avgFill = wr - rd;
                    playing = true;
                }
                if (playing && (avgFill > target + srcRate * 0.025 || wr - rd > target + srcRate * 0.2))
                {
                    rd = wr - target; // acumulou atraso (rajada da rede): volta ao alvo com fade
                    avgFill = target;
                    gain = 0;
                }

                double corr = 0;
                if (playing)
                {
                    avgFill += ((wr - rd) - avgFill) * 0.02;
                    // Compensa a diferença entre os relógios; sobra acima de 5 ms é drenada mais rápido.
                    double over = avgFill - target, lim = over > srcRate * 0.005 ? 0.012 : 0.004;
                    corr = over / Math.Max(target, 1) * 0.004;
                    if (over > srcRate * 0.005) corr = lim;
                    if (corr > lim) corr = lim; else if (corr < -lim) corr = -lim;
                }
                double step = (double)srcRate / s.Rate * (1 + corr);

                for (int k = 0; k < n; k++)
                {
                    if (playing && rd + 3 >= wr)
                    {
                        playing = false;
                        Underruns++;
                        goodFrames = 0;
                        target = Math.Min(target + srcRate * 0.003, srcRate * 0.12);
                    }
                    if (playing)
                    {
                        long i1 = (long)rd;
                        float t = (float)(rd - i1);
                        int a = (int)((i1 - 1) & Mask) * 2, b = (int)(i1 & Mask) * 2;
                        int c = (int)((i1 + 1) & Mask) * 2, d = (int)((i1 + 2) & Mask) * 2;
                        lastL = Hermite(ring[a], ring[b], ring[c], ring[d], t);
                        lastR = Hermite(ring[a + 1], ring[b + 1], ring[c + 1], ring[d + 1], t);
                        rd += step;
                        if (gain < 1) gain = Math.Min(1, gain + 1 / 96f);
                    }
                    else if (gain > 0) gain = Math.Max(0, gain - 1 / 96f);

                    float l = lastL * gain * vol, r = lastR * gain * vol;
                    if (l > 1) l = 1; else if (l < -1) l = -1;
                    if (r > 1) r = 1; else if (r < -1) r = -1;
                    if (s.IsFloat)
                    {
                        if (ch == 1) *f++ = (l + r) * 0.5f;
                        else { *f++ = l; *f++ = r; for (int q = 2; q < ch; q++) *f++ = 0; }
                    }
                    else
                    {
                        if (ch == 1) *i16++ = (short)((l + r) * 16383);
                        else { *i16++ = (short)(l * 32767); *i16++ = (short)(r * 32767); for (int q = 2; q < ch; q++) *i16++ = 0; }
                    }
                }

                // Rede estável por 10 s: tenta 1 ms a menos.
                if (playing)
                {
                    goodFrames += n;
                    if (goodFrames > s.Rate * 10) { goodFrames = 0; target -= srcRate * 0.001; }
                }
                BufferMs = playing ? (float)(avgFill * 1000 / srcRate) : 0;
            }
        }

        static float Hermite(float a, float b, float c, float d, float t)
        {
            float c1 = 0.5f * (c - a);
            float c2 = a - 2.5f * b + 2 * c - 0.5f * d;
            float c3 = 0.5f * (d - a) + 1.5f * (b - c);
            return ((c3 * t + c2) * t + c1) * t + b;
        }

        public int IdleMs { get { return Environment.TickCount - (int)lastData; } }
    }

    // Entrada por cabo: repassa um dispositivo de gravação do Windows para o Player.
    class CableInput
    {
        readonly Player player;
        volatile bool stop;
        public readonly string Name;
        public volatile string Error = "";
        readonly string id;

        public CableInput(Player p, AudioDevice d)
        {
            player = p; id = d.Id; Name = d.Name;
            new Thread(Run) { IsBackground = true, Name = "cabo", Priority = ThreadPriority.Highest }.Start();
        }

        public void Stop() { stop = true; }

        unsafe void Run()
        {
            int task = 0;
            IntPtr mm = Native.AvSetMmThreadCharacteristicsW("Pro Audio", ref task);
            try
            {
                using (var s = new WasapiStream(id, Devices.Capture, false))
                {
                    var cc = (IAudioCaptureClient)s.Service;
                    var buf = new byte[s.BufferFrames * 4];
                    player.Begin(this, "Cabo: " + Name);
                    s.Client.Start();
                    while (!stop)
                    {
                        s.Ready.WaitOne(500);
                        while (true)
                        {
                            IntPtr p; int n, flags; long a, b;
                            if (cc.GetBuffer(out p, out n, out flags, out a, out b) != 0 || n == 0) break;
                            Pcm.ToStereo16(p, n, s, (flags & 2) != 0, buf);
                            cc.ReleaseBuffer(n);
                            if (!player.Write16(this, buf, 0, n, s.Rate)) { stop = true; break; }
                        }
                    }
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                player.End(this);
                stop = true;
                if (mm != IntPtr.Zero) Native.AvRevertMmThreadCharacteristics(mm);
            }
        }

        public bool Running { get { return !stop; } }
    }

    static class Pcm
    {
        public static unsafe void ToStereo16(IntPtr src, int n, WasapiStream s, bool silent, byte[] dst)
        {
            fixed (byte* d8 = dst)
            {
                short* d = (short*)d8;
                float* f = (float*)src; short* i = (short*)src;
                int ch = s.Channels, r = ch > 1 ? 1 : 0;
                for (int k = 0; k < n; k++)
                {
                    if (silent) { *d++ = 0; *d++ = 0; continue; }
                    if (s.IsFloat) { *d++ = To16(f[k * ch]); *d++ = To16(f[k * ch + r]); }
                    else { *d++ = i[k * ch]; *d++ = i[k * ch + r]; }
                }
            }
        }

        static short To16(float v)
        {
            v *= 32767;
            return (short)(v > 32767 ? 32767 : v < -32768 ? -32768 : v);
        }
    }
}
