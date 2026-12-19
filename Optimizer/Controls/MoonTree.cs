using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Optimizer {
    public sealed class MoonTree : TreeView, IThemeable {
        string[] rootNodes =
        {
            "cpu", "ram", "mobo", "gpu", "disk", "inet", "audio", "dev"
        };

        string _primaryItemTag = "_primary";

        public MoonTree()
        {
            this.DrawMode = TreeViewDrawMode.OwnerDrawAll;
            this.BackColor = ThemeManager.Current.WindowBg;
            this.ForeColor = ThemeManager.Current.TextPrimary;
            this.BorderStyle = BorderStyle.None;
            this.DoubleBuffered = true;
        }

        public void ApplyTheme(Palette palette)
        {
            if (Parent != null) BackColor = Parent.BackColor;
            ForeColor = palette.TextPrimary;
            ThemeManager.ThemeScrollbars(this);
            Invalidate();
        }

        private bool FindName(string name)
        {
            foreach (string x in rootNodes)
            {
                if (x == name) return true;
            }
            return false;
        }

        protected override void OnDrawNode(DrawTreeNodeEventArgs e)
        {
            Palette p = ThemeManager.Current;
            Graphics g = e.Graphics;

            Rectangle r = new Rectangle(0, e.Bounds.Y, this.ClientSize.Width, e.Bounds.Height);
            using (SolidBrush back = new SolidBrush(BackColor)) g.FillRectangle(back, r);

            if (e.Node.IsSelected)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF sr = new RectangleF(r.X + 2, r.Y + 1, r.Width - 4, r.Height - 2);
                using (GraphicsPath path = Draw.RoundedRect(sr, Draw.S(4)))
                using (SolidBrush b = new SolidBrush(p.Selection))
                {
                    g.FillPath(b, path);
                }
                g.SmoothingMode = SmoothingMode.None;
            }

            Color color;
            if (FindName(e.Node.Name)) color = p.TextSecondary;
            else if (e.Node.Tag != null && e.Node.Tag.ToString() == _primaryItemTag) color = p.AccentText;
            else color = p.TextPrimary;

            Rectangle textBounds = e.Node.Bounds;
            textBounds.Width += Draw.SI(3);

            TextRenderer.DrawText(g, e.Node.Text, this.Font, textBounds, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            SidebarNav.Glyph? glyph = GetHardwareGlyph(e.Node);
            if (glyph.HasValue)
            {
                int iconSize = Math.Min(Draw.SI(16), Math.Max(Draw.SI(12), e.Bounds.Height - Draw.SI(2)));

                // TreeView's owner-draw bounds begin at the row origin on some
                // Windows versions. Position the icon using the same indentation
                // model as the original ImageList rendering instead of subtracting
                // from e.Bounds.Left (which can put the glyph outside the client area).
                int iconX = e.Bounds.Left + Draw.SI(5) + (e.Node.Level * Draw.SI(15));
                int iconY = e.Bounds.Top + Math.Max(0, (e.Bounds.Height - iconSize) / 2);
                SidebarNav.PaintGlyph(g, glyph.Value, new Rectangle(iconX, iconY, iconSize, iconSize), color);
            }
        }

        private SidebarNav.Glyph? GetHardwareGlyph(TreeNode node)
        {
            SidebarNav.Glyph glyph;
            return TryGetHardwareGlyph(node.Name, out glyph) ? (SidebarNav.Glyph?)glyph : null;
        }

        private static bool TryGetHardwareGlyph(string name, out SidebarNav.Glyph glyph)
        {
            switch (name)
            {
                case "cpu":
                case "scpu":
                    glyph = SidebarNav.Glyph.Cpu;
                    return true;
                case "ram":
                case "sram":
                    glyph = SidebarNav.Glyph.Memory;
                    return true;
                case "gpu":
                case "sgpu":
                    glyph = SidebarNav.Glyph.Graphics;
                    return true;
                case "mobo":
                case "smobo":
                    glyph = SidebarNav.Glyph.Motherboard;
                    return true;
                case "disk":
                case "sdisk":
                case "drives":
                    glyph = SidebarNav.Glyph.HardDrive;
                    return true;
                case "inet":
                case "sinet":
                case "physicalAdapters":
                    glyph = SidebarNav.Glyph.NetworkAdapter;
                    return true;
                case "virtualAdapters":
                    glyph = SidebarNav.Glyph.Globe;
                    return true;
                case "audio":
                    glyph = SidebarNav.Glyph.Audio;
                    return true;
                case "dev":
                    glyph = SidebarNav.Glyph.Devices;
                    return true;
                case "keyboards":
                    glyph = SidebarNav.Glyph.Keyboard;
                    return true;
                case "pointings":
                    glyph = SidebarNav.Glyph.Mouse;
                    return true;
                case "opticals":
                    glyph = SidebarNav.Glyph.OpticalDisc;
                    return true;
                case "volumes":
                    glyph = SidebarNav.Glyph.Partition;
                    return true;
                case "removables":
                    glyph = SidebarNav.Glyph.RemovableDrive;
                    return true;
                case "os":
                    glyph = SidebarNav.Glyph.OperatingSystem;
                    return true;
                case "bios":
                    glyph = SidebarNav.Glyph.Bios;
                    return true;
                default:
                    glyph = SidebarNav.Glyph.Default;
                    return false;
            }
        }
    }
}