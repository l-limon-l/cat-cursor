using Microsoft.Win32;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

/// Use the Windows menu for navigation, focus, accessibility and monitor placement.
/// The check column and the style previews have independent sizes.
sealed class TrayMenu : ToolStripProfessionalRenderer
{
    readonly Color paper, ink, hover, line;
    readonly float scale;
    public TrayMenu()
    {
        bool dark = false;
        try { dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0; }
        catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException) { }
        paper = dark ? Color.FromArgb(37, 37, 40) : Color.FromArgb(253, 253, 253);
        ink = dark ? Color.WhiteSmoke : Color.FromArgb(29, 29, 33);
        hover = dark ? Color.FromArgb(62, 62, 66) : Color.FromArgb(234, 236, 240);
        line = dark ? Color.FromArgb(76, 76, 81) : Color.FromArgb(217, 218, 222);
        Native.GetCursorPos(out var p); scale = (float)Native.Scale(p);
        RoundedEdges = false;
    }
    public void Format(ToolStripDropDownMenu menu, bool pictures = false)
    {
        menu.ShowImageMargin = pictures;
        menu.ShowCheckMargin = true;
        int side = (int)Math.Round((pictures ? 26 : 16) * scale);
        menu.ImageScalingSize = new Size(side, side);
        menu.Renderer = SystemInformation.HighContrast ? (ToolStripRenderer)new ToolStripSystemRenderer() : this;
    }
    public ToolStripMenuItem Item(string text, Action click = null, bool on = false)
    {
        int pad = (int)Math.Round(5 * scale);
        var item = new ToolStripMenuItem(text.Replace("&", "&&")) { Checked = on, Padding = new Padding(3, pad, 3, pad) };
        if (click != null) item.Click += (s, e) => click();
        return item;
    }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(paper);
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using (var p = new Pen(line)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        using (var brush = new SolidBrush(e.Item.Selected && e.Item.Enabled ? hover : paper))
            e.Graphics.FillRectangle(brush, 1, 0, e.Item.Width - 2, e.Item.Height);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? ink : SystemColors.GrayText;
        base.OnRenderItemText(e);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = ink;
        base.OnRenderArrow(e);
    }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var rect = e.ImageRectangle;
        float x = rect.Left + rect.Width * 0.5f, y = e.Item.Height * 0.5f;
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(ink, 1.9f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            e.Graphics.DrawLines(pen, new[] { new PointF(x - 5 * scale, y), new PointF(x - 1.5f * scale, y + 3.3f * scale), new PointF(x + 5 * scale, y - 4 * scale) });
        e.Graphics.Restore(state);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        using (var pen = new Pen(line)) e.Graphics.DrawLine(pen, 9, y, e.Item.Width - 9, y);
    }
}
