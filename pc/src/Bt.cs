// Recebe o som do celular por Bluetooth (A2DP): o Windows 10 2004+ faz o PC agir como caixa de som.
// O áudio vai direto para a saída padrão do Windows, sem passar pelo Player.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Audio;

namespace SomDoCelular
{
    class BtDevice
    {
        public string Id, Name;
        public override string ToString() { return Name; }
    }

    class Bt : IDisposable
    {
        // Estados: verificando, antigo, sem, desligado, pronto, conectando, conectado
        public string State = "verificando", Error = "", Connected = "";
        public string AutoId = "";          // último celular usado: reconecta sozinho
        public event Action Changed;        // pode vir de qualquer thread
        readonly object gate = new object();
        readonly List<BtDevice> list = new List<BtDevice>();
        DeviceWatcher watcher;
        AudioPlaybackConnection conn;
        bool checking;

        public List<BtDevice> Devices { get { lock (gate) return new List<BtDevice>(list); } }

        void Set(string state, string error)
        {
            State = state; Error = error;
            var c = Changed; if (c != null) c();
        }

        // Pode ser chamado várias vezes: percebe quando o adaptador é ligado ou retirado.
        public async Task Check()
        {
            lock (gate) { if (checking) return; checking = true; }
            try
            {
                if (Environment.OSVersion.Version.Build < 19041) { if (State != "antigo") Set("antigo", ""); return; }
                var a = await Wait(BluetoothAdapter.GetDefaultAsync());
                string s = "sem";
                if (a != null)
                {
                    var r = await Wait(a.GetRadioAsync());
                    s = r != null && r.State == RadioState.On ? "pronto" : "desligado";
                }
                if (s != "pronto") { Disconnect(); if (State != s) Set(s, ""); return; }
                if (State != "conectando" && State != "conectado" && State != "pronto") Set("pronto", "");
                if (watcher == null) Watch();
            }
            catch (Exception e) { Set("sem", e.Message); }
            finally { lock (gate) checking = false; }
        }

        // O compilador do .NET Framework não aceita await direto nas operações do Windows.
        static Task<T> Wait<T>(IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, st) =>
            {
                if (st == AsyncStatus.Completed) t.TrySetResult(o.GetResults());
                else t.TrySetException(o.ErrorCode ?? new OperationCanceledException());
            };
            return t.Task;
        }

        static Task Wait(IAsyncAction op)
        {
            var t = new TaskCompletionSource<bool>();
            op.Completed = (o, st) =>
            {
                if (st == AsyncStatus.Completed) t.TrySetResult(true);
                else t.TrySetException(o.ErrorCode ?? new OperationCanceledException());
            };
            return t.Task;
        }

        void Watch()
        {
            watcher = DeviceInformation.CreateWatcher(AudioPlaybackConnection.GetDeviceSelector());
            watcher.Added += (w, d) =>
            {
                lock (gate)
                {
                    if (!ReferenceEquals(w, watcher)) return; // busca antiga, já trocada
                    list.RemoveAll(x => x.Id == d.Id);
                    list.Add(new BtDevice { Id = d.Id, Name = string.IsNullOrEmpty(d.Name) ? "Celular" : d.Name });
                }
                var c = Changed; if (c != null) c();
                if (d.Id == AutoId && State == "pronto") { var t = Connect(d.Id); }
            };
            watcher.Removed += (w, d) =>
            {
                lock (gate) { if (!ReferenceEquals(w, watcher)) return; list.RemoveAll(x => x.Id == d.Id); }
                var c = Changed; if (c != null) c();
            };
            watcher.Updated += (w, d) => { };
            watcher.Start();
        }

        // Refaz a lista de celulares pareados. Não mexe em uma conexão em uso.
        public void Refresh()
        {
            if (State != "conectado" && State != "conectando")
            {
                DeviceWatcher old;
                lock (gate) { old = watcher; watcher = null; list.Clear(); }
                if (old != null) try { old.Stop(); } catch (InvalidOperationException) { }
                Set("verificando", "");
            }
            var t = Check();
        }

        public async Task Connect(string id)
        {
            BtDevice dev;
            lock (gate)
            {
                dev = list.Find(x => x.Id == id);
                if (dev == null || State == "conectando") return;
                State = "conectando";
            }
            Drop();
            Set("conectando", "");
            try
            {
                var c = AudioPlaybackConnection.TryCreateFromId(id);
                if (c == null) { Set("pronto", "O Windows não conseguiu usar este aparelho."); return; }
                conn = c;
                c.StateChanged += (x, o) =>
                {
                    if (!ReferenceEquals(conn, c)) return;
                    if (c.State == AudioPlaybackConnectionState.Opened) { Connected = dev.Name; Set("conectado", ""); }
                    else if (State == "conectado") { Connected = ""; Set("pronto", ""); }
                };
                await Wait(c.StartAsync());   // a partir daqui o celular também pode iniciar a conexão
                var r = await Wait(c.OpenAsync());
                if (r.Status == AudioPlaybackConnectionOpenResultStatus.Success)
                {
                    AutoId = id; Connected = dev.Name;
                    Set("conectado", "");
                    return;
                }
                string m = r.Status == AudioPlaybackConnectionOpenResultStatus.RequestTimedOut ? "O celular não respondeu. Ligue o Bluetooth dele e deixe-o por perto."
                    : r.Status == AudioPlaybackConnectionOpenResultStatus.DeniedBySystem ? "O Windows recusou a conexão." : "Não foi possível conectar.";
                Drop();
                Set("pronto", m);
            }
            catch (Exception e) { Drop(); Set("pronto", e.Message); }
        }

        void Drop()
        {
            var c = conn; conn = null; Connected = "";
            if (c != null) c.Dispose();
        }

        public void Disconnect()
        {
            bool was = conn != null;
            Drop();
            if (was) Set("pronto", "");
        }

        public void Dispose()
        {
            Changed = null;
            Drop();
            if (watcher != null) try { watcher.Stop(); } catch (InvalidOperationException) { }
        }

        // Estado para a página web.
        public string Json()
        {
            var s = new StringBuilder("{\"estado\":").Append(Str(State)).Append(",\"erro\":").Append(Str(Error))
                .Append(",\"nome\":").Append(Str(Connected)).Append(",\"aparelhos\":[");
            var l = Devices;
            for (int i = 0; i < l.Count; i++) s.Append(i > 0 ? "," : "").Append(Str(l[i].Name));
            return s.Append("]}").ToString();
        }

        static string Str(string v)
        {
            var s = new StringBuilder("\"");
            foreach (char c in v ?? "")
                if (c == '"' || c == '\\' || c < 32 || c > 126) s.Append("\\u").Append(((int)c).ToString("x4"));
                else s.Append(c);
            return s.Append('"').ToString();
        }
    }
}
