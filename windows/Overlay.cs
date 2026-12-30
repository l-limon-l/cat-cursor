using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

/// A see-through window that always stays on top.
class Layer : NativeWindow, IDisposable
{
    Surface s;
    readonly LayerShape shape = new LayerShape();
    bool excluded, wanted, failed;
    public bool Visible { get; private set; }
    public Rectangle Bounds { get; private set; }
    public byte Alpha { get; private set; }
    public Bitmap Picture => s?.bmp;
    public string Diagnostics => $"{s.AlphaSummary()} opacity={Alpha} visible={Visible} failed={failed} {shape.Summary} {OverlayLog.Window(Handle)}";
    public Layer(bool clickable, string caption = "Cat Cursor layer") => CreateHandle(new CreateParams { Caption = caption, Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000 | (clickable ? 0 : 0x20) });
    public void Exclude(bool hide)
    {
        // WDA_EXCLUDEFROMCAPTURE. Older Windows versions would draw a black box.
        if (hide == excluded) return;
        if (Native.SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0u)) excluded = hide;
        else OverlayLog.Fault("capture-setting-failed", $"win32={System.Runtime.InteropServices.Marshal.GetLastWin32Error()} hide={hide}");
    }
    public Surface Canvas(int w, int h) { if (s == null || s.w != w || s.h != h) { s?.Dispose(); s = new Surface(w, h); } return s; }
    void HideFailedFrame()
    {
        if (Visible) Native.ShowWindow(Handle, 0);
        Visible = false; failed = true; Alpha = 0;
    }
    public void Present(int x, int y, double alpha, bool inset = false)
    {
        // Keep the last valid image in Windows. Do not export a damaged
        // source to OBS or replace the outline with a solid rectangle.
        if (alpha > 0 && s.BlackBackdrop())
        {
            OverlayLog.Fault("black-frame-rejected", $"surface={s.w}x{s.h} {shape.Summary}");
            Alpha = 0; return;
        }
        int skip = inset && LayerShape.CanInset(s) ? 1 : 0;
        var at = new Native.POINT { x = x + skip, y = y }; var from = new Native.POINT { x = skip }; var size = new Native.SIZE { w = s.w - skip, h = s.h };
        var b = new Native.BLEND { alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha))), format = 1 };
        bool Submit() => Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, s.dc, ref from, 0, ref b, 2);
        if (!Submit())
        {
            int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            // An external change to layered-window attributes can disable
            // UpdateLayeredWindow until WS_EX_LAYERED is cleared and set again.
            HideFailedFrame();
            const int style = -20, layered = 0x80000;
            int flags = Native.GetWindowLong(Handle, style);
            Native.SetWindowLong(Handle, style, flags & ~layered);
            Native.SetWindowLong(Handle, style, flags | layered);
            if (excluded) Native.SetWindowDisplayAffinity(Handle, 0x11u);
            bool recovered = Submit();
            int retry = recovered ? 0 : System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            OverlayLog.Fault("layer-submit-failed", $"win32={error} flags={flags:X} recovered={recovered} retry={retry} surface={s.w}x{s.h} inset={skip}");
            if (!recovered) return;
        }
        if (b.alpha != 0 && !shape.Apply(Handle, s, skip, failed)) { HideFailedFrame(); return; }
        Bounds = new Rectangle(x, y, s.w, s.h); Alpha = b.alpha;
        if (failed) { failed = false; Show(wanted); }
    }
    public void Show(bool on) { wanted = on; Visible = on && !failed; Native.ShowWindow(Handle, Visible ? 8 : 0); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x14) { m.Result = (IntPtr)1; return; } // WM_ERASEBKGND: only present complete frames
        base.WndProc(ref m);
    }
    public void Raise() => Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x413);        // other always-on-top windows may have covered us
    public void Dispose() { DestroyHandle(); s?.Dispose(); s = null; }
}

/// A click-through layer behind the cat. Allocate a bitmap only while effects are visible.
sealed class TrailLayer : Layer
{
    readonly Powers effects = new Powers();
    bool showing;
    public TrailLayer() : base(false, "Cat Cursor trail") { }
    public void Clear()
    {
        effects.Clear();
        if (showing) { Show(false); showing = false; }
    }
    public void Step(double dt, Style style, Follower cat, Layer front, P2 feet, double z, V2 paw, double alpha)
    {
        // The optional burst follows the same paw as the five tap strokes.
        P2? hit = cat.Contact.HasValue
            ? new P2(feet.x + (paw.x - Rig.OriginX) * z, feet.y - (paw.y - Rig.OriginY) * z)
            : (P2?)null;
        effects.Step(dt, style, cat.anim.act, feet, z, hit);
        if (effects.Count == 0)
        {
            if (showing) { Show(false); showing = false; }
            return;
        }
        var r = effects.Bounds();
        var layer = Canvas(r.Width, r.Height); layer.Clear();
        using (var g = Graphics.FromImage(layer.bmp))
        {
            g.TranslateTransform(-r.X, -r.Y);
            effects.Draw(g);
        }
        Present(r.X, r.Y, alpha);
        if (!showing) { Show(true); front.Raise(); showing = true; }
    }
}

/// Raw input catches clicks shorter than a frame and carries the original
/// coordinates. Some apps only expose the button state to a background window.
sealed class MouseButton
{
    int presses, polledAt;
    bool held, polledFirst, rawFirst;
    public Native.POINT Point { get; private set; }

    public void Raw(int flags, int mask, Native.POINT at, int time)
    {
        if ((flags & mask) != 0)
        {
            // A short press can already be up when its WM_INPUT is dispatched.
            // MSG.time and TickCount share the same millisecond clock.
            bool same = polledFirst && (held || unchecked((uint)(time - polledAt + 40)) <= 80);
            if (!same) presses++;
            if (presses != 0) Point = at;  // the event has the more precise position
            polledFirst = false;
            rawFirst = !same && !held;
        }
        if ((flags & (mask << 1)) != 0) polledFirst = rawFirst = false;
    }

    public void Sample(bool down, Native.POINT at, int time)
    {
        if (down && !held && !rawFirst)
        {
            presses++; Point = at; polledFirst = true; polledAt = time;
        }
        if (down) rawFirst = false;
        held = down;
    }

    public int Read(bool down, Native.POINT at)
    {
        Sample(down, at, Environment.TickCount);
        if (presses == 0) rawFirst = false;
        int count = presses; presses = 0;
        return count;
    }
}

/// Hears clicks and scrolling anywhere on the screen. It never registers for the keyboard.
sealed class Ears : NativeWindow, IDisposable
{
    readonly MouseButton left = new MouseButton(), right = new MouseButton(), middle = new MouseButton();
    readonly object buttons = new object();
    readonly System.Threading.Timer sampler;
    bool sampling;
    public int events; double scroll;
    public Native.POINT point;
    public int time;
    readonly byte[] buf = new byte[128];
    public Ears()
    {
        CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        Native.RegisterRawInputDevices(new[] { new Native.RAWDEVICE { page = 1, usage = 2, flags = 0x100, target = Handle } }, 1, 8 + IntPtr.Size);
        sampler = new System.Threading.Timer(SampleButtons);
    }
    // A game's menu can finish an entire click while the cat is waiting
    // for the compositor. Keep the down position until the next drawn frame.
    public void SampleMenu(bool on)
    {
        lock (buttons)
        {
            if (sampling == on) return;
            sampling = on;
            sampler.Change(on ? 4 : Timeout.Infinite, 4);
        }
    }
    void SampleButtons(object state)
    {
        lock (buttons)
        {
            if (!sampling) return;
            bool l = Down(1), r = Down(2), m = Down(4);
            Native.POINT at = default;
            if ((l || r || m) && !Native.GetCursorPos(out at)) return;
            int now = Environment.TickCount;
            left.Sample(l, at, now); right.Sample(r, at, now); middle.Sample(m, at, now);
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF)
        {
            int n = buf.Length, head = 8 + 2 * IntPtr.Size;
            if (Native.GetRawInputData(m.LParam, 0x10000003, buf, ref n, head) > 0 && BitConverter.ToInt32(buf, 0) == 0)
            {
                events++; int f = BitConverter.ToUInt16(buf, head + 4); short d = BitConverter.ToInt16(buf, head + 6);
                if ((f & 0x3F) != 0) lock (buttons)
                {
                    left.Raw(f, 1, point, time); right.Raw(f, 4, point, time); middle.Raw(f, 0x10, point, time);
                }
                if ((f & 0xC00) != 0) scroll += d / 120.0 * 6;
            }
        }
        base.WndProc(ref m);
    }
    static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;
    public MouseSample Read(Native.POINT at, double scale, bool swapped)
    {
        lock (buttons) return Consume(at, scale, swapped);
    }
    MouseSample Consume(Native.POINT at, double scale, bool swapped)
    {
        var primary = swapped ? right : left;
        var secondary = swapped ? left : right;
        var m = new MouseSample {
            p = new P2(at.x / scale, -at.y / scale), scroll = scroll,
            left = Down(swapped ? 2 : 1), right = Down(swapped ? 1 : 2), other = Down(4)
        };
        m.leftClicks = primary.Read(m.left, at);
        m.rightClicks = secondary.Read(m.right, at);
        m.otherClicks = middle.Read(m.other, at);
        if (m.Pressed)
        {
            var press = m.leftClicks > 0 ? primary.Point : m.rightClicks > 0 ? secondary.Point : middle.Point;
            m.pressedAt = new P2(press.x / scale, -press.y / scale);
        }
        scroll = 0; events = 0;
        return m;
    }
    public void Dispose() { SampleMenu(false); sampler.Dispose(); DestroyHandle(); }
}

/// Borderless games and video players need not set Windows' exclusive full-screen flag.
sealed class FullScreen
{
    readonly Settings settings;
    P2? last;
    P2? visiblePoint;
    double finishPressUntil;
    double lastActive, hiddenSince = double.NaN, typingUntil;
    bool typingHidden;
    public FullScreen(Settings settings) { this.settings = settings; }

    public static bool Covers(Native.RECT client, Native.RECT screen) =>
        client.l <= screen.l && client.t <= screen.t && client.r >= screen.r && client.b >= screen.b;

    public static bool IsShell(string name) => name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32769";

    public static bool Desktop(IntPtr window)
    {
        if (window == IntPtr.Zero) return true;
        var name = new System.Text.StringBuilder(64);
        return Native.GetClassName(window, name, name.Capacity) == 0 || IsShell(name.ToString());
    }

    public static bool At(IntPtr window, Native.POINT pointer)
    {
        var origin = new Native.POINT();
        var screen = new Native.MONITORINFO { size = 40 };
        var monitor = Native.MonitorFromPoint(pointer, 0);
        if (!Native.GetMonitorInfo(monitor, ref screen)) return false;
        if (Native.SHQueryUserNotificationState(out int q) == 0 && q == 3 && Native.MonitorFromWindow(window, 0) == monitor)
            return true;     // exclusive Direct3D
        // Compare the client area, without a maximized window's title bar or invisible resize borders.
        if (!Native.GetClientRect(window, out var r) || !Native.ClientToScreen(window, ref origin)) return false;
        r.l += origin.x; r.r += origin.x; r.t += origin.y; r.b += origin.y;
        return Covers(r, screen.all);
    }

    public static Native.RECT? Display(Native.POINT p)
    {
        var screen = new Native.MONITORINFO { size = 40 };
        return Native.GetMonitorInfo(Native.MonitorFromPoint(p, 2), ref screen) ? screen.all : (Native.RECT?)null;
    }

    public static bool Hidden(Native.CURSORINFO cursor)
    {
        const int showing = 1, suppressed = 2;
        return (cursor.flags & (showing | suppressed)) != showing || cursor.cursor == IntPtr.Zero;
    }

    void ResetIdle() { last = null; hiddenSince = double.NaN; typingUntil = 0; typingHidden = false; }
    public void Reset() { ResetIdle(); visiblePoint = null; finishPressUntil = 0; }

    // A menu can disappear and lock the pointer on the very same button-down.
    // Only the closing click may finish. Gameplay must never prolong the wait.
    public bool Route(bool fullScreen, bool hidden, ref MouseSample m, double now, bool locked = false,
                      bool desktop = false, bool textCursor = false, bool mouseInput = false)
    {
        bool rest = ShouldRest(fullScreen, hidden, m, now, locked, desktop, textCursor, mouseInput);
        if (desktop || !settings.cornerCapture) { visiblePoint = null; finishPressUntil = 0; return rest; }
        if (!locked && (!hidden || typingHidden))
        {
            visiblePoint = m.p;
            if (m.Pressed) finishPressUntil = now + 0.32;
            return rest;
        }
        var input = new MouseSample { p = m.p };
        if (visiblePoint is P2 previous && m.Pressed)
        {
            input.leftClicks = m.leftClicks; input.rightClicks = m.rightClicks; input.otherClicks = m.otherClicks;
            // Prefer the event coordinates unless Windows already reports the lock point.
            var press = m.pressedAt ?? previous;
            input.pressedAt = locked && press.x == m.p.x && press.y == m.p.y ? previous : press;
            finishPressUntil = now + 0.32;
        }
        visiblePoint = null;
        m = input;
        return rest && now >= finishPressUntil;
    }

    public bool ShouldRest(bool fullScreen, bool hidden, MouseSample m, double now, bool locked = false, bool desktop = false,
                           bool textCursor = false, bool mouseInput = false)
    {
        if (desktop) { Reset(); return false; }
        if (locked) { ResetIdle(); return settings.cornerCapture; }
        // Editors can hide the pointer between keystrokes. Browser fields may have no Win32 caret.
        if (mouseInput) { typingUntil = 0; typingHidden = false; }
        if (!hidden) typingHidden = false;
        if (textCursor) typingUntil = now + Follower.WatchTime;
        if (hidden && now < typingUntil) typingHidden = true;
        if (hidden && !typingHidden)
        {
            last = null;
            // A pointer may disappear for a frame during a window or cursor change.
            if (double.IsNaN(hiddenSince)) hiddenSince = now;
            return settings.cornerCapture && now - hiddenSince >= 0.15;
        }
        hiddenSince = double.NaN;
        if (!fullScreen || !settings.cornerIdle) { last = null; return false; }
        // Use the on-screen position. Raw mouse input can move a camera while the pointer stays put.
        if (!last.HasValue || last.Value.x != m.p.x || last.Value.y != m.p.y ||
            m.left || m.right || m.other || m.Pressed || m.scroll != 0 || m.typed) lastActive = now;
        last = m.p;
        return now - lastActive >= 2;
    }
}

/// Last foreground full-screen session. Publish only counts to the tray, never
/// window titles, click locations or a history of events.
sealed class MenuClicks
{
    public readonly int left, right, middle, taps;
    public readonly bool limited;
    public MenuClicks(bool limited, MenuClicks previous = null, MouseSample m = default, bool landed = false)
    {
        this.limited = limited;
        left = (previous?.left ?? 0) + m.leftClicks;
        right = (previous?.right ?? 0) + m.rightClicks;
        middle = (previous?.middle ?? 0) + m.otherClicks;
        taps = (previous?.taps ?? 0) + (landed ? 1 : 0);
    }
}

/// The cat on the screen. Runs on its own thread, so a busy settings window never makes it stutter.
sealed class Overlay
{
    readonly Model model; Thread thread; volatile bool stop;
    readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
    public Follower follower; public Yarn yarn;
    public volatile bool HasYarn, TrayOpen;
    public volatile MenuClicks Clicks;
    public IntPtr LayerHandle { get; private set; }
    /// Self-test only: replaces the real mouse, and sees every finished frame.
    public Func<double, MouseSample?> script; public Func<Hearing> hearing = Reach.Now; public Action<double, Surface, Follower> watch; public Action done;
    public Exception failed;

    public readonly ObsSource Obs = new ObsSource();
    public Overlay(Model m) { model = m; }
    public void Start()
    {
        if (thread != null) return;
        stop = false; thread = new Thread(() => { try { Loop(); } catch (Exception e) { failed = e; SystemPointer.Restore(true); Program.Oops(e); } finally { Obs.Clear(); } }) { IsBackground = true, Name = "cat" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
    }
    public void Stop() { if (thread == null) return; stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); thread = null; HasYarn = false; SystemPointer.Restore(); }
    public void ToggleYarn() => todo.Enqueue(() => { if (yarn.Present) yarn.Remove(); else yarn.Toss(); });

    void Loop()
    {
        Native.timeBeginPeriod(1);
        using (var trail = new TrailLayer()) using (var win = new Layer(false)) using (var ears = new Ears())
        {
            yarn = new Yarn(); follower = new Follower();
            LayerHandle = win.Handle;
            bool paused = false;
            void ApplyCaptureSetting()
            {
                bool hide = model.set.hideInCaptures && Native.CanExcludeFromCapture;
                win.Exclude(hide); trail.Exclude(hide); yarn.Exclude(hide);
            }
            ApplyCaptureSetting();
            Native.GetCursorPos(out var at); double S = Native.Scale(at), before = 0, slow = 1, raise = 0, fade = 1, scripted = 0;
            follower.jump(new P2(at.x / S + 60, -at.y / S + 30)); win.Canvas(8, 8).Clear(); win.Present(at.x, at.y, 0); win.Show(true);
            float? volume = SystemVolume.Read(), said = null; bool busy = false, menu = false, swapped = false, deaf = false; uint lastInput = 0; string pointer = "";
            DisplayArea area = null;
            var activity = new FullScreen(model.set); var textFocus = new TextFocus();
            IntPtr foreground = IntPtr.Zero, menuWindow = IntPtr.Zero;
            Clicks = null;
            bool desktop = true, fullScreen = false;
            bool away = false, locked = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double sampleAt = 0;
            int frames = 0;
            int Flush()
            {
                int hr = Native.DwmFlush();
                if (hr != 0) OverlayLog.Fault("dwm-flush-failed", $"hr={hr:X8}");
                return hr;
            }
            while (!stop)
            {
                // An 8 kHz mouse can keep posting while we drain the queue.
                // Leave time to render even during a sustained swipe.
                for (int n = 0; n < 512 && Native.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1); n++)
                {
                    // MSG.pt belongs to the input event. The pointer can already
                    // be over a different menu item by the time this frame draws.
                    if (msg.hwnd == ears.Handle && msg.message == 0xFF) { ears.point = msg.p; ears.time = unchecked((int)msg.time); }
                    Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg);
                }
                while (todo.TryDequeue(out var job)) job();
                double now = clock.Elapsed.TotalSeconds, dt = Math.Max(0.001, Math.Min(0.05, now - before)); before = now; slow += dt; raise += dt;
                if (Native.GetCursorPos(out var spot)) at = spot;       // refused on the permission screen: stay where we were
                if (slow > 0.2) ApplyCaptureSetting();
                bool inTray = TrayOpen;
                if (inTray || paused)
                {
                    ears.SampleMenu(false);
                    // The menu and its submenus own the pointer. Discard their clicks
                    // and keystrokes, including the click that dismisses the menu.
                    ears.Read(at, S, swapped);
                    lastInput = 0;
                    if (inTray != paused)
                    {
                        paused = inTray; win.Show(!paused);
                        if (paused)
                        {
                            trail.Clear(); yarn.Pause(true, at); Obs.Clear(); SystemPointer.Restore(); pointer = "own";
                            activity.Reset(); textFocus.Cancel(); follower.StopWatching();
                        }
                        else slow = 1;
                    }
                    if (inTray) { Thread.Sleep(15); continue; }
                }
                var ci = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) }; bool known = Native.GetCursorInfo(ref ci);

                var window = Native.GetForegroundWindow();
                if (slow > 0.2 || window != foreground)
                {
                    if (window != foreground) { activity.Reset(); textFocus.Cancel(); follower.StopWatching(); foreground = window; }
                    area = DisplayArea.Current();
                    slow = 0; swapped = Native.GetSystemMetrics(23) != 0;
                    double s2 = Native.Scale(at); if (s2 != S) { follower.Rescale(S / s2); S = s2; }
                    var v = SystemVolume.Read(); if (v is float a && volume is float b && Math.Abs(a - b) > 0.004f) said = a; volume = v;
                    busy = known && (ci.cursor == SystemPointer.Starting || ci.cursor == SystemPointer.Wait);
                    var gt = new Native.GUITHREAD { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.GUITHREAD)) };
                    menu = Native.GetGUIThreadInfo(0, ref gt) && (gt.flags & 0x14) != 0;
                    var hears = script == null ? hearing() : Hearing.all; deaf = hears != Hearing.all;
                    away = hears == Hearing.elsewhere;
                    desktop = away || script != null || FullScreen.Desktop(window);
                    fullScreen = !desktop && FullScreen.At(window, at);
                    if (!away)
                    {
                        // Keep the whole overlay in order after switching apps.
                        if (trail.Visible) trail.Raise();
                        if (yarn.Layer?.Visible == true) yarn.Layer.Raise();
                        win.Raise();
                    }
                }
                // A game may unlock the pointer and accept a click in the same frame.
                locked = !desktop && Native.GetClipCursor(out var clip) && clip.r - clip.l <= 1 && clip.b - clip.t <= 1;
                bool hidden = script == null && !away && known && FullScreen.Hidden(ci);
                bool visibleMenu = fullScreen && known && !hidden && !locked;
                ears.SampleMenu(visibleMenu && !deaf);
                // Something was typed if Windows saw input and the mouse did nothing. No key is ever read.
                // Windows hides clicks in administrator programs from us, so there the guess would be wrong.
                bool mouseInput = ears.events != 0;
                var m = ears.Read(at, S, swapped);
                mouseInput |= m.Pressed;
                var li = new Native.LASTINPUT { size = 8 }; Native.GetLastInputInfo(ref li); bool typed = lastInput != 0 && li.time != lastInput && !mouseInput && !deaf; lastInput = li.time;
                if (script != null) { scripted += dt; if (!(script(scripted) is MouseSample x)) { done?.Invoke(); return; } m = x; }
                else
                {
                    m.volume = said; m.busy = busy; m.small = menu; m.typed = typed;
                    said = null;
                }

                double k = model.set.size / 100; follower.size = k; follower.allowSleep = model.set.naps; follower.toy = Toys.Read(model.set.toy);
                follower.allowRoam = model.set.roam;
                if (script == null)
                {
                    var press = m.pressedAt is P2 p ? new Native.POINT { x = (int)Math.Round(p.x * S), y = (int)Math.Round(-p.y * S) } : at;
                    m.edgeFacing = area.EdgeFacing(press, S * k);
                }
                bool textCursor = false;
                if (script == null)
                {
                    // Don't count a tremor as a key, or let it discard an edit in flight.
                    if (!m.Pressed && !m.left && !m.right && !m.other && m.scroll == 0 && follower.NearWatchPointer(m.p))
                        mouseInput = false;
                    if (deaf || locked || mouseInput || m.left || m.right || m.other)
                    {
                        textFocus.Cancel();
                        if (deaf || locked || !model.set.watchTyping) follower.StopWatching();
                    }
                    else if (textFocus.Poll(window, m.typed, now, out var caret, out var field) is bool editing)
                    {
                        textCursor = editing;
                        if (!editing || !model.set.watchTyping) follower.StopWatching();
                        else
                        {
                            m.typed = true;
                            var cornerPoint = field is Native.RECT r ? new Native.POINT { x = r.l, y = r.t } : caret ?? at;
                            var anchor = caret ?? cornerPoint;
                            if (FullScreen.Display(cornerPoint) is Native.RECT bounds)
                            {
                                P2 Point(int x, int y) => new P2(x / S, -y / S);
                                m.WatchBeside(Point(anchor.x, anchor.y), Point(bounds.l, bounds.b), Point(bounds.r, bounds.t),
                                    k, caret.HasValue, field.HasValue ? Point(field.Value.l, field.Value.t) : (P2?)null,
                                    field.HasValue ? Point(field.Value.r, field.Value.b) : (P2?)null);
                            }
                        }
                    }
                }
                bool rest = activity.Route(fullScreen, hidden, ref m, now, locked, desktop, textCursor, mouseInput);
                P2? corner = rest && FullScreen.Display(at) is Native.RECT screen ? new P2(screen.r / S, -screen.b / S) : (P2?)null;
                var was = follower.pos; bool touching = follower.Contact.HasValue;
                follower.step(dt, m, corner);
                // Retain the report when the user switches to the taskbar. Count
                // only routed clicks and one impact per swing, even on a hold.
                if (!fullScreen) menuWindow = IntPtr.Zero;
                else if (visibleMenu || window == menuWindow)
                {
                    bool start = window != menuWindow;
                    bool landed = !touching && follower.Contact.HasValue;
                    if (start || m.Pressed || landed || Clicks.limited != deaf)
                        Clicks = new MenuClicks(deaf, start ? null : Clicks, m, landed);
                    menuWindow = window;
                }
                if (!away && script == null && follower.cue is Act cue) model.Sound(cue);
                // Windows can reload its pointers when the theme changes.
                CursorMark? marker = model.set.showDot ? model.set.marker : (CursorMark?)null;
                string want = script != null || !model.set.hidePointer || away || rest ? "own" : (marker?.ToString() ?? "none") + S;
                if (want != pointer || raise > 2 && SystemPointer.NeedsRefresh)
                {
                    if (want == "own") SystemPointer.Restore(); else SystemPointer.Replace(marker, S);
                    pointer = want;
                }
                if (raise > 2) raise = 0;

                fade += ((away ? 0 : 1) - fade) * (1 - Math.Exp(-10 * dt));
                double z = S * k * follower.shrink;
                var style = model.Current;
                var feet = area.Place(follower, style, S, out var frame);
                if (away || rest || style.hero == Power.none) trail.Clear();
                else trail.Step(dt, style, follower, win, feet, z, frame.paw, fade * model.set.opacity);
                double x0 = feet.x - Rig.OriginX * z, y0 = feet.y + Rig.OriginY * z;
                int left = (int)Math.Floor(x0), bottom = (int)Math.Ceiling(y0), w = (int)Math.Ceiling(Rig.CanvasW * z) + 1, h = (int)Math.Ceiling(Rig.CanvasH * z) + 1;
                bool quiet = follower.idle > 1.5 && M.hypot(follower.pos.x - was.x, follower.pos.y - was.y) < 0.05 &&
                    !yarn.Moving && follower.anim.act != Act.play && !follower.anim.act.IsTrick() && !follower.Watching;
                if (fade > 0.01 || script != null)
                {
                    var c = win.Canvas(w, h); Still.Live(c, follower.anim, style, (float)z, (float)((left - x0) / z), (float)((y0 - bottom) / z), frame: frame);
                    // A stalled desktop surface can stay black until the next
                    // move. Refresh its bounds at rest without moving the cat.
                    bool inset = quiet && (Environment.TickCount & 256) != 0;
                    win.Present(left, bottom - h, fade * model.set.opacity, inset);
                    frames++;
                    if (now >= sampleAt)
                    {
                        string backend = style.animal == Animal.picture ? "image" : Renderer.Shared.Software ? "WARP" : "D3D11";
                        OverlayLog.Sample($"pose={follower.anim.act} quiet={quiet} fullscreen={fullScreen} dpi={Math.Round(S * 96)} " +
                            $"backend={backend} frames={frames} inset={inset} exclude={model.set.hideInCaptures} {win.Diagnostics}");
                        sampleAt = now + 0.5;
                    }
                    watch?.Invoke(scripted, c, follower);
                }
                else win.Present(left, bottom - h, 0);
                yarn.Pause(rest || away, at);
                if (!rest && !away) yarn.Step(dt, at, m.left, S);
                HasYarn = yarn.Present;
                if (away) Obs.Clear();
                else if (Obs.Requested) Obs.Capture(model.set.obsDisplay, window, trail, yarn.Layer, win);

                // Napping costs next to nothing: drop the frame rate when little is happening.
                if (script != null) Thread.Sleep(8);
                else if (fade < 0.01) Thread.Sleep(55);
                else if (quiet || follower.anim.act == Act.sleep && (rest || follower.idle > 45))
                {
                    // Wait for composition just like the moving path, within
                    // the existing idle frame budget.
                    double start = clock.Elapsed.TotalSeconds;
                    Flush();
                    int delay = follower.anim.act == Act.sleep ? 55 : 26;
                    int leftMs = delay - (int)((clock.Elapsed.TotalSeconds - start) * 1000);
                    if (leftMs > 0) Thread.Sleep(leftMs);
                }
                else if (Flush() != 0) Thread.Sleep(15);
            }
            LayerHandle = IntPtr.Zero; yarn.Remove();
        }
    }
}

/// A ball of yarn that lives on the screen. Drag it, throw it, or let the cat bump into it. Screen pixels, y down.
sealed class Yarn
{
    sealed class Ball : Layer
    {
        public Action grab, away; public Ball() : base(true, "Cat Cursor yarn") { }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x201) grab(); else if (m.Msg == 0x204) { away(); return; } base.WndProc(ref m); }
    }
    Ball win; double x, y, vx, vy, spin, lx, ly, S = 1; bool grabbed, gone, red, paused;
    const double R = 17;
    public bool Present => win != null;
    public Layer Layer => win;
    public bool Moving => win != null && (grabbed || M.hypot(vx, vy) > 3);
    bool excluded;
    public void Exclude(bool hide) { excluded = hide; win?.Exclude(hide); }

    public void Toss()
    {
        Native.GetCursorPos(out var p); S = Native.Scale(p); gone = false;
        if (win == null) win = new Ball { grab = () => { grabbed = true; vx = vy = 0; }, away = () => gone = true };
        win.Exclude(excluded);
        x = lx = p.x; y = ly = p.y; vx = M.random(380, 620) * (M.random(0, 1) < 0.5 ? 1 : -1) * S; vy = M.random(-300, 300) * S;
        Paint(); if (!paused) { win.Show(true); win.Raise(); }
    }
    public void Pause(bool pause, Native.POINT p)
    {
        if (paused == pause) return;
        paused = pause; grabbed = false; lx = p.x; ly = p.y; win?.Show(!pause);
    }
    public void Remove() { win?.Dispose(); win = null; grabbed = false; }

    public void Step(double dt, Native.POINT p, bool held, double scale)
    {
        if (win == null) return;
        if (gone) { Remove(); return; }
        double px = (p.x - lx) / dt, py = (p.y - ly) / dt, r = R * S; lx = p.x; ly = p.y; bool was = Moving;
        if (grabbed)
        {
            if (held) { vx += (px - vx) * 0.35; vy += (py - vy) * 0.35; spin += (p.x - x) / r; x = p.x; y = p.y; }
            else { grabbed = false; double s = M.hypot(vx, vy), top = 1600 * S; if (s > top) { vx *= top / s; vy *= top / s; } }
        }
        else
        {
            double ox = x - p.x, oy = y - p.y, d = M.hypot(ox, oy), sp = M.hypot(px, py);
            if (!held && d < r + 4 && sp > 420 * S) { double n = Math.Max(d, 1), push = Math.Min(700 * S, sp * 0.45); vx = ox / n * push * 0.4 + px / sp * push; vy = oy / n * push * 0.4 + py / sp * push; }
            x += vx * dt; y += vy * dt; spin += vx * dt / r; double f = Math.Exp(-1.5 * dt); vx *= f; vy *= f;
            if (M.hypot(vx, vy) < 3) vx = vy = 0;
            var i = new Native.MONITORINFO { size = 40 }; Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { x = (int)x, y = (int)y }, 2), ref i); var b = i.work;
            if (x < b.l + r) { x = b.l + r; vx = Math.Abs(vx) * 0.7; } if (x > b.r - r) { x = b.r - r; vx = -Math.Abs(vx) * 0.7; }
            if (y < b.t + r) { y = b.t + r; vy = Math.Abs(vy) * 0.7; } if (y > b.b - r) { y = b.b - r; vy = -Math.Abs(vy) * 0.7; }
        }
        if (Moving || was || red != Model.Red) Paint();
    }
    void Paint()
    {
        red = Model.Red; int n = (int)(64 * S); var c = win.Canvas(n, n); c.Clear();
        using (var g = Graphics.FromImage(c.bmp)) using (var gold = new SolidBrush(Style.Rgb(red ? "C23A54" : "E5B437"))) using (var ground = new SolidBrush(Color.FromArgb(36, 0, 0, 0)))
        using (var white = new Pen(Color.White, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var thread = new Pen(gold, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var dark = new Pen(Style.Rgb(red ? "8E2239" : "B98A1E"), 1.1f)) using (var clip = new GraphicsPath())
        {
            Effects.Setup(g, n, (float)S); const float r = 16;
            g.FillEllipse(ground, 20, 11, 34, 11);
            g.DrawBezier(white, 38, 18, 48, 8, 52, 22, 61, 15); g.FillEllipse(Brushes.White, 32 - r - 1.8f, 32 - r - 1.8f, 2 * r + 3.6f, 2 * r + 3.6f); g.DrawBezier(thread, 38, 18, 48, 8, 52, 22, 61, 15);
            g.FillEllipse(gold, 32 - r, 32 - r, 2 * r, 2 * r);
            clip.AddEllipse(32 - r + 0.4f, 32 - r + 0.4f, 2 * r - 0.8f, 2 * r - 0.8f); g.SetClip(clip);
            foreach (var (turn, lines) in new[] { (0.5, 5), (-1.0, 4), (2.2, 4) })
            {
                var st = g.Save(); g.TranslateTransform(32, 32); g.RotateTransform((float)((turn - spin) * 57.29578));
                for (int i = 0; i < lines; i++) { float q = 3 + i * 3.2f; g.DrawBezier(dark, -r, q - 5, -r / 3, q + 3, r * 0.23f, q + 3.7f, r * 0.7f, q - 3); }
                g.Restore(st);
            }
        }
        win.Present((int)(x - n / 2.0), (int)(y - n / 2.0), 1);
    }
}
