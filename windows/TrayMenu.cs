using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class TrayMenu : ContextMenuStrip
{
    private readonly bool chinese;
    private readonly bool useMint;
    private readonly ToolStripMenuItem status;

    internal TrayMenu(bool chinese, Action open, Action quit)
    {
        this.chinese = chinese;
        useMint = !SystemInformation.HighContrast;
        status = new ToolStripMenuItem { Enabled = false, AccessibleRole = AccessibleRole.StaticText };
        var openItem = new ToolStripMenuItem(chinese ? "打开一刻" : "Open Yike", null, (sender, args) => open());
        var quitItem = new ToolStripMenuItem(chinese ? "退出一刻" : "Quit Yike", null, (sender, args) => quit());
        ShowImageMargin = false;
        if (useMint)
        {
            Renderer = new MintRenderer();
            string statusWidthText = chinese ? "设备用时记录已关闭" : "Device activity recording off";
            var textSize = TextRenderer.MeasureText(statusWidthText, Font);
            int rowWidth = Math.Max(chinese ? 174 : 203, textSize.Width + 42);
            int rowHeight = Math.Max(31, textSize.Height + 12);
            AutoSize = false;
            Size = new Size(rowWidth, 3 * rowHeight + 12);
            foreach (var item in new ToolStripItem[] { status, openItem, quitItem })
            {
                item.AutoSize = false;
                item.Size = new Size(rowWidth, rowHeight);
                item.Margin = Padding.Empty;
            }
            status.Margin = new Padding(0, 3, 0, 4);
        }
        Items.AddRange(new ToolStripItem[] { status, openItem, quitItem });
    }

    internal string UpdateRecording(bool recording)
    {
        status.Tag = recording;
        status.Text = recording
            ? (chinese ? "设备用时记录已开启" : "Device activity recording on")
            : (chinese ? "设备用时记录已关闭" : "Device activity recording off");
        return status.Text;
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        if (!useMint || Width < 14 || Height < 14) return;
        var previous = Region;
        using (var outline = Rounded(new Rectangle(0, 0, Width, Height), 12))
            Region = new Region(outline);
        if (previous != null) previous.Dispose();
    }

    private static GraphicsPath Rounded(Rectangle bounds, int corner)
    {
        var path = new GraphicsPath();
        int diameter = Math.Min(corner, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class MintRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color Surface = Color.FromArgb(248, 252, 244);
        private static readonly Color Outline = Color.FromArgb(194, 212, 200);
        private static readonly Color Status = Color.FromArgb(232, 241, 233);
        private static readonly Color Hover = Color.FromArgb(218, 236, 225);
        private static readonly Color Ink = Color.FromArgb(32, 55, 47);
        private static readonly Color Muted = Color.FromArgb(73, 94, 84);
        private static readonly Color Accent = Color.FromArgb(46, 103, 87);

        internal MintRenderer() { RoundedEdges = false; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs args)
        {
            args.Graphics.Clear(Surface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs args)
        {
            var bounds = new Rectangle(0, 0, args.ToolStrip.Width - 1, args.ToolStrip.Height - 1);
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = Rounded(bounds, 12))
            using (var pen = new Pen(Outline))
                args.Graphics.DrawPath(pen, border);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
        {
            if (args.Item.Tag is bool)
            {
                Fill(args, Status);
                using (var brush = new SolidBrush((bool)args.Item.Tag ? Accent : Muted))
                    args.Graphics.FillEllipse(brush, 15, (args.Item.Height - 7) / 2, 7, 7);
            }
            else if (args.Item.Selected || args.Item.Pressed) Fill(args, Hover);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
        {
            bool isStatus = args.Item.Tag is bool;
            int inset = isStatus ? 27 : 14;
            var bounds = new Rectangle(inset, 0, args.Item.Width - inset - 10, args.Item.Height);
            TextRenderer.DrawText(args.Graphics, args.Text, args.TextFont, bounds, isStatus ? Muted : Ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private static void Fill(ToolStripItemRenderEventArgs args, Color color)
        {
            var bounds = new Rectangle(6, 0, args.Item.Width - 12, args.Item.Height - 1);
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var background = Rounded(bounds, 9))
            using (var brush = new SolidBrush(color))
                args.Graphics.FillPath(brush, background);
        }
    }
}
