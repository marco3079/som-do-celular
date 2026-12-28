// Controles desenhados pelo programa, para a janela ter um visual só.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SomDoCelular
{
    static class Tema
    {
        public static readonly Color Back = Color.FromArgb(18, 20, 25), Card = Color.FromArgb(27, 30, 37), Field = Color.FromArgb(37, 41, 50),
            Line = Color.FromArgb(52, 57, 69), Ink = Color.FromArgb(236, 238, 243), Soft = Color.FromArgb(160, 166, 180), Accent = Color.FromArgb(94, 214, 160);

        public static GraphicsPath Round(RectangleF r, float d)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Box(Graphics g, Rectangle r, Color outside, Color fill, Color line, float radius)
        {
            float k = g.DpiX / 96f;
            g.Clear(outside);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), radius * 2 * k))
            using (var b = new SolidBrush(fill))
            using (var l = new Pen(line)) { g.FillPath(b, p); g.DrawPath(l, p); }
        }
    }

    class Cartao : Panel
    {
        public Cartao() { DoubleBuffered = true; BackColor = Tema.Card; }
        protected override void OnPaintBackground(PaintEventArgs e) { Tema.Box(e.Graphics, ClientRectangle, Tema.Back, Tema.Card, Tema.Line, 8); }
    }

    class Aba : RadioButton
    {
        bool hover;
        public Aba() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; AutoSize = false; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int h = (int)(3 * g.DpiX / 96f);
            g.Clear(Tema.Back);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Checked || hover ? Tema.Ink : Tema.Soft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Checked) using (var b = new SolidBrush(Tema.Accent)) g.FillRectangle(b, 0, Height - h, Width, h);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -6), Tema.Ink, Tema.Back);
        }
    }

    class Botao : Button
    {
        public bool Primary;
        bool hover;
        public Botao() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            bool p = Primary && Enabled;
            Color fill = p ? (hover ? ControlPaint.Light(Tema.Accent, 0.4f) : Tema.Accent) : hover && Enabled ? Tema.Line : Tema.Field;
            Tema.Box(e.Graphics, ClientRectangle, Tema.Card, fill, Focused && ShowFocusCues ? Tema.Ink : p ? fill : Tema.Line, 5);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, p ? Tema.Back : Enabled ? Tema.Ink : Tema.Soft,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class Lista : ComboBox
    {
        public Lista()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Tema.Field; ForeColor = Tema.Ink;
            ItemHeight = 22;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Tema.Line : Tema.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            var r = e.Bounds; r.Inflate(-6, 0);
            TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, r, Tema.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0xF || Width < 1 || Height < 1) return; // WM_PAINT
            using (var g = Graphics.FromHwnd(Handle))
            using (var bmp = new Bitmap(Width, Height, g))
            using (var o = Graphics.FromImage(bmp))
            {
                float k = g.DpiX / 96f;
                Tema.Box(o, ClientRectangle, Tema.Card, Tema.Field, Focused ? Tema.Accent : Tema.Line, 5);
                var r = new Rectangle((int)(8 * k), 0, Width - (int)(34 * k), Height);
                TextRenderer.DrawText(o, SelectedItem == null ? "Nenhum" : SelectedItem.ToString(), Font, r, Enabled ? Tema.Ink : Tema.Soft,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                float x = Width - 17 * k, y = Height / 2f - 2 * k;
                using (var p = new Pen(Tema.Soft, 1.6f * k)) o.DrawLines(p, new[] { new PointF(x - 4 * k, y), new PointF(x, y + 4 * k), new PointF(x + 4 * k, y) });
                g.DrawImageUnscaled(bmp, 0, 0);
            }
        }
    }

    class Deslizante : Control
    {
        public int Min, Max;
        int v;
        public event EventHandler ValueChanged;

        public Deslizante()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true; AccessibleRole = AccessibleRole.Slider; Cursor = Cursors.Hand;
        }

        public int Value
        {
            get { return v; }
            set
            {
                int n = Math.Max(Min, Math.Min(Max, value));
                if (n == v) return;
                v = n; Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        void At(int x)
        {
            float r = Height / 2f;
            Value = Min + (int)Math.Round((x - r) / Math.Max(1, Width - 2 * r) * (Max - Min));
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) At(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) At(e.X); base.OnMouseMove(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Value += Math.Sign(e.Delta) * 2; base.OnMouseWheel(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value--;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value++;
            else if (e.KeyCode == Keys.Home) Value = Min;
            else if (e.KeyCode == Keys.End) Value = Max;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = g.DpiX / 96f, r = Height / 2f, t = 4 * k, kn = 7 * k;
            float x = r + (Width - 2 * r) * (v - Min) / Math.Max(1, Max - Min);
            g.Clear(Tema.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var a = Tema.Round(new RectangleF(r - t, r - t / 2, Width - 2 * r + 2 * t, t), t))
            using (var b = new SolidBrush(Tema.Line)) g.FillPath(b, a);
            using (var a = Tema.Round(new RectangleF(r - t, r - t / 2, x - r + 2 * t, t), t))
            using (var b = new SolidBrush(Tema.Accent)) g.FillPath(b, a);
            using (var b = new SolidBrush(Tema.Ink)) g.FillEllipse(b, x - kn, r - kn, 2 * kn, 2 * kn);
            if (Focused) using (var p = new Pen(Tema.Accent, 2 * k)) g.DrawEllipse(p, x - kn, r - kn, 2 * kn, 2 * kn);
        }
    }
}
