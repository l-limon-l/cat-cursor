using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;

static class Program
{
    public static readonly string Exe = Process.GetCurrentProcess().MainModule.FileName;
    const string Id = @"Local\CatCursor.App";
    static Tray tray;

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    [STAThread]
    internal static int Main(string[] args)
    {
        string After(string flag) { int i = Array.IndexOf(args, flag); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        if (After("--guard") is string pid) return Guard(int.Parse(pid));
        if (args.FirstOrDefault() == "--apply-update") return UpdateInstall.Apply(args);
        bool testing = args.Any(a => a.EndsWith("test") || a == "--sheet" || a == "--icon");
        try
        {
            if (After("--sheet") is string sheet) { Still.Sheet(sheet); Toys.Sheet(Path.ChangeExtension(sheet, null) + "-toys.png"); return 0; }
            if (After("--icon") is string icon) { Still.Ico(Style.Builtins[0], icon); return 0; }
            if (After("--logictest") is string log) return SelfTest.Logic(log) ? 0 : 1;
            if (After("--screentest") is string shots) return SelfTest.Screen(shots) ? 0 : 1;
            if (After("--studiotest") is string win) return SelfTest.StudioTest(win) ? 0 : 1;
            return Run(args);
        }
        catch (Exception e)
        {
            SystemPointer.Restore();
            if (testing) { File.AppendAllText(Path.Combine(Path.GetTempPath(), "catcursor-error.txt"), e + "\n"); return 3; }
            Oops(e); return 2;
        }
    }

    internal static int Run(string[] args, Func<ReleaseFeed> check = null, Func<bool> idle = null)
    {
        using (var one = new Mutex(true, Id, out bool first)) using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, Id + ".Show"))
        {
            if (!first) { show.Set(); return 0; }       // already running: just open its window
            AppDomain.CurrentDomain.UnhandledException += (o, e) => SystemPointer.Restore(true);
            AppDomain.CurrentDomain.ProcessExit += (o, e) => SystemPointer.Restore();
            Process.Start(new ProcessStartInfo(Exe, "--guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            var model = new Model(); var overlay = new Overlay(model); tray = new Tray(model, overlay, app, check, idle);
            model.Toggled += () => { if (model.set.enabled) overlay.Start(); else overlay.Stop(); };
            if (model.set.enabled) overlay.Start();
            if (!args.Contains("--background")) tray.OpenStudio();
            bool failed = args.Contains("--update-failed");
            int update = Array.IndexOf(args, failed ? "--update-failed" : "--updated");
            if (update >= 0 && update + 1 < args.Length) UpdateInstall.Started(args[update + 1], failed);
            if (failed) tray.Notify(Lang.L("updates.failed"));
            if (check != null || Environment.GetEnvironmentVariable("CATCURSOR_DIR") == null)
                tray.Updates.Start(update >= 0);
            app.SessionEnding += (o, e) => { overlay.Stop(); model.Save(); };
            var wait = ThreadPool.RegisterWaitForSingleObject(show, (o, t) => app.Dispatcher.BeginInvoke(new Action(tray.OpenStudio)), null, -1, false);
            app.Run();
            wait.Unregister(null); overlay.Stop(); model.Save(); tray.Dispose(); OverlayLog.Flush(); return 0;
        }
    }

    /// A second, sleeping copy of the app that gives the arrow back if the first one is killed.
    static int Guard(int pid)
    {
        try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { }
        Thread.Sleep(150);
        if (!Mutex.TryOpenExisting(Id, out var again)) SystemPointer.Restore(true); else again.Dispose();     // unless it was started anew
        return 0;
    }

    static int told;
    public static void Oops(Exception e)
    {
        try { File.AppendAllText(Path.Combine(Store.Folder, "errors.txt"), DateTime.Now + " " + e + "\n\n"); } catch (IOException) { }
        if (Interlocked.Exchange(ref told, 1) == 0 && Environment.GetEnvironmentVariable("CATCURSOR_DIR") == null)
            MessageBox.Show(Lang.L("error.stopped", "reason", e.Message) + "\n\n" + Lang.L("error.details", "file", Path.Combine(Store.Folder, "errors.txt")), "Cat Cursor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}

/// The icon in the corner of the taskbar, its menu, and the shortcut.
sealed class Tray : NativeWindow, IDisposable
{
    readonly Model model; readonly Overlay overlay; readonly System.Windows.Application app; readonly NotifyIcon icon; Studio studio; string drawn; IntPtr handle;

    internal readonly ContextMenuStrip Menu = new ContextMenuStrip();
    internal readonly Updates Updates;
    readonly bool logShortcut;
    public Tray(Model m, Overlay o, System.Windows.Application a, Func<ReleaseFeed> check = null, Func<bool> idle = null)
    {
        model = m; overlay = o; app = a; CreateHandle(new CreateParams());
        Native.RegisterHotKey(Handle, 1, 0x4000 | 1 | 2 | 4, 'C');       // Ctrl + Alt + Shift + C
        logShortcut = Native.RegisterHotKey(Handle, 2, 0x4000 | 1 | 2 | 4, 'L');
        icon = new NotifyIcon { Text = "Cat Cursor", ContextMenuStrip = Menu };
        if (model.set.obsEnabled) overlay.Obs.Start(model.set);
        Updates = new Updates(model, () => Menu.Visible || studio != null && studio.WindowState != System.Windows.WindowState.Minimized,
                              Notify, app.Shutdown, check, idle);
        icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenStudio(); };
        Menu.Opening += (s, e) => { Fill(); overlay.TrayOpen = true; e.Cancel = false; };
        Menu.Closed += (s, e) => overlay.TrayOpen = false;
        Draw(); icon.Visible = true; model.Changed += Draw;
    }
    public void Notify(string text) => icon.ShowBalloonTip(5000, "Cat Cursor", text, ToolTipIcon.Info);
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312)
        {
            if (m.WParam == (IntPtr)1) model.Toggle(!model.set.enabled);
            if (m.WParam == (IntPtr)2 && logShortcut) Diagnostics(false);
        }
        base.WndProc(ref m);
    }

    async void Diagnostics(bool reveal)
    {
        bool saved = await (reveal ? OverlayLog.Ready() : OverlayLog.Report(overlay.LayerHandle));
        if (!icon.Visible) return;
        if (!saved) { Notify(Lang.L("log.failed")); return; }
        if (!reveal) { Notify(Lang.L("log.saved")); return; }
        try
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, "/select,\"" + OverlayLog.FileName + "\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException || e is InvalidOperationException)
        { Notify(Lang.L("log.failed")); }
    }

    /// The icon follows the chosen style.
    void Draw()
    {
        var s = model.Current; if (drawn == s.Key) return; drawn = s.Key;
        using (var b = Still.Head(s, Math.Max(16, SystemInformation.SmallIconSize.Width))) { var h = b.GetHicon(); icon.Icon = Icon.FromHandle(h); if (handle != IntPtr.Zero) Native.DestroyIcon(handle); handle = h; }
    }
    void Fill()
    {
        var items = Menu.Items;
        while (items.Count > 0) items[0].Dispose();
        var ui = new TrayMenu(); ui.Format(Menu);
        var power = ui.Item(Lang.L(model.set.enabled ? "menu.off" : "menu.on"), () => model.Toggle(!model.set.enabled));
        power.ShortcutKeyDisplayString = "Ctrl+Alt+Shift+C";
        items.Add(power); items.Add(new ToolStripSeparator());
        var styles = ui.Item(Lang.L("menu.style"));
        ui.Format((ToolStripDropDownMenu)styles.DropDown, true);
        foreach (var s in model.All)
        {
            var item = ui.Item(s.Title, () => model.Select(s.id), s.id == model.Current.id);
            // Defer GPU thumbnails until the style submenu is actually used.
            styles.DropDownOpening += (sender, e) => { if (item.Image == null) item.Image = Studio.ThumbPicture(s, 56); };
            item.Disposed += (sender, e) => item.Image?.Dispose();
            styles.DropDownItems.Add(item);
        }
        items.Add(styles);
        var yarn = ui.Item(Lang.L(overlay.HasYarn ? "menu.yarnAway" : "menu.yarnThrow"), overlay.ToggleYarn);
        yarn.Enabled = model.set.enabled; items.Add(yarn);
        items.Add(ui.Item(Lang.L("menu.sounds"), () => { model.set.sounds = !model.set.sounds; model.SaveSoon(); model.Sound(Act.meow); }, model.set.sounds));
        items.Add(new ToolStripSeparator());
        items.Add(ui.Item(Lang.L("menu.customize"), OpenStudio));
        items.Add(ObsMenu(ui));
        if (model.set.enabled && overlay.Clicks is MenuClicks report)
        {
            var clicks = ui.Item(Lang.L("menu.clicks"));
            ui.Format((ToolStripDropDownMenu)clicks.DropDown);
            void Line(string text) { var item = ui.Item(text); item.Enabled = false; clicks.DropDownItems.Add(item); }
            Line(Lang.L("clicks.buttons", "left", report.left.ToString(), "right", report.right.ToString(), "middle", report.middle.ToString()));
            Line(Lang.L("clicks.taps", "count", report.taps.ToString()));
            if (report.limited)
            {
                clicks.DropDownItems.Add(new ToolStripSeparator());
                Line(Lang.L("clicks.limited"));
                Line(Lang.L("clicks.restart"));
            }
            items.Add(clicks);
        }
        var updates = ui.Item(Lang.L("menu.updates"));
        ui.Format((ToolStripDropDownMenu)updates.DropDown);
        var version = ui.Item("Cat Cursor " + ReleaseFeed.Current.ToString(3)); version.Enabled = false;
        updates.DropDownItems.Add(version);
        var action = ui.Item(Updates.Command, Updates.Manual); action.Enabled = !Updates.Working;
        updates.DropDownItems.Add(action);
        updates.DropDownItems.Add(ui.Item(Lang.L("updates.auto"), Updates.Toggle, model.set.autoUpdates));
        items.Add(updates);
        var logs = ui.Item(Lang.L("menu.diagnostics"));
        ui.Format((ToolStripDropDownMenu)logs.DropDown);
        var mark = ui.Item(Lang.L("log.mark"), () => Diagnostics(false));
        if (logShortcut) mark.ShortcutKeyDisplayString = "Ctrl+Alt+Shift+L";
        logs.DropDownItems.Add(mark);
        logs.DropDownItems.Add(ui.Item(Lang.L("log.open"), () => Diagnostics(true)));
        items.Add(logs);
        items.Add(new ToolStripSeparator()); items.Add(ui.Item(Lang.L("menu.quit"), app.Shutdown));
    }
    ToolStripMenuItem ObsMenu(TrayMenu ui)
    {
        var source = overlay.Obs;
        var menu = ui.Item("OBS Studio");
        ui.Format((ToolStripDropDownMenu)menu.DropDown);
        var items = menu.DropDownItems;
        bool Enable()
        {
            if (!source.Start(model.set)) { Notify(Lang.L("obs.error")); return false; }
            model.set.obsEnabled = true; model.SaveSoon();
            return true;
        }
        items.Add(ui.Item(Lang.L("obs.copy"), () =>
        {
            if (!Enable()) return;
            try { Clipboard.SetText(source.Url); Notify(Lang.L("obs.ready")); }
            catch (ExternalException) { Notify(Lang.L("obs.clipboard")); }
        }));
        items.Add(ui.Item(Lang.L("obs.enabled"), () =>
        {
            if (!source.Enabled) { Enable(); return; }
            source.Dispose(); model.set.obsEnabled = false; model.SaveSoon();
        }, source.Enabled));
        items.Add(new ToolStripSeparator());
        void Choose(string display) { model.set.obsDisplay = display; source.Clear(); model.SaveSoon(); }
        items.Add(ui.Item(Lang.L("obs.window"), () => Choose(ObsSource.ActiveWindow), model.set.obsDisplay == ObsSource.ActiveWindow));
        int number = 0;
        foreach (var monitor in Screen.AllScreens)
        {
            var bounds = monitor.Bounds;
            var id = monitor.Primary ? "" : monitor.DeviceName;
            string label = Lang.L("obs.display", "number", (++number).ToString()) + $"  ·  {bounds.Width} × {bounds.Height}";
            items.Add(ui.Item(label, () => Choose(id), model.set.obsDisplay == id));
        }
        return menu;
    }
    public void OpenStudio()
    {
        if (studio == null) { studio = new Studio(model); studio.Closed += (o, e) => studio = null; System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(studio); }
        if (studio.WindowState == System.Windows.WindowState.Minimized) studio.WindowState = System.Windows.WindowState.Normal;
        studio.Show(); studio.Activate();
    }
    public void Dispose()
    {
        Updates.Dispose(); overlay.Obs.Dispose(); overlay.TrayOpen = false; model.Changed -= Draw;
        if (logShortcut) Native.UnregisterHotKey(Handle, 2);
        Native.UnregisterHotKey(Handle, 1); icon.Visible = false; icon.Dispose(); Menu.Dispose();
        if (handle != IntPtr.Zero) Native.DestroyIcon(handle);
        DestroyHandle();
    }
}
