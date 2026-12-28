// Visual do menu do ícone perto do relógio.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SomDoCelular
{
    // Primeira linha do menu: nome em destaque e a situação embaixo.
    class ItemTitulo : ToolStripMenuItem
    {
        public static readonly Font Big = new Font("Segoe UI Semibold", 12.5f);
        public string State = "";

        public ItemTitulo(string text) : base(text) { }

        public override Size GetPreferredSize(Size s)
        {
            int w = Math.Max(TextRenderer.MeasureText(Text, Big).Width, TextRenderer.MeasureText(State, Font).Width);
            return new Size(w + 80, Big.Height + Font.Height + 14);
        }
    }

    class VisualMenu : ToolStripProfessionalRenderer
    {
        class Cores : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Tema.Card; } }
            public override Color ImageMarginGradientBegin { get { return Tema.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Tema.Card; } }
            public override Color ImageMarginGradientEnd { get { return Tema.Card; } }
            public override Color MenuBorder { get { return Tema.Line; } }
        }

        public VisualMenu() : base(new Cores()) { RoundedEdges = false; }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            bool on = e.Item.Enabled && (e.Item.Selected || e.Item.Pressed);
            using (var b = new SolidBrush(on ? Tema.Line : Tema.Card)) e.Graphics.FillRectangle(b, 2, 0, e.Item.Width - 3, e.Item.Height);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2, x = e.ToolStrip.Padding.Left + 4;
            using (var p = new Pen(Tema.Line)) e.Graphics.DrawLine(p, x, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var t = e.Item as ItemTitulo;
            if (t == null)
            {
                e.TextColor = e.Item.Enabled ? Tema.Ink : Tema.Soft;
                base.OnRenderItemText(e);
                return;
            }
            int x = e.TextRectangle.X, w = t.Width - x - 8;
            var f = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, t.Text, ItemTitulo.Big, new Rectangle(x, 5, w, ItemTitulo.Big.Height), Tema.Ink, f);
            TextRenderer.DrawText(e.Graphics, t.State, t.Font, new Rectangle(x, 6 + ItemTitulo.Big.Height, w, t.Font.Height + 2), t.Checked ? Tema.Accent : Tema.Soft, f);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            float k = e.Graphics.DpiX / 96f, x = e.ArrowRectangle.X + e.ArrowRectangle.Width / 2f, y = e.ArrowRectangle.Y + e.ArrowRectangle.Height / 2f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Tema.Soft, 1.5f * k)) e.Graphics.DrawLines(p, new[] { new PointF(x - 2 * k, y - 4 * k), new PointF(x + 2 * k, y), new PointF(x - 2 * k, y + 4 * k) });
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            float k = e.Graphics.DpiX / 96f, x = e.ImageRectangle.X + e.ImageRectangle.Width / 2f, y = e.Item.Height / 2f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Tema.Accent, 1.8f * k)) e.Graphics.DrawLines(p, new[] { new PointF(x - 5 * k, y), new PointF(x - 1.5f * k, y + 3.5f * k), new PointF(x + 5 * k, y - 4 * k) });
        }
    }
}
