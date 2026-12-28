// Compara a versão aberta com as publicadas no GitHub. Só avisa: não baixa nem executa nada.
using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace SomDoCelular
{
    class Versao
    {
        const string Repo = "marco3079/som-do-celular";
        public static readonly Version Atual = typeof(Versao).Assembly.GetName().Version;

        // Estados: verificando, em-dia, nova, falhou
        public volatile string State = "verificando";
        public volatile string Nova = "";
        public event Action Changed; // vem de outra thread
        int busy;

        public static string Texto { get { return Atual.ToString(3); } }

        public string Page
        {
            get { return "https://github.com/" + Repo + "/releases" + (Nova == "" ? "" : "/tag/v" + Nova); }
        }

        public void Check()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            Set("verificando");
            new Thread(() =>
            {
                string s;
                try
                {
                    string v = Newest(Download());
                    Nova = v != "" && new Version(v) > new Version(Texto) ? v : "";
                    s = v == "" ? "falhou" : Nova != "" ? "nova" : "em-dia";
                }
                catch (Exception) { s = "falhou"; } // sem internet, limite do GitHub ou resposta inesperada
                busy = 0;
                Set(s);
            }) { IsBackground = true, Name = "versao" }.Start();
        }

        void Set(string s)
        {
            State = s;
            var c = Changed; if (c != null) c();
        }

        static string Download()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases?per_page=20");
            q.UserAgent = "SomDoCelular"; // o GitHub exige um nome; nada do usuário é enviado
            q.Accept = "application/vnd.github+json";
            q.Timeout = q.ReadWriteTimeout = 10000;
            using (var r = q.GetResponse())
            using (var t = new StreamReader(r.GetResponseStream())) return t.ReadToEnd();
        }

        // Só contam as versões que trazem o executável do PC.
        public static string Newest(string json)
        {
            Version best = null;
            foreach (Match m in Regex.Matches(json, "/releases/download/v(\\d{1,5}\\.\\d{1,5}\\.\\d{1,5})/SomDoCelular\\.exe\""))
            {
                var v = new Version(m.Groups[1].Value);
                if (best == null || v > best) best = v;
            }
            return best == null ? "" : best.ToString();
        }

        // Estado para a página web.
        public string Json()
        {
            return "{\"atual\":\"" + Texto + "\",\"estado\":\"" + State + "\",\"nova\":\"" + Nova + "\"}";
        }
    }
}
