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
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string caption);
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
    // Deliberately ignore the alpha channel on a real layered window. The
    // background must stay visible around the cat even in this mode.
    static void Transparency(Point center, Color background)
    {
        using (var layer = new Layer(false, "Cat Cursor alpha test"))
        {
            var a = new Animator { heading = -0.55f };
            var style = Style.Builtins.First(s => s.id == "siamese").Copy();
            style.accessory = Accessory.santa; style.outlineWidth = 0;
            a.play(Act.walk);
            for (int i = 0; i < 4; i++)
            {
                float k = i < 2 ? 0.85f : 1.25f;
                int w = (int)Math.Ceiling(k * Rig.CanvasW) + 1, h = (int)Math.Ceiling(k * Rig.CanvasH) + 1;
                var dest = new Rectangle(center.X - w / 2 + i * 8, center.Y - h / 2, w, h);
                var s = layer.Canvas(w, h);
                a.heading -= 0.47f; a.step(0.04f);
                Still.Live(s, a, style, k);
                if (i == 3) Require(SetLayeredWindowAttributes(layer.Handle, 0, 255, 2), "simulate changed layer attributes");
                layer.Present(dest.X, dest.Y, 1);
                if (i == 0) layer.Show(true);
                Require(layer.Visible && layer.Bounds == dest, "successful frame after resize or layer reset " + i);
                if (i < 3)
                {
                    var at = new Native.POINT { x = dest.X, y = dest.Y }; var from = new Native.POINT();
                    var size = new Native.SIZE { w = w, h = h };
                    var blend = new Native.BLEND { alpha = 255, format = 0 };
                    Require(Native.UpdateLayeredWindow(layer.Handle, IntPtr.Zero, ref at, ref size, s.dc, ref from, 0, ref blend, 2),
                            "simulate lost compositor alpha " + i);
                }
                Pump(160);
                using (var shot = Shot(dest, "alpha-" + i))
                {
                    int clear = 0, dark = 0, pet = 0;
                    for (int y = 0; y < h; y += 3) for (int x = 0; x < w; x += 3)
                    {
                        var expected = s.bmp.GetPixel(x,y); var actual = shot.GetPixel(x,y);
                        if (expected.A == 0)
                        {
                            clear++;
                            if (actual.R + actual.G + actual.B < 15) dark++;
                        }
                        else if (expected.A == 255 && actual.R > background.R + 60) pet++;
                    }
                    Require(clear > 1000 && dark == 0 && pet > 40, $"desktop shows through {clear} clear samples, {dark} black, {pet} fur");
                }
            }
        }
    }
    // Never move the mouse or advance the pose. Losing the region in this
    // state used to leave the cached silhouette out of sync with Windows.
    static void Sitting(Point center, Color background)
    {
        using (var layer = new Layer(false, "Cat Cursor stationary test"))
        {
            var pointer = Cursor.Position;
            var style = Style.Builtins.First(s => s.id == "siamese").Copy();
            style.accessory = Accessory.santa; style.outlineWidth = 0;
            var a = new Animator { heading = -0.56f };
            a.play(Act.sit); a.seek(2);
            var s = layer.Canvas(206, 189);
            var dest = new Rectangle(center.X - s.w / 2, center.Y - s.h / 2, s.w, s.h);
            Still.Live(s, a, style, 0.85f);
            layer.Present(dest.X, dest.Y, 1); layer.Show(true); Pump(150);
            void LoseAlpha()
            {
                var at = new Native.POINT { x = dest.X, y = dest.Y }; var from = new Native.POINT();
                var size = new Native.SIZE { w = s.w, h = s.h };
                var blend = new Native.BLEND { alpha = 255, format = 0 };
                Require(Native.UpdateLayeredWindow(layer.Handle, IntPtr.Zero, ref at, ref size, s.dc, ref from, 0, ref blend, 2),
                        "simulate lost alpha while sitting");
                Pump(125);
            }
            using (var reference = Shot(dest, "sit-reference"))
            {
                int fur = 0;
                for (int y = 0; y < s.h; y++)
                    for (int x = 0; x < s.w; x++) if (reference.GetPixel(x, y).R > background.R + 60) fur++;
                Require(fur > 300 && !s.BlackBackdrop(), "stationary cat initially visible");
                Require(Native.SetWindowRgn(layer.Handle, IntPtr.Zero, false) != 0, "simulate lost region");
                LoseAlpha();
                using (var broken = Shot(dest, "sit-fault"))
                    Require(broken.GetPixel(4,4).R < 5, "reproduced an opaque black rectangle");
                layer.Present(dest.X, dest.Y, 1);
                LoseAlpha();
                using (var repaired = Shot(dest, "sit-restored"))
                    Require(repaired.GetPixel(4,4).ToArgb() == background.ToArgb(), "same pose restored its clipping region");

                for (int i = 0; i < 6; i++)
                {
                    bool inset = i % 2 == 0;
                    layer.Present(dest.X, dest.Y, 1, inset);
                    Pump(110);
                    Require(GetWindowRect(layer.Handle, out var rect) && rect.l == dest.Left + (inset ? 1 : 0) &&
                        rect.r == dest.Right && layer.Bounds == dest, "refresh changes only the transparent margin " + i);
                    using (var shot = Shot(dest, "sit-" + i))
                    {
                        int different = 0;
                        for (int y = 0; y < s.h; y++) for (int x = 0; x < s.w; x++)
                            if (reference.GetPixel(x,y) != shot.GetPixel(x,y)) different++;
                        Require(different == 0, $"idle redraw {i}, {different} changed pixels");
                    }
                }
                using (var g = Graphics.FromImage(s.bmp)) g.Clear(Color.Black);
                layer.Present(dest.X, dest.Y, 1); Pump(125);
                using (var rejected = Shot(dest, "sit-rejected"))
                    Require(s.BlackBackdrop() && layer.Alpha == 0 && layer.Visible &&
                            rejected.GetPixel(4,4).ToArgb() == background.ToArgb(), "reject black frame before desktop and OBS");
                Still.Live(s, a, style, 0.85f);
                layer.Present(dest.X, dest.Y, 1);
                Require(layer.Alpha == 255 && Cursor.Position == pointer, "resumed without mouse movement");
            }
        }
    }
    static void TestDesktop()
    {
        Application.EnableVisualStyles();
        using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
            Require(new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator),
                    "Windows started the desktop test with administrator rights");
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
            Transparency(center, form.BackColor);
            Sitting(center, form.BackColor);
            OverlayLog.Flush();
            string faults = File.ReadAllText(OverlayLog.FileName);
            Require(faults.Contains("region-lost") && faults.Contains("black-frame-rejected") &&
                    faults.Contains("layer-submit-failed") && faults.Contains("recovered=True"), "records mask, black bitmap and layer reset faults");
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
                ObsTest(overlay, model, tray, screen, center);
                model.set.hideInCaptures = false; Pump(700);
                Require(Native.GetWindowDisplayAffinity(layer, out affinity) && affinity == 0, "capture restored without restarting");
                PauseTest(overlay, model, center);
                var menu = tray.Menu;
                for (int i = 0; i < 3; i++)
                {
                    if (i == 2) model.Speak("ru");
                    menu.Show(new Point(center.X - 100, center.Y - 110));
                    Pump(450);
                    Require(menu.Visible && !IsWindowVisible(layer) && SystemPointer.Fingerprint() == arrow, "menu owns the arrow");
                    Shot(Rectangle.Inflate(menu.Bounds, 12, 12), i == 2 ? "ru-tray" : "tray").Dispose();
                    var sub = menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == Lang.L(i == 0 ? "menu.style" : "menu.updates"));
                    sub.ShowDropDown(); Pump(500);
                    Require(sub.DropDown.Visible && !IsWindowVisible(layer), "submenu stays clear");
                    Shot(Rectangle.Inflate(Rectangle.Union(menu.Bounds, sub.DropDown.Bounds), 8, 8), i == 0 ? "styles" : i == 1 ? "updates" : "ru-updates").Dispose();
                    if (i == 1) sub.DropDownItems[2].PerformClick();
                    if (i == 2) Require(sub.Text == "Обновления" && sub.DropDownItems[2].Text == "Автообновление", "Russian tray and updates submenu");
                    if (i == 2)
                    {
                        sub.HideDropDown();
                        var logs = menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == "Диагностика");
                        logs.ShowDropDown(); Pump(300);
                        Require(((ToolStripMenuItem)logs.DropDownItems[0]).ShortcutKeyDisplayString == "Ctrl+Alt+Shift+L", "registered the reporting shortcut");
                        Shot(Rectangle.Inflate(Rectangle.Union(menu.Bounds, logs.DropDown.Bounds), 8, 8), "ru-diagnostics").Dispose();
                    }
                    menu.Close(); Pump(500);
                    Require(!overlay.TrayOpen && IsWindowVisible(layer) && SystemPointer.Fingerprint() != arrow, "cat returns after menu");
                }
                model.set.hideInCaptures = true;
                model.Save();
                var copy = new Model();
                Require(!copy.set.autoUpdates && copy.set.hideInCaptures && copy.set.language == "ru", "tray, language and capture preferences saved");
                model.Speak("en");
                model.set.hideInCaptures = false;
                form.Activate();
                MenuClicks(overlay, model, center);
                var counts = overlay.Clicks;
                Require(counts != null && counts.left >= 2 && counts.right >= 1 && counts.middle >= 1 &&
                        counts.left + counts.right + counts.middle == counts.taps,
                        $"full-screen counters match impacts ({counts?.left}, {counts?.right}, {counts?.middle}, {counts?.taps} taps)");
                overlay.hearing = () => Hearing.administrator;
                Pump(500);
                Require(overlay.Clicks.limited, "warns about restricted input without hiding the cat");
                menu.Show(new Point(center.X - 170, center.Y - 145)); Pump(350);
                var report = menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == Lang.L("menu.clicks"));
                report.ShowDropDown(); Pump(400);
                Require(report.DropDown.Visible && report.DropDownItems.Count == 5, "tray explains different permissions");
                Shot(Rectangle.Inflate(Rectangle.Union(menu.Bounds, report.DropDown.Bounds), 8, 8), "clicks").Dispose();
                menu.Close();
                Pump(600);
                var pointer = Cursor.Position;
                var keys = new[] { 0x11, 0x12, 0x10, (int)'L' };
                foreach (int code in keys.Concat(keys.Reverse()).Select((k, i) => i < 4 ? k : -k))
                {
                    var input = new Native.MOUSEINPUT { type = (IntPtr)1, dx = Math.Abs(code), dy = code > 0 ? 0 : 2 };
                    Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
                }
                Pump(600); OverlayLog.Flush();
                string log = File.ReadAllText(OverlayLog.FileName);
                Require(log.Split(new[] { "black-frame-rejected" }, StringSplitOptions.None).Length == 2 &&
                        log.Split(new[] { "layer-submit-failed" }, StringSplitOptions.None).Length == 2,
                        "subsequent faults and manual reports do not duplicate incidents");
                Require(log.Contains("user-black-background") && log.Contains("transparent=") && log.Contains("backend=") &&
                        log.Contains("region=") && !log.Contains(model.set.obsKey) && Cursor.Position == pointer && model.set.enabled,
                        "hotkey saves rendering history without moving the mouse, disabling the cat or exposing OBS credentials");
                File.Copy(OverlayLog.FileName, "overlay.log", true);
            }
            finally { overlay.Stop(); }
        }
    }
    static void ObsTest(Overlay overlay, Model model, Tray tray, Rectangle screen, Point center)
    {
        var source = overlay.Obs;
        Require(!source.Enabled && !source.Requested, "OBS is off until requested");
        tray.Menu.Show(new Point(center.X - 230, center.Y - 155));
        Pump(300);
        var obs = tray.Menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == "OBS Studio");
        obs.ShowDropDown(); Pump(300);
        Shot(Rectangle.Inflate(Rectangle.Union(tray.Menu.Bounds, obs.DropDown.Bounds), 8, 8), "obs-menu").Dispose();
        obs.DropDownItems[0].PerformClick();
        tray.Menu.Close(); Pump(450);
        Require(source.Enabled && source.Url.StartsWith("http://127.0.0.1:") && Clipboard.GetText() == source.Url,
                "tray starts the local OBS source and copies its URL");
        using (var http = new System.Net.WebClient { Proxy = null })
        {
            var page = http.DownloadString(source.Url);
            Require(page.Contains("<canvas>") && page.Contains("image/png"), "serves the transparent Browser source");
            string Read() => http.DownloadString(source.Url + "frame");
            string sample = Read();
            for (int i = 0; i < 80 && sample == "null"; i++) { Pump(30); sample = Read(); }
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            var data = (System.Collections.Generic.Dictionary<string, object>)json.DeserializeObject(sample);
            var layers = data?["layers"] as object[];
            Require(data != null && (int)data["width"] == screen.Width && (int)data["height"] == screen.Height &&
                layers?.Length == 1, "only the pet is exported, at the correct screen size");
            File.WriteAllText("obs-frame.json", sample);
            var pet = (System.Collections.Generic.Dictionary<string, object>)layers[0];
            var bounds = new Rectangle((int)pet["x"], (int)pet["y"], 0, 0);
            using (var stream = new MemoryStream(Convert.FromBase64String((string)pet["png"])))
            using (var image = new Bitmap(stream))
            {
                bounds.Size = image.Size;
                int clear = 0, solid = 0;
                for (int y = 0; y < image.Height; y += 2)
                for (int x = 0; x < image.Width; x += 2)
                {
                    var a = image.GetPixel(x,y).A;
                    if (a == 0) clear++;
                    if (a >= 160) solid++;
                }
                Require(clear > solid && solid > 50 && bounds.Contains(center) && bounds.Width < screen.Width,
                        "OBS sees alpha and the live cat, even during desktop capture exclusion");
                image.Save("obs-pet.png", System.Drawing.Imaging.ImageFormat.Png);
            }
            overlay.TrayOpen = true; Pump(400);
            Require(Read() == "null", "tray clears OBS immediately");
            overlay.TrayOpen = false; Pump(300);
            string url = source.Url;
            source.Dispose();
            Require(!source.Enabled && source.Start(model.set) && source.Url == url, "the OBS link survives restarts");
            source.Dispose();
            model.set.obsEnabled = false;
        }
    }
    static void MenuClicks(Overlay overlay, Model model, Point center)
    {
        model.Select("siamese");
        model.Edit(s => s.accessory = Accessory.santa);
        var goal = new Point(center.X - 120, 140);
        var scale = Native.Scale(new Native.POINT { x = goal.X, y = goal.Y });
        var area = DisplayArea.Current();
        void Send(int flags)
        {
            var input = new[] { new Native.MOUSEINPUT { flags = flags } };
            Require(Native.SendInput(1, input, Marshal.SizeOf(typeof(Native.MOUSEINPUT))) == 1, "test window mouse event " + flags);
        }
        void Tap(Act expected, int down, bool relock, bool betweenFrames = false, string edge = null)
        {
            Cursor.Position = goal; Pump(1200);
            var hit = new ManualResetEventSlim();
            var paused = new ManualResetEventSlim();
            var resume = new ManualResetEventSlim();
            int cues = 0, ink = 0, changedPixels = 0;
            double error = double.PositiveInfinity;
            overlay.watch = (t, bitmap, cat) =>
            {
                if (betweenFrames && !paused.IsSet) { paused.Set(); resume.Wait(1500); }
                if (cat.cue == expected) Interlocked.Increment(ref cues);
                if (cat.anim.act != expected || !cat.Contact.HasValue || hit.IsSet) return;
                var feet = area.Place(cat, model.Current, scale, out var frame);
                var paw = frame.paw;
                if (!GetWindowRect(overlay.LayerHandle, out var layer)) return;
                double z = cat.size * cat.shrink * scale;
                bool top = edge == "top" || edge == "held-top";
                Point pad = goal;
                if (top)
                {
                    // The entire bitmap, including the strokes around the paw,
                    // must match the ordinary tap with no top-edge effects.
                    double x0 = feet.x - Rig.OriginX * z, y0 = feet.y + Rig.OriginY * z;
                    var normal = Still.Frame(cat.anim, model.Current);
                    pad = new Point((int)Math.Round(layer.l + normal.paw.x*z), (int)Math.Round(layer.b - normal.paw.y*z));
                    using (var reference = new Surface(bitmap.w, bitmap.h))
                    {
                        Still.Live(reference, cat.anim, model.Current, (float)z, (float)((Math.Floor(x0) - x0) / z),
                            (float)((y0 - Math.Ceiling(y0)) / z), frame: normal);
                        for (int y = 0; y < bitmap.h; y++)
                        for (int x = 0; x < bitmap.w; x++)
                            if (bitmap.bmp.GetPixel(x, y) != reference.bmp.GetPixel(x, y)) changedPixels++;
                    }
                    if (pad.Y < goal.Y + 40*z) changedPixels++;
                }
                error = M.hypot(layer.l + paw.x*z - pad.X, layer.b - paw.y*z - pad.Y);
                for (int y = pad.Y - layer.t - 2; y <= pad.Y - layer.t + 2; y++)
                for (int x = pad.X - layer.l - 2; x <= pad.X - layer.l + 2; x++)
                    if (x >= 0 && x < bitmap.w && y >= 0 && y < bitmap.h && bitmap.bmp.GetPixel(x, y).A > 180) ink++;
                if (edge != null) bitmap.bmp.Save("edge-" + edge + ".png", System.Drawing.Imaging.ImageFormat.Png);
                hit.Set();
            };
            try
            {
                if (betweenFrames) Require(paused.Wait(1200), "pause the renderer for a full press");
                Send(down);
                try
                {
                    if (relock)
                    {
                        Cursor.Hide();
                        Cursor.Clip = new Rectangle(center, new Size(1, 1));
                    }
                    if (edge == "held-top")
                    {
                        for (int i = 0; i < 120 && !hit.IsSet; i++) Pump(10);
                        Pump(900);
                        Require(hit.IsSet && !overlay.follower.anim.act.IsTap() && !overlay.follower.Contact.HasValue,
                            "holding the left button at the top lets the paw come back down");
                    }
                    else Pump(betweenFrames ? 35 : 90);
                }
                finally { Send(down << 1); }
                if (betweenFrames)
                {
                    Cursor.Position = center;
                    Pump(45);
                    resume.Set();
                }
                for (int i = 0; i < 100 && !hit.IsSet; i++) Pump(10);
                if (edge == null)
                    Shot(new Rectangle(goal.X-150, goal.Y-125, 300, 200), relock ? "menu-relock" : (betweenFrames ? "short-" : "menu-") + expected).Dispose();
                Pump(450);
                Require(hit.IsSet && error < 1.5 && ink > 0 && changedPixels == 0 && Volatile.Read(ref cues) == 1,
                    $"menu {expected}, relock {relock}, between frames {betweenFrames}, error {error:0.00}px, cues {cues}, pixels {ink} {edge}, changed pixels {changedPixels}");
            }
            finally
            {
                resume.Set();
                overlay.watch = null;
                if (relock) { Cursor.Clip = Rectangle.Empty; Cursor.Show(); }
            }
        }
        Tap(Act.leftPaw, 2, true);
        var normal = goal;
        goal = new Point(1, center.Y); Tap(Act.leftPaw, 2, false, edge:"left");
        goal = new Point(center.X, 1); Tap(Act.rightPaw, 8, false, edge:"top");
        Tap(Act.leftPaw, 2, false, edge:"held-top");
        goal = new Point(Screen.PrimaryScreen.Bounds.Right - 2, center.Y); Tap(Act.bothPaws, 32, false, edge:"right");
        goal = normal;
        // Last test in this process. Unregister our own raw mouse so only
        // Windows' polled button state reaches the overlay.
        var remove = new[] { new Native.RAWDEVICE { page = 1, usage = 2, flags = 1 } };
        Require(Native.RegisterRawInputDevices(remove, 1, 8 + IntPtr.Size), "test polling without raw mouse messages");
        Tap(Act.leftPaw, 2, false);
        Tap(Act.rightPaw, 8, false);
        Tap(Act.bothPaws, 32, false);
        Tap(Act.leftPaw, 2, false, true);
        Tap(Act.rightPaw, 8, false, true);
        Tap(Act.bothPaws, 32, false, true);
    }
    static void PauseTest(Overlay overlay, Model model, Point center)
    {
        var goal = new Point(center.X - 90, center.Y - 40);
        model.Select("voltpaw");
        var hit = new ManualResetEventSlim();
        double error = double.PositiveInfinity;
        overlay.watch = (t, bitmap, cat) =>
        {
            if (!cat.Contact.HasValue || hit.IsSet) return;
            var paw = Still.Frame(cat.anim, model.Current).paw;
            var scale = Native.Scale(new Native.POINT { x = goal.X, y = goal.Y });
            double x = (cat.pos.x + cat.size * cat.shrink * (paw.x - Rig.OriginX)) * scale;
            double y = -(cat.pos.y + cat.size * cat.shrink * (paw.y - Rig.OriginY)) * scale;
            error = M.hypot(x - goal.X, y - goal.Y);
            hit.Set();
        };
        Cursor.Hide();
        try
        {
            Cursor.Clip = new Rectangle(center, new Size(1, 1));
            Pump(4400); Shot(new Rectangle(center.X*2 - 300, center.Y*2 - 180, 300, 180), "corner").Dispose();
        }
        finally { Cursor.Clip = Rectangle.Empty; Cursor.Show(); }
        Cursor.Position = goal;
        var input = new[] { new Native.MOUSEINPUT { flags = 2 }, new Native.MOUSEINPUT { flags = 4 },
                            new Native.MOUSEINPUT { flags = 1, dx = 80 } };
        Native.SendInput(input.Length, input, Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
        Pump(420);
        var trail = FindWindow(null, "Cat Cursor trail");
        Shot(new Rectangle(center.X - 180, center.Y - 140, 590, 410), "return").Dispose();
        Require(IsWindowVisible(trail), "trail visible during return");
        for (int i = 0; i < 240 && !hit.IsSet; i++) Pump(15);
        Shot(new Rectangle(goal.X - 160, goal.Y - 110, 360, 220), "tap").Dispose();
        Require(hit.IsSet && error < 1, $"pause click lands on original button, error {error:0.000}px");
        overlay.watch = null;
        model.set.hideInCaptures = true; Pump(500);
        Require(Native.GetWindowDisplayAffinity(trail, out var mask) && mask == 0x11, "powers follow capture setting");
        model.set.hideInCaptures = false; model.Select("midnight"); Cursor.Position = center; Pump(600);
        Require(!IsWindowVisible(trail), "trail disappears when switched off");
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--demo")) { Demo.Render(); return 0; }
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
