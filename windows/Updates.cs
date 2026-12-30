using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;

/// All state transitions run on the tray dispatcher. Network and disk work do not.
sealed class Updates : IDisposable
{
    readonly Model model;
    readonly Func<bool> busy;
    readonly Action<string> notify;
    readonly Action restart;
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
    readonly Func<ReleaseFeed> check;
    readonly Func<bool> idle;
    DateTime next;
    ReleaseFeed ready;
    bool working, stopped;

    public Updates(Model model, Func<bool> busy, Action<string> notify, Action restart,
                   Func<ReleaseFeed> check = null, Func<bool> idle = null)
    {
        this.model = model; this.busy = busy; this.notify = notify; this.restart = restart;
        this.check = check ?? ReleaseFeed.Latest; this.idle = idle ?? Idle;
        timer.Tick += (s, e) => Tick();
    }

    public void Start(bool afterUpdate)
    {
        next = afterUpdate ? DateTime.UtcNow.AddHours(12) : DateTime.UtcNow;
        timer.Start();
    }

    static bool Idle()
    {
        var last = new Native.LASTINPUT { size = 8 };
        if (!Native.GetLastInputInfo(ref last) || unchecked((uint)Environment.TickCount - last.time) < 30000) return false;
        var cursor = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) };
        if (!Native.GetCursorInfo(ref cursor) || FullScreen.Hidden(cursor)) return false;
        if (Native.GetClipCursor(out var clip) && clip.r - clip.l <= 1 && clip.b - clip.t <= 1) return false;
        var window = Native.GetForegroundWindow();
        return window != IntPtr.Zero && (FullScreen.Desktop(window) || !FullScreen.At(window, cursor.p));
    }

    internal void Tick()
    {
        if (stopped || working || !model.set.autoUpdates) return;
        if (ready == null)
        {
            if (DateTime.UtcNow >= next) Check(false);
        }
        else if (!busy() && idle()) Install();
    }

    public void Toggle()
    {
        model.set.autoUpdates = !model.set.autoUpdates; model.SaveSoon();
        if (!model.set.autoUpdates) ready = null;
        else next = DateTime.UtcNow;
    }

    public bool Working => working;
    public string Command => working ? Lang.L("updates.checking") : ready == null ? Lang.L("updates.check") :
        Lang.L("updates.install", "version", ready.Version.ToString(3));

    public void Manual()
    {
        if (stopped || working) return;
        if (ready != null) Install(); else Check(true);
    }

    async void Check(bool manual)
    {
        working = true;
        try
        {
            var result = await Task.Run(check);
            if (stopped || (!manual && !model.set.autoUpdates)) return;
            ready = result; next = DateTime.UtcNow.AddHours(12);
            if (manual) notify(result == null ? Lang.L("updates.current") : Lang.L("updates.ready", "version", result.Version.ToString(3)));
        }
        catch (Exception ex) when (!(ex is OutOfMemoryException))
        {
            next = DateTime.UtcNow.AddHours(1);
            if (manual && !stopped) notify(Lang.L("updates.failed"));
        }
        finally { working = false; }
    }

    async void Install()
    {
        working = true;
        var release = ready;
        try
        {
            if (await Task.Run(() => UpdateInstall.Prepare(release)) && !stopped && ready == release)
            {
                timer.Stop();
                model.Save();
                restart();
                return;
            }
        }
        catch (Exception ex) when (!(ex is OutOfMemoryException)) { System.Diagnostics.Trace.WriteLine(ex); }
        ready = null; working = false; next = DateTime.UtcNow.AddHours(12);
        if (!stopped) notify(Lang.L("updates.failed"));
    }

    public void Dispose() { stopped = true; timer.Stop(); }
}
