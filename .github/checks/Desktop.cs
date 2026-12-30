// Compiled into a separate test build on the Windows runner. Never shipped.
using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class DesktopCheck
{
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Native.RECT rect);
    static void Require(bool ok, string label)
    {
        File.AppendAllText("checks.txt", (ok ? "PASS " : "FAIL ") + label + Environment.NewLine);
        if (!ok) throw new Exception(label);
    }
    static void Pump(int ms)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(10); }
    }
    static Bitmap Shot(Rectangle r, string file)
    {
        var b = new Bitmap(r.Width, r.Height);
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        b.Save(file + ".png", System.Drawing.Imaging.ImageFormat.Png);
        return b;
    }
    static void TestDesktop()
    {
        Application.EnableVisualStyles();
        var app = new System.Windows.Application();
        var model = new Model(); model.Speak("en"); model.set.sounds = true;
        var overlay = new Overlay(model);
        var screen = Screen.PrimaryScreen.Bounds;
        var center = new Point(screen.Width / 2, screen.Height / 2);
        using (var form = new Form { StartPosition = FormStartPosition.Manual, Bounds = screen, FormBorderStyle = FormBorderStyle.None, BackColor = Color.FromArgb(30, 45, 62) })
        using (var tray = new Tray(model, overlay, app))
        {
            form.Show(); form.Activate();
            Native.SendInput(1, new[] { new Native.MOUSEINPUT { dx = 2, dy = 1, flags = 1 } }, Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
            Pump(250);
            Cursor.Position = center;
            long arrow = SystemPointer.Fingerprint();
            overlay.Start();
            try
            {
                for (int i = 0; i < 300 && (overlay.LayerHandle == IntPtr.Zero || arrow == SystemPointer.Fingerprint()); i++) Pump(100);
                Pump(1400);
                IntPtr layer = overlay.LayerHandle;
                Require(IsWindowVisible(layer) && SystemPointer.Fingerprint() != arrow, $"overlay and custom pointer {layer} {overlay.failed}");
                var area = new Rectangle(center.X - 180, center.Y - 140, 360, 240);
                Shot(area, "visible").Dispose();
                model.set.hideInCaptures = true; Pump(800);
                bool flag = Native.GetWindowDisplayAffinity(layer, out uint affinity);
                Shot(area, "excluded").Dispose();
                Require(flag && affinity == 0x11 && IsWindowVisible(layer), "capture exclusion on a live cat");
                model.set.hideInCaptures = false; Pump(700);
                Require(Native.GetWindowDisplayAffinity(layer, out affinity) && affinity == 0, "capture restored without restarting");
                var menu = tray.Menu;
                for (int i = 0; i < 2; i++)
                {
                    menu.Show(new Point(center.X - 100, center.Y - 110));
                    Pump(450);
                    Require(menu.Visible && !IsWindowVisible(layer) && SystemPointer.Fingerprint() == arrow, "menu owns the arrow");
                    Shot(Rectangle.Inflate(menu.Bounds, 12, 12), "tray").Dispose();
                    var sub = menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == Lang.L(i == 0 ? "menu.style" : "menu.updates"));
                    sub.ShowDropDown(); Pump(500);
                    Require(sub.DropDown.Visible && !IsWindowVisible(layer), "submenu stays clear");
                    Shot(Rectangle.Inflate(Rectangle.Union(menu.Bounds, sub.DropDown.Bounds), 8, 8), i == 0 ? "styles" : "updates").Dispose();
                    if (i == 1) sub.DropDownItems[2].PerformClick();
                    menu.Close(); Pump(500);
                    Require(!overlay.TrayOpen && IsWindowVisible(layer) && SystemPointer.Fingerprint() != arrow, "cat returns after menu");
                }
                model.set.hideInCaptures = true;
                model.Save();
                var copy = new Model();
                Require(!copy.set.autoUpdates && copy.set.hideInCaptures, "tray and capture preferences saved");
            }
            finally { overlay.Stop(); }
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (!args.Contains("--desktop")) File.AppendAllText(Path.Combine(Store.Folder, "run.txt"), Program.Exe + " " + string.Join(" ", args) + Environment.NewLine);
            if (args.Contains("--desktop")) { TestDesktop(); return 0; }
            if (args.Contains("--updated")) return 20;  // deliberately broken candidate for the rollback test
            if (!args.Contains("--fixture")) return Program.Main(args);
            return Program.Run(new[] { "--background" }, () =>
                ReleaseFeed.Check(ReleaseFeed.Current, (url, size) =>
                    File.ReadAllBytes(Path.Combine(Store.Folder, url.EndsWith("/latest") ? "release.json" : "package.zip"))),
                () => true);
        }
        catch (Exception ex) { File.AppendAllText("checks.txt", ex.ToString()); return 3; }
    }
}
