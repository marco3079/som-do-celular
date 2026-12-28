// Tela de carregamento e cartões da tela principal.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace SomDoCelular
{
    // Aparece enquanto o programa prepara o certificado, a rede e os dispositivos.
    class Carregamento : Form
    {
        const int MinMs = 700; // evita uma piscada quando tudo já está pronto
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 };
        readonly int start = Environment.TickCount;
        readonly Action<Action<string>> work;
        readonly Action<Exception> done;
        string step = "Iniciando...";
        volatile bool ready;
        bool ended;
        Exception error;

        // "work" roda em outra thread e informa o passo atual; "done" roda na janela.
        public Carregamento(Action<Action<string>> work, Action<Exception> done)
        {
            this.work = work; this.done = done;
            Text = "Som do Celular";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(380, 230);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tema.Back;
            DoubleBuffered = true;
            Icon = MainForm.MakeIcon();
            timer.Tick += delegate { Frame(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            timer.Start();
            new Thread(() =>
            {
                try { work(t => step = t); }
                catch (Exception x) { error = x; }
                ready = true;
            }) { IsBackground = true, Name = "carregar" }.Start();
        }

        void Frame()
        {
            Invalidate();
            if (!ready || ended || (error == null && Environment.TickCount - start < MinMs)) return;
            ended = true;
            timer.Stop();
            step = "Abrindo...";
            Refresh();
            done(error);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ended && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; // falta pouco: termina de abrir
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool all) { if (all) timer.Dispose(); base.Dispose(all); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = g.DpiX / 96f;
            using (var p = new Pen(Tema.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            using (var f = new Font("Segoe UI Semibold", 14f))
                TextRenderer.DrawText(g, "Som do Celular", f, new Rectangle(0, (int)(122 * k), Width, (int)(30 * k)), Tema.Ink, TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, step, Font, new Rectangle(0, (int)(158 * k), Width, (int)(24 * k)), Tema.Soft, TextFormatFlags.HorizontalCenter);
            g.TranslateTransform(Width / 2f - 32 * k, 44 * k);
            g.ScaleTransform(2 * k, 2 * k);
            MainForm.Bars(g, SystemInformation.UIEffectsEnabled ? (Environment.TickCount - start) / 1000f : -1);
        }
    }

    // Um modo de uso na tela principal: o cartão inteiro é um botão.
    class Modo : Button
    {
        readonly int kind; // 0 rede, 1 Bluetooth, 2 cabo
        readonly string desc;
        string state = "";
        bool on, hover;

        public Modo(int kind, string title, string desc)
        {
            this.kind = kind; Text = title; this.desc = desc;
            AccessibleDescription = desc;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
        }

        public void Show(string s, bool active)
        {
            if (s == state && active == on) return;
            state = s; on = active;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = g.DpiX / 96f;
            Tema.Box(g, ClientRectangle, Tema.Back, hover ? Tema.Field : Tema.Card, on ? Tema.Accent : Focused && ShowFocusCues ? Tema.Ink : Tema.Line, 8);
            int x = (int)(17 * k), w = Width - 2 * x;
            using (var f = new Font("Segoe UI Semibold", 11.5f))
                TextRenderer.DrawText(g, Text, f, new Rectangle(x, (int)(70 * k), w, (int)(26 * k)), Tema.Ink, TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, desc, Font, new Rectangle(x, (int)(98 * k), w, (int)(60 * k)), Tema.Soft, TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g, "●  " + state, Font, new Rectangle(x, (int)(178 * k), w, (int)(24 * k)), on ? Tema.Accent : Tema.Soft, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            g.TranslateTransform(20 * k, 22 * k);
            g.ScaleTransform(k, k);
            using (var p = new Pen(Tema.Accent, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(Tema.Accent))
            {
                if (kind == 0)
                {
                    g.DrawArc(p, -1, 4, 36, 36, 225, 90);
                    g.DrawArc(p, 6, 12, 22, 22, 225, 90);
                    g.FillEllipse(b, 14, 22, 6, 6);
                }
                else if (kind == 1)
                    g.DrawLines(p, new[] { new PointF(6, 9), new PointF(24, 24), new PointF(15, 32), new PointF(15, 1), new PointF(24, 9), new PointF(6, 24) });
                else
                {
                    g.DrawLine(p, 17, 1, 17, 7);
                    g.DrawRectangle(p, 12, 7, 10, 14);
                    g.DrawLine(p, 12, 13, 22, 13);
                    g.DrawLine(p, 17, 21, 17, 32);
                }
            }
        }
    }
}
