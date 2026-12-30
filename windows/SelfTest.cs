using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Threading;

/// Logic checks use a scripted mouse. The screen test also sends real input.
static class SelfTest
{
    static readonly StringBuilder log = new StringBuilder(); static bool ok = true;
    static void Check(string n, bool b, object note = null) { log.AppendLine((b ? "PASS " : "FAIL ") + n + "  " + note); ok &= b; }
    static MouseSample At(double x, double y) => new MouseSample { p = new P2(x, y) };
    static HashSet<Act> Go(double secs, Follower f, Func<double, int, MouseSample> g) { var s = new HashSet<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); s.Add(f.anim.act); } return s; }
    static Follower Fresh() { var f = new Follower { size = 0.72 }; f.jump(new P2(500, 500)); Go(1.5, f, (t, i) => At(500, 500)); return f; }
    static List<Act> Cues(double secs, Func<double, int, MouseSample> g) { var f = Fresh(); var l = new List<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); if (f.cue is Act a) l.Add(a); } return l; }

    static void FullScreenTest()
    {
        var screen = new Native.RECT { l = -1920, t = 100, r = 0, b = 1180 };
        var client = screen; client.t += 32;
        Check("full screen on a second monitor, not a maximized window", FullScreen.Covers(screen, screen) && !FullScreen.Covers(client, screen));
        var cursor = new Native.CURSORINFO { cursor = (IntPtr)1, flags = 1 };
        Check("visible Windows cursor", !FullScreen.Hidden(cursor));
        cursor.flags = 0; Check("hidden Windows cursor", FullScreen.Hidden(cursor));
        cursor.flags = 2; Check("suppressed Windows cursor", FullScreen.Hidden(cursor));
        cursor.flags = 1; cursor.cursor = IntPtr.Zero; Check("game removed the cursor", FullScreen.Hidden(cursor));

        var settings = new Settings(); var a = new FullScreen(settings); var m = At(-960, -640);
        Check("ignore a brief cursor change", !a.ShouldRest(false, true, m, 0) && !a.ShouldRest(false, false, m, 0.05));
        Check("a windowed game can hide the cursor", !a.ShouldRest(false, true, m, 0.1) && a.ShouldRest(false, true, m, 0.3));
        Check("return immediately in a window", !a.ShouldRest(false, false, m, 0.5));
        Check("lock takes effect without waiting", a.ShouldRest(false, false, m, 0.6, locked: true));
        settings.cornerCapture = false;
        Check("capture is optional", !a.ShouldRest(true, true, m, 0.9, locked: true));
        settings.cornerCapture = true;
        a.Reset();
        Check("rest when the game hides the cursor", !a.ShouldRest(true, true, m, 1) && a.ShouldRest(true, true, m, 1.2));
        Check("visible pointer stays put by default", !a.ShouldRest(true, false, m, 2) && !a.ShouldRest(true, false, m, 9));
        settings.cornerIdle = true;
        Check("visible cursor wakes the cat", !a.ShouldRest(true, false, m, 10));
        Check("wait for two seconds of inactivity", !a.ShouldRest(true, false, m, 11.99) && a.ShouldRest(true, false, m, 12));
        m.p.x++; Check("movement wakes the cat", !a.ShouldRest(true, false, m, 13));
        m.scroll = 1; Check("scrolling keeps the cat awake", !a.ShouldRest(true, false, m, 16));
        m.leftClicks = 1; m.volume = 0.5f; m.typed = true;
        Check("game input does not wake a hidden pointer", !a.ShouldRest(true, true, m, 17) && a.ShouldRest(true, true, m, 17.2));
        Check("desktop and taskbar never park the cat",
            FullScreen.IsShell("Progman") && FullScreen.IsShell("WorkerW") && FullScreen.IsShell("Shell_TrayWnd") &&
            !FullScreen.IsShell("CabinetWClass") && !a.ShouldRest(true, true, m, 18, locked: true, desktop: true) &&
            !a.ShouldRest(true, false, At(0, 0), 19, desktop: true) && !a.ShouldRest(true, false, At(0, 0), 24, desktop: true));

        var f = Fresh(); f.toy = Plaything.yarn; f.jump(m.p);
        var edge = new P2(screen.r, -screen.b);
        bool silent = true; double peak = 0, first = 0, last = 0, arrival = 0;
        for (int i = 0; i < 300; i++)
        {
            m.p.x += i % 2 == 0 ? 100 : -100;
            var prev = f.pos; f.step(1 / 60.0, m, edge);
            double speed = 60 * M.hypot(f.pos.x - prev.x, f.pos.y - prev.y);
            peak = Math.Max(peak, speed); if (i == 4) first = speed;
            if (arrival == 0 && f.anim.act == Act.sit) arrival = i/60.0;
            if (arrival == 0) last = speed;
            silent &= f.cue == null;
        }
        Check("accelerates and brakes gently on the way to the corner", first < 55 && peak > 285 && peak < 351 &&
            last < 60 && arrival > 2.9 && arrival < 4.5, $"arrival {arrival:0.00}s, peak {peak:0.00}, first {first:0.0}, last {last:0.0}");
        Check("sits before choosing an activity", silent && f.anim.act == Act.sit && f.anim.toyShow == 0
            && f.pos.x > edge.x - 80 && f.pos.x < edge.x - 30 && f.pos.y < edge.y + 60 && f.pos.y > edge.y + 15);
        var cycle = new HashSet<Act>(); bool nearby = true, slept = false;
        for (int i = 0; i < 60 * 240; i++)
        {
            f.step(1 / 60.0, m, edge); cycle.Add(f.anim.act);
            nearby &= f.pos.x > edge.x - 120 && f.pos.x < edge.x && f.pos.y < edge.y + 60 && f.pos.y > edge.y;
            silent &= f.cue == null;
            if (!slept && f.anim.act == Act.sleep)
            {
                Check("does something before the first nap", cycle.Count >= 3);
                slept = true;
            }
        }
        Check("varied corner routine stays local and quiet", silent && nearby &&
            cycle.IsSupersetOf(new[] { Act.meow, Act.wake, Act.walk, Act.run, Act.scoot, Act.stretch, Act.play, Act.sleep }));
        Check("all four quiet tricks can play in the game corner", cycle.IsSupersetOf(Acts.Tricks));
        f.allowSleep = false; f.toy = Plaything.none; cycle.Clear();
        for (int i = 0; i < 1800; i++) { f.step(1 / 60.0, m, edge); cycle.Add(f.anim.act); }
        Check("respects disabled naps and toys", !cycle.Contains(Act.play) && !cycle.Contains(Act.sleep));
        var moves = Go(1.6, f, (t, i) => At(m.p.x, m.p.y));
        Check("returns to the real cursor without replaying clicks", moves.Contains(Act.run) && !moves.Contains(Act.leftPaw) && f.gap < 45 && f.anim.act == Act.idle);
    }

    static void MotionTest()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            var f = Fresh();
            double dt = 1.0 / fps, worstAngle = 0;
            for (int i = 0; i < fps; i++)
            {
                // The mouse turns north while the cat is still far to its left.
                double t = i * dt;
                var prev = f.pos;
                f.step(dt, At(2100, 500 + Math.Max(0, t - 0.45) * 460));
                if (t < 0.35) continue;
                var facing = Rig.ProjectGround(M.cos(f.anim.heading), M.sin(f.anim.heading));
                double mismatch = Math.Atan2(facing.y, facing.x) - Math.Atan2(f.pos.y - prev.y, f.pos.x - prev.x);
                worstAngle = Math.Max(worstAngle, Math.Abs(M.wrapAngle((float)mismatch)));
            }
            Check("faces the chase path at " + fps + " fps", worstAngle < 0.12, $"{worstAngle * 180 / Math.PI:0.0} degrees");

            foreach (int span in new[] { 1920, 2560, 3840 })
            {
                var runner = Fresh();
                double arrival = 0;
                bool ran = false;
                for (int i = 1; i <= fps * 2; i++)
                {
                    runner.step(dt, At(500 + span, 500 + span * 0.45));
                    ran |= runner.anim.act == Act.run;
                    if (runner.gap < 55) { arrival = i * dt; break; }
                }
                Check($"smooth catch-up across {span} at {fps} fps", ran && arrival >= .3 && arrival < .95,
                      $"{arrival:0.000}s");
            }
            var turns = Fresh();
            bool shook = false;
            for (int i = 0; i < fps * 2; i++)
            {
                turns.step(dt, At((i * 6 / fps) % 2 == 0 ? 2400 : 100, 500));
                shook |= turns.anim.act == Act.purr || turns.anim.act == Act.fall;
            }
            Check($"long swipes do not interrupt the run at {fps} fps", !shook);

            foreach (double v in new[] { 65.0, 310 })
            {
                f = Fresh(); double slip = 0; int planted = 0;
                double lastX = 0; bool support = false;
                for (int i = 0; i < 2 * fps; i++)
                {
                    f.step(dt, At(500 + v * i * dt, 500));
                    var p = f.anim.pose;
                    bool down = i > fps && p.fl.z < 5.01 && p.lift < 0.01;
                    double x = f.pos.x + p.fl.x * (1 - p.squash * 0.5) * f.size;
                    if (down && support) { slip = Math.Max(slip, Math.Abs(x - lastX)); planted++; }
                    support = down; lastX = x;
                }
                Check($"planted paw at {v} units/s and {fps} fps", planted > 1 && slip < 0.8, $"{planted} contacts, {slip:0.00} px drift");
            }
        }
        var input = At(500, 500); input.typed = true;
        var a = new FullScreen(new Settings());
        Check("short hidden intervals during editing do not start a chase",
            !a.ShouldRest(false, false, input, 0, textCursor: true) && !a.ShouldRest(false, true, input, 0.05) &&
            !a.ShouldRest(false, true, input, 0.4) && a.ShouldRest(false, true, input, 0.5, locked: true));
        var cat = Fresh();
        Check("a key without a field never starts typing", !Go(2, cat, (t, i) => input).Contains(Act.typing));
        input.WatchBeside(new P2(700, 500), new P2(), new P2(1300, 900), cat.size);
        Go(1, cat, (t, i) => input); var seat = cat.pos;
        var acts = Go(1.2, cat, (t, i) => {
            var k = input;
            if (i % 2 == 0) k.WatchBeside(k.p, new P2(), new P2(1300, 900), cat.size, false);
            else k.WatchBeside(new P2(700 + i / 4, 500), new P2(), new P2(1300, 900), cat.size);
            return k;
        });
        Check("small edits and missing caret samples stay seated", acts.SetEquals(new[] { Act.typing }) && M.hypot(cat.pos.x - seat.x, cat.pos.y - seat.y) < 1);
    }

    static void FollowTest()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            double dt = 1.0 / fps;
            foreach (bool right in new[] { true, false })
            {
                var cat = Fresh();
                bool hit = false, followed = true;
                for (int i = 0; i < 3 * fps; i++)
                {
                    var m = At(500 + i * dt * 110, 500);
                    m.right = right; m.other = !right;
                    if (i == 0) { if (right) m.rightClicks++; else m.otherClicks++; }
                    cat.step(dt, m);
                    hit |= cat.Contact is P2 p && p.x == 500 && p.y == 500;
                    if (i >= fps) followed &= m.p.x - cat.pos.x < 65 && (cat.anim.act == Act.walk || cat.anim.act == Act.run);
                }
                Check($"follows after a held {(right ? "right" : "middle")} tap at {fps} fps", hit && followed);
            }
            var f = Fresh();
            bool moving = true, forward = true;
            for (int i = 0; i < 9 * fps; ++i)
            {
                double x = f.pos.x;
                f.step(dt, At(500 + i * 0.38, 500));
                forward &= f.pos.x >= x - 0.01;
                if (i > fps) moving &= f.anim.act == Act.walk && f.idle == 0 && !f.Roaming;
            }
            Check($"subpixel travel never becomes idle at {fps} fps", moving && forward);
            f = Fresh();
            bool circle = true;
            for (int i = 0; i < fps * 4; ++i)
            {
                var before = f.pos;
                double angle = 13 * i * dt;
                f.step(dt, At(500 + 80 * Math.Sin(angle), 420 + 80 * Math.Cos(angle)));
                if (i >= fps) circle &= f.anim.act == Act.run && M.hypot(f.pos.x - before.x, f.pos.y - before.y) > 10 * dt;
            }
            Check($"circles never pin the cat or trigger a shake at {fps} fps", circle);
            f = Fresh();
            int changes = 0;
            for (int i = 0; i < fps * 4; ++i)
            {
                var prev = f.anim.act;
                f.step(dt, At(500 + 14 * Math.Floor(i * dt * 8), 500));
                if (i >= fps && prev != f.anim.act) changes++;
            }
            Check($"bursty samples keep a steady gait at {fps} fps", changes <= 2, changes);
            var angles = new HashSet<int>();
            bool spaced = true;
            foreach (double angle in new[] { 0, -0.6, -1.57, -2.54, -3.14 })
            {
                f = Fresh();
                for (int i = 0; i < fps * 3; i++)
                    f.step(dt, At(500 + Math.Cos(angle) * 360, 500 + Math.Sin(angle) * 360));
                angles.Add((int)Math.Round(f.anim.heading * 10));
                spaced &= f.gap > 32 && f.gap < 45 && f.anim.act == Act.idle;
            }
            Check($"arrivals include a front view and varied diagonals at {fps} fps",
                spaced && angles.Contains(-16) && angles.Count >= 5, string.Join(", ", angles));
        }
    }

    static void TrickTest()
    {
        var f = Fresh();
        var seen = new HashSet<Act>();
        for (int i = 0; i < Acts.Tricks.Length; i++)
        {
            var point = At(500 + 5 * i, 500);
            // Fresh() already waited 1.5 s. Sample at the same idle time
            // every round, before even the shortest gesture has finished.
            Go(4.4 - f.calm, f, (t, j) => point);
            var act = f.anim.act;
            Check($"quiet desktop trick {i+1} is new", act.IsTrick() && seen.Add(act) && f.cue == null, act);
            point.p.x += 5;
            f.step(1.0/60, point);
            Check($"small motion interrupts {act}", !f.anim.act.IsTrick());
            Go(0.4, f, (t, j) => point);
            Check($"upright again after {act}", M.abs(f.anim.pose.rollX) < 0.02f);
        }
        foreach (var act in Acts.Tricks)
        {
            var a = new Animator();
            a.play(act);
            bool distinct = false, finite = true;
            for (int i = 0; i < 240; i++)
            {
                a.step(1f / 60);
                var p = a.pose;
                finite &= p.fl.Length < 85 && p.fr.Length < 85 && p.head.Length < 95;
                if (act == Act.belly) distinct |= M.abs(p.rollX) > 2.7 && M.abs(p.fl.z-p.fr.z) > 12;
                if (act == Act.groom) distinct |= Math.Max(p.fl.z,p.fr.z) > 55;
                if (act == Act.knead) distinct |= M.abs(p.fl.z-p.fr.z) > 8 && M.abs(p.chest.y) > 2;
                if (act == Act.pounce) distinct |= p.lift > 14 && p.fl.x > 31;
            }
            Check($"{act} completes its gesture and lands", distinct && finite && a.finished &&
                  M.abs(a.pose.rollX) < 0.01 && M.abs(a.pose.lift) < 0.01);
        }
    }

    static void TypingTest()
    {
        // A stationary mouse and a moving chat caret. A mix of narrow and wide characters
        // arrives in bursts, including occasional missing caret positions from the editor.
        foreach (int fps in new[] { 30, 60, 144 })
        {
            var f = Fresh();
            MouseSample Edit(double x, double y, bool caret = true, double top = 490, bool bounds = true)
            {
                var m = At(500, 500); m.typed = true;
                m.WatchBeside(caret ? new P2(x, y) : m.p, new P2(), new P2(1400, 900), f.size, caret,
                    bounds ? new P2(380,top) : (P2?)null, bounds ? new P2(960,390) : (P2?)null);
                return m;
            }
            double dt = 1.0 / fps, x = 390;
            Go(1, f, (t, i) => Edit(x, 460));
            var seat = f.pos;
            var yaw = f.anim.pose.headYaw;
            float heading = f.anim.heading;
            double travel = 0, next = 0;
            int key = 0;
            bool seated = true, left = false, right = false;
            for (int i = 0; i < fps * 3.5; i++)
            {
                var m = At(500, 500);
                if (i * dt >= next && key < 24)
                {
                    x += key % 2 == 0 ? 13 : 9;
                    next += key % 3 == 0 ? 0.14 : 0.08;
                    key++; m = Edit(x, 460, key % 9 != 0, bounds: key % 7 != 0);
                }
                f.step(dt, m);
                travel = Math.Max(travel, M.hypot(f.pos.x - seat.x, f.pos.y - seat.y));
                seated &= f.Watching && f.anim.act == Act.typing && M.abs(M.wrapAngle(f.anim.heading - heading)) < 0.01;
                left |= f.anim.pose.fl.z - f.anim.pose.fr.z > 5;
                right |= f.anim.pose.fr.z - f.anim.pose.fl.z > 5;
            }
            Check($"stays above the left corner during long edits at {fps} fps",
                seated && travel < 0.15 && seat.x >= 380 && seat.x < 420 && seat.y >= 510, $"travel {travel:0.000}");
            Check($"looks right and alternates paws at {fps} fps", f.anim.pose.headYaw - yaw > 0.55 && left && right);
            float pitch = f.anim.pose.headPitch;
            var wrap = Edit(390, 405);
            Go(0.8, f, (t, i) => i == 0 ? wrap : At(500, 500));
            Check($"turns down at a line wrap without walking at {fps} fps", f.anim.act == Act.typing &&
                f.anim.pose.headPitch < pitch - 0.14 && f.anim.pose.headYaw < yaw + 0.08 &&
                M.hypot(f.pos.x - seat.x, f.pos.y - seat.y) < 0.15);
            var box = Go(0.6, f, (t, i) => Edit(530 + i, 430, top: 515));
            Check($"rides a taller chat box at {fps} fps", box.SetEquals(new[] { Act.typing }) &&
                Math.Abs(f.pos.y - seat.y - 25) < 0.15 && Math.Abs(f.pos.x - seat.x) < 0.15);
            var missing = Go(0.7, f, (t, i) => Edit(1200, 250, false, bounds: false));
            Check($"lost bounds never substitute the mouse at {fps} fps", missing.SetEquals(new[] { Act.typing }) &&
                Math.Abs(f.pos.y - seat.y - 25) < 0.15 && Math.Abs(f.pos.x - seat.x) < 0.15);
            bool steady = true;
            for (int i = 0; i < fps; i++)
            {
                f.step(dt, At(500 + i % 3 - 1, 501));
                steady &= f.Watching && f.anim.act == Act.typing;
            }
            Check($"small mouse tremors leave typing uninterrupted at {fps} fps", steady);
            for (int i = 0; i <= 6; i++) f.step(dt, At(500 + i * 0.4, 500));
            Check($"a slow mouse departure ends typing at {fps} fps", !f.Watching);
            f.step(dt, Edit(700, 460));
            f.step(dt, Edit(700, 460));
            var click = At(500, 500); click.leftClicks = 1;
            bool watching = f.Watching;
            f.step(dt, click);
            Check($"a click interrupts typing immediately at {fps} fps", watching && !f.Watching && f.cue == Act.leftPaw);
        }
    }

    static void EdgeTest()
    {
        var bounds = new Rectangle(-1920, -200, 1920, 1080);
        var screen = new DisplayArea(bounds);
        var screens = new DisplayArea(bounds, new Rectangle(0, 0, 1280, 720));
        var stacked = new DisplayArea(bounds, new Rectangle(-1920, 880, 1920, 1080));
        var style = Style.Builtins[0].Copy(); style.accessory = Accessory.santa; style.tail = 1.3f;
        var a = new Animator(); bool inside = true;
        foreach (var act in new[] { Act.idle, Act.walk, Act.run, Act.roll, Act.sleep, Act.fall, Act.typing })
        for (int i = 0; i < 24; i++)
        {
            a.heading = M.PI * i / 12; a.play(act); a.seek(i / 20f);
            var frame = Still.Frame(a, style);
            foreach (double scale in new[] { 0.36, 0.72, 1.5, 3.0 })
            foreach (int x in new[] { bounds.Left, bounds.Right - 1 }) foreach (int y in new[] { bounds.Top, bounds.Bottom - 1 })
            {
                var feet = screen.Fit(new P2(x, y), scale, frame, false);
                bool Visible(V4 p)
                {
                    double r = (p.w + frame.u.p1.y) * scale;
                    double px = feet.x + (p.x - Rig.OriginX) * scale, py = feet.y - (p.y - Rig.OriginY) * scale;
                    return px - r >= bounds.Left && px + r <= bounds.Right && py - r >= bounds.Top && py + r <= bounds.Bottom;
                }
                inside &= frame.prims.All(q => Visible(q.a) && Visible(q.b));
            }
        }
        Check("hat, tail and paws inside all four corners at every scale", inside);
        var cat = Still.Frame(a, style);
        Check("cross a shared edge without jumping", screens.Fit(new P2(0, 300), 1, cat, false).x == 0 &&
            stacked.Fit(new P2(-600, 880), 1, cat, false).y == 880);
        Check("keep clear of gaps between offset monitors", screens.Fit(new P2(-2, -100), 1, cat, false).x <= -50);
        bool SideTap(Follower f, RigFrame shown)
        {
            var normal = Still.Frame(f.anim, style);
            return shown.head.Equals(normal.head) && shown.paw.Equals(normal.paw) &&
                   shown.bones[0].SequenceEqual(normal.bones[0]) && shown.bones[1].SequenceEqual(normal.bones[1]);
        }
        foreach (var button in new[] { Act.leftPaw, Act.rightPaw, Act.bothPaws })
        {
            double worst = 0, nearest = 0; int hits = 0, high = 0; bool sideways = true;
            foreach (var point in new[] {
                new Point(-1920,350), new Point(-1,350), new Point(-960,-200), new Point(-960,879),
                new Point(-1920,-200), new Point(-1,-200), new Point(-1920,879), new Point(-1,879),
                new Point(-1912,350), new Point(-971,-141), new Point(-700,873), new Point(-12,330) })
            foreach (double dpi in new[] { 1, 1.25, 2 })
            foreach (int fps in new[] { 30, 60, 144 })
            {
                var f = new Follower { size = 0.85 };
                var pos = new P2(point.X / dpi, -point.Y / dpi);
                f.jump(new P2(pos.x + 85, pos.y + 30));
                bool landed = false;
                for (int i = -fps; i < fps; i++)
                {
                    var m = At(pos.x, pos.y);
                    m.edgeFacing = screen.EdgeFacing(new Native.POINT { x = point.X, y = point.Y }, dpi * f.size);
                    if (i == 0)
                    {
                        if (button == Act.leftPaw) m.leftClicks++;
                        if (button == Act.rightPaw) m.rightClicks++;
                        if (button == Act.bothPaws) m.otherClicks++;
                    }
                    f.step(1.0 / fps, m);
                    if (!f.Contact.HasValue) continue;
                    landed = true;
                    var feet = screen.Place(f, style, dpi, out var tap);
                    double z = dpi * f.size * f.shrink;
                    double Dist(V2 v) => M.hypot(feet.x + z * (v.x - Rig.OriginX) - point.X, feet.y - z * (v.y - Rig.OriginY) - point.Y);
                    worst = Math.Max(worst, Dist(tap.impact.Value));
                    if (feet.y > -f.pos.y * dpi)
                    {
                        high++;
                        sideways &= SideTap(f, tap);
                        continue;
                    }
                    worst = Math.Max(worst, Dist(tap.paw));
                    double Toe(int which) => Dist(tap.bones[which][3]) / z;
                    nearest = Math.Max(nearest, button == Act.leftPaw ? Toe(0) : button == Act.rightPaw ? Toe(1) : Math.Max(Toe(0), Toe(1)));
                }
                if (landed) hits++;
            }
            Check($"{button} stays sideways when constrained by the top edge", high > 0 && sideways);
            Check($"rendered {button} reaches side and bottom targets and marks every press", hits == 108 && worst < 0.05 && nearest < 10,
                  $"{hits} hits, worst error {worst:0.000}px, toe {nearest:0.00}");
        }
        // The pointer already moved to the other screen before a short
        // press was consumed. A DPI change follows during the downswing.
        var cross = new Follower { size = 0.72 };
        cross.jump(new P2(-25, 42));
        bool landedAcross = false;
        for (int i = 0; i < 60; i++)
        {
            if (i == 3) cross.Rescale(0.5);
            double dpi = i < 3 ? 1 : 2;
            var m = At(150 / dpi, -80 / dpi);
            if (i == 0) { m.leftClicks = 1; m.pressedAt = new P2(-1, 35); m.edgeFacing = 1; }
            cross.step(1.0 / 60, m);
            if (!cross.Contact.HasValue) continue;
            var feet = screens.Place(cross, style, dpi, out var hit);
            double z = dpi * cross.size;
            landedAcross = M.hypot(feet.x + z * (hit.paw.x - Rig.OriginX) + 1, feet.y - z * (hit.paw.y - Rig.OriginY) + 35) < 0.05 &&
                           feet.x < 0 && hit.impact.HasValue &&
                           M.hypot(feet.x + z * (hit.bones[0][3].x - Rig.OriginX) + 1, feet.y - z * (hit.bones[0][3].y - Rig.OriginY) + 35) < 5;
            break;
        }
        Check("press survives moving across a staggered DPI boundary", landedAcross);
        foreach (int fps in new[] { 30, 60, 144 })
        {
            bool released = true, sideways = true;
            double miss = 0;
            int impacts = 0;
            foreach (int x in new[] { -1919, -960, -1 })
            {
                var f = new Follower { size = 0.85 };
                f.jump(new P2(x + 50, 110));
                bool previous = false;
                for (int i = -fps; i < fps * 2; i++)
                {
                    var m = At(x, 199);
                    m.edgeFacing = screen.EdgeFacing(new Native.POINT { x = x, y = -199 }, f.size);
                    m.left = i >= 0;
                    if (i == 0) m.leftClicks++;
                    f.step(1.0 / fps, m);
                    var feet = screen.Place(f, style, 1, out var swat);
                    if (f.anim.act == Act.leftPaw) sideways &= SideTap(f, swat);
                    if (f.Contact.HasValue)
                    {
                        if (!previous) impacts++;
                        var mark = swat.impact.Value;
                        miss = Math.Max(miss, M.hypot(feet.x + (mark.x - Rig.OriginX) * f.size - x,
                                                     feet.y - (mark.y - Rig.OriginY) * f.size + 199));
                    }
                    previous = f.Contact.HasValue;
                    if (i >= fps) released &= !f.anim.act.IsTap() && !previous && f.anim.act != Act.drag;
                }
            }
            Check($"holding left at the top taps sideways only once at {fps} fps",
                released && sideways && impacts == 3 && miss < 0.05,
                $"{impacts} hits, mark {miss:0.00}px, normal pose {sideways}");
        }
    }

    static void MenuInputTest()
    {
        var goal = new Native.POINT { x = 386, y = 98 };
        var moved = new Native.POINT { x = 740, y = 542 };
        foreach (int mask in new[] { 1, 4, 16 })
        {
            var button = new MouseButton();
            Check($"polled button {mask} fires once per press", button.Read(true, goal) == 1 &&
                button.Point.x == goal.x && button.Read(true, moved) == 0 && button.Read(false, moved) == 0 &&
                button.Read(true, moved) == 1 && button.Point.x == moved.x);
            button.Raw(mask, mask, moved, Environment.TickCount);
            Check($"delayed raw button {mask} does not double click", button.Read(true, moved) == 0);
            button.Raw(mask << 1, mask, goal, Environment.TickCount);
            button.Read(false, goal);
            button.Raw(mask | mask << 1, mask, goal, Environment.TickCount);
            Check($"quick raw button {mask} between frames keeps the press point",
                button.Read(false, moved) == 1 && button.Point.x == goal.x);
            button.Raw(mask, mask, goal, Environment.TickCount);
            Check($"delayed button state {mask} does not double click",
                button.Read(false, moved) == 1 && button.Read(true, moved) == 0);

            button = new MouseButton();
            button.Sample(true, goal, 100);
            button.Sample(false, moved, 112);
            Check($"full press between two renders {mask} keeps the down point",
                button.Read(false, moved) == 1 && button.Point.x == goal.x);
            button.Raw(mask | mask << 1, mask, goal, 98);
            Check($"raw copy after release {mask} is silent", button.Read(false, moved) == 0);
            button.Sample(true, moved, 170);
            button.Sample(false, moved, 190);
            button.Raw(mask | mask << 1, mask, goal, 166);
            Check($"event point wins over button sample {mask}", button.Read(false, moved) == 1 && button.Point.x == goal.x);
            button.Sample(true, goal, 220);
            button.Sample(false, goal, 232);
            button.Raw(mask | mask << 1, mask, moved, 285);
            Check($"separate raw and sampled clicks {mask} are preserved", button.Read(false, moved) == 2 && button.Point.x == moved.x);
        }
        foreach (bool locked in new[] { false, true })
        foreach (int close in new[] { 0, 1, 5 })
        {
            var activity = new FullScreen(new Settings());
            var f = Fresh();
            var m = At(500, 500);
            activity.Route(true, false, ref m, 0);
            int sounds = 0, hits = 0;
            bool parked = false;
            for (int i = 0; i < 60; i++)
            {
                bool captured = i >= close;
                m = captured ? At(960, 540) : At(500, 500);
                if (i == 0)
                {
                    m.leftClicks = 1; m.left = true;
                    m.pressedAt = locked ? m.p : new P2(500, 500);
                }
                if (i > close) { m.rightClicks = 1; m.right = true; }
                parked = activity.Route(true, captured, ref m, (i+1) / 60.0, locked && captured);
                f.step(1 / 60.0, m, parked ? new P2(1920, 0) : (P2?)null);
                if (f.cue.HasValue) sounds++;
                if (f.Contact is P2 p && p.x == 500 && p.y == 500 && f.anim.act == Act.leftPaw) hits++;
            }
            Check($"menu click before capture at frame {close}, lock {locked}", hits >= 3 && sounds == 1 && parked);
        }
    }

    static void PointerTest()
    {
        // The desktop loop caps animation steps at 50 ms. On a busy
        // machine a burst of wheel events can fit inside the return stroke.
        foreach (int fps in new[] { 7, 8, 10, 30, 60, 144 })
        {
            int passed = 0;
            foreach (int button in new[] { 1, 2, 3 })
            foreach (int direction in new[] { -1, 1 })
            {
                var cat = Fresh();
                int wheels = 0, sounds = 0;
                bool landed = false, rolled = false;
                for (int i = 0; i < 2 * fps; i++)
                {
                    var m = At(500, 500);
                    if (i == 0)
                    {
                        if (button == 1) m.leftClicks++;
                        if (button == 2) m.rightClicks++;
                        if (button == 3) m.otherClicks++;
                    }
                    while (wheels < 6 && i >= (0.6 + wheels * 0.06) * fps)
                    {
                        m.scroll += direction * 6;
                        wheels++;
                    }
                    cat.step(Math.Min(0.05, 1.0 / fps), m);
                    landed |= cat.Contact.HasValue;
                    rolled |= landed && cat.anim.act == Act.roll && cat.anim.rollDirection == -direction;
                    if (cat.cue == Act.roll) sounds++;
                }
                if (rolled && sounds == 1) passed++;
            }
            Check($"wheel after each tap lands and rolls once at {fps} fps", passed == 6, passed);
        }
        foreach (int fps in new[] { 30, 60, 144 })
        {
            // A menu can recenter the cursor before it lets go of the button.
            var f = Fresh();
            var button = new P2(500, 500);
            int hits = 0;
            bool dragged = false;
            for (int i = 0; i < fps; i++)
            {
                var m = At(940, 200);
                m.left = i < fps * .09;
                if (i == 0) { m.leftClicks = 1; m.pressedAt = button; }
                f.step(1.0 / fps, m);
                if (f.Contact is P2 p && p.x == button.x && p.y == button.y) hits++;
                dragged |= f.anim.act == Act.drag;
            }
            Check($"held press survives recentering at {fps} fps", hits >= 2 && !dragged);

            // Rapid presses should not keep resetting the lift before a paw ever lands.
            f = Fresh();
            bool first = false, second = false;
            for (int i = 0; i < fps; i++)
            {
                var m = At(i < fps / 10 ? 500 : 520, 500);
                if (i == 0) m.leftClicks = 1;
                if (i == fps / 10) m.rightClicks = 1;
                f.step(1.0 / fps, m);
                if (f.Contact is P2 p)
                {
                    first |= f.anim.act == Act.leftPaw && p.x == 500;
                    second |= first && f.anim.act == Act.rightPaw && p.x == 520;
                }
            }
            Check($"both quick menu presses land in order at {fps} fps", first && second);

            // The first click is still a run away when a second button is pressed.
            f = Fresh();
            first = second = false;
            for (int i = 0; i < fps * 2; i++)
            {
                var m = At(i < fps / 10 ? 850 : 705, 515);
                if (i == 0) m.leftClicks = 1;
                if (i == fps / 10) m.rightClicks = 1;
                f.step(1.0 / fps, m);
                if (f.Contact is P2 p)
                {
                    first |= f.anim.act == Act.leftPaw && p.x == 850;
                    second |= first && f.anim.act == Act.rightPaw && p.x == 705;
                }
            }
            Check($"next menu press waits for the approach at {fps} fps", first && second);

            // Alternate between an item and its refund button as the pointer
            // moves on before the current paw has finished its swing.
            f = Fresh(); f.size = 0.92;
            int clicks = 0, impacts = 0;
            bool precise = true;
            var previous = new P2(500, 500);
            for (int i = 0; i < fps * 5; i++)
            {
                double timeToPress = clicks * 0.23 - (double)i / fps;
                var goal = clicks % 2 == 0 ? new P2(500, 500) : new P2(594, 546);
                double move = Math.Max(0, Math.Min(1, (0.15 - timeToPress) / 0.12));
                var m = At(previous.x + (goal.x - previous.x) * move, previous.y + (goal.y - previous.y) * move);
                if (timeToPress <= 0 && clicks < 16) { m.leftClicks = 1; clicks++; previous = goal; }
                m.left = clicks > 0 && (double)i / fps - (clicks-1) * 0.23 < 0.055;
                bool landed = f.Contact.HasValue;
                f.step(1.0 / fps, m);
                if (!landed && f.Contact is P2 contact)
                {
                    precise &= impacts % 2 == 0 ? contact.x == 500 && contact.y == 500 : contact.x == 594 && contact.y == 546;
                    impacts++;
                }
                precise &= f.anim.act != Act.purr;
            }
            Check($"item and refund taps in order at {fps} fps", impacts == 16 && precise, impacts);
        }
        foreach (var action in new[] { Act.leftPaw, Act.rightPaw, Act.bothPaws })
        foreach (int fps in new[] { 30, 60, 144 })
        {
            // The pause menu unlocks the pointer. A quick click and a move
            // elsewhere can both happen before the first visible frame.
            var f = Fresh(); f.jump(new P2(960, -540));
            double dt = 1.0 / fps, miss = 1000;
            for (int i = 0; i < fps*5; i++)
                f.step(dt, new MouseSample { p = new P2(960,-540), leftClicks = 1 }, new P2(1920, -1080));
            var goal = new P2(810,-470);
            int hits = 0; bool visible = true;
            for (int i = 0; i < fps*2; i++)
            {
                var m = At(1010, -540);
                if (i == 0)
                {
                    m.pressedAt = goal;
                    if (action == Act.leftPaw) m.leftClicks = 1;
                    if (action == Act.rightPaw) m.rightClicks = 1;
                    if (action == Act.bothPaws) m.otherClicks = 1;
                }
                f.step(dt, m);
                if (f.anim.act != action || !f.Contact.HasValue) continue;
                visible &= M.sin(f.anim.heading) < -0.25 && Math.Abs(M.cos(f.anim.heading)) > 0.45;
                var paw = Still.Frame(f.anim, Style.Builtins[0]).paw;
                double error = M.hypot(f.pos.x + f.size*(paw.x - Rig.OriginX) - goal.x, f.pos.y + f.size*(paw.y - Rig.OriginY) - goal.y);
                miss = hits++ == 0 ? error : Math.Max(miss, error);
            }
            Check($"pause menu {action} returns to the press at {fps} fps", hits > 1 && miss < .01, miss);
            Check($"pause menu {action} shows the front paw at {fps} fps", visible && hits > 0);
        }
        foreach (double size in new[] { 0.36, 0.72, 1.0, 1.5 })
        foreach (var action in new[] { Act.leftPaw, Act.rightPaw, Act.bothPaws })
        {
            var cat = Fresh(); cat.size = size;
            Go(1, cat, (t, i) => At(500, 500));
            var quiet = Still.Frame(cat.anim, Style.Builtins[0]).paw;
            double gap = M.hypot(cat.pos.x + size * (quiet.x - Rig.OriginX) - 500, cat.pos.y + size * (quiet.y - Rig.OriginY) - 500);
            Check($"paw leaves room at {size}", gap > 20 * size);
            int hits = 0; double miss = 0;
            for (int i = 0; i < 40; i++)
            {
                var m = At(i == 0 ? 500 : 525, 500);
                if (i == 0)
                {
                    if (action == Act.leftPaw) m.leftClicks++;
                    if (action == Act.rightPaw) m.rightClicks++;
                    if (action == Act.bothPaws) m.otherClicks++;
                }
                cat.step(1 / 60.0, m);
                if (cat.anim.act != action || !cat.Contact.HasValue) continue;
                var pad = Still.Frame(cat.anim, Style.Builtins[0]).paw;
                miss = Math.Max(miss, M.hypot(cat.pos.x + size * (pad.x - Rig.OriginX) - 500, cat.pos.y + size * (pad.y - Rig.OriginY) - 500));
                hits++;
            }
            Check($"{action} lands at the mouse-down point at {size}", hits >= 4 && miss < 0.01, miss);
        }
        var wanderer = Fresh(); var start = wanderer.pos;
        var idle = Go(8.3, wanderer, (t, i) => At(500, 500));
        Check("scoots away quietly", wanderer.Roaming && idle.Contains(Act.scoot) && Math.Abs(wanderer.pos.x - start.x) > 40 && wanderer.cue == null);
        wanderer.step(1 / 60.0, At(501, 500));
        Check("motion interrupts scooting", !wanderer.Roaming && wanderer.anim.act != Act.scoot);
        wanderer.allowRoam = false;
        Check("can stay beside the pointer", !Go(13, wanderer, (t, i) => At(501, 500)).Contains(Act.scoot));
    }

    static void PowersTest()
    {
        var old = Style.Builtins[0].ToJson(); old.Remove("hero");
        Check("normal styles keep their appearance", Style.FromJson(old).hero == Power.none);
        var heroes = Style.Builtins.Where(s => s.hero != Power.none).ToArray();
        Check("one preset per power", heroes.Select(s => s.hero).Distinct().Count() == 6);
        var trail = new Powers();
        foreach (var s in heroes)
        {
            Check(s.id + " saves power and costume", Style.FromJson(s.ToJson()).Key == s.Key);
            var feet = new P2(-560, 210);
            for (int i = 0; i < 120; i++)
            {
                feet.x += 6; trail.Step(1.0/60, s, Act.run, feet, .72);
            }
            var r = trail.Bounds();
            Check(s.id + " leaves a bounded trail", trail.Count > 5 && trail.Count <= 144 &&
                r.Left < feet.x-65 && r.Width < 600, r);
            for (int i = 0; i < 80; i++) trail.Step(1.0/60, s, Act.sit, feet, .72);
            Check(s.id + " fades after running", trail.Count == 0);
            trail.Step(1.0/60, s, Act.leftPaw, feet, .72, feet);
            Check(s.id + " spark at the paw", trail.Count > 3 && trail.Bounds().Contains((int)feet.x, (int)feet.y));
            for (int i = 0; i < 80; i++) trail.Step(1.0/60, s, Act.leftPaw, feet, .72, feet);
            Check(s.id + " never repeats while held", trail.Count == 0);
            trail.Step(.04, s, Act.run, new P2(220, 210), .72);
            trail.Step(.04, Style.Builtins[0], Act.run, feet, .72);
            Check(s.id + " clears on a style switch", trail.Count == 0);
        }
    }

    static void UpdatesTest()
    {
        byte[] Archive(string name)
        {
            using (var buffer = new MemoryStream())
            {
                using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
                using (var exe = zip.CreateEntry(name).Open()) exe.WriteByte(42);
                return buffer.ToArray();
            }
        }
        var current = new Version(1, 6, 3, 0);
        int downloads = 0;
        ReleaseFeed Read(string tag, bool preview = false, bool draft = false, bool corrupt = false,
                         string entry = "Cat Cursor.exe", string repo = "l-limon-l/cat-cursor")
        {
            var zip = Archive(entry);
            string digest;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(zip)).Replace("-", "");
            if (corrupt) zip[0] ^= 1;
            var name = "Cat-Cursor-Windows.zip";
            string url = $"https://github.com/{repo}/releases/download/{tag}/{name}";
            var asset = new { name, browser_download_url = url, size = zip.Length, digest };
            var json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
                new { tag_name = tag, prerelease = preview, draft, assets = new[] { asset } });
            return ReleaseFeed.Check(current, (address, limit) =>
            {
                if (address.EndsWith("/latest")) return Encoding.UTF8.GetBytes(json);
                downloads++; return zip;
            });
        }
        bool Rejected(Func<ReleaseFeed> check)
        {
            try { check(); return false; }
            catch (InvalidDataException) { return true; }
        }
        Check("no download for old, same, draft or preview releases",
            Read("v1.6") == null && Read("v1.6.3") == null && Read("v2.0", draft:true) == null &&
            Read("v2.0", preview:true) == null && Read("v2.0-beta") == null && downloads == 0);
        Check("only our release asset is downloaded", Rejected(() => Read("v1.7", repo:"other/project")) && downloads == 0);
        Check("rejects a damaged package", Rejected(() => Read("v1.7", corrupt:true)));
        Check("rejects unexpected archive paths", Rejected(() => Read("v1.7", entry:"elsewhere/Cat Cursor.exe")));
        var next = Read("v1.7");
        Check("reads a verified newer Windows package", next.Version == new Version(1,7,0,0) && next.Exe.SequenceEqual(new byte[] {42}));
    }

    public static bool Logic(string path)
    {
        FullScreenTest(); MotionTest(); FollowTest(); TrickTest(); TypingTest(); EdgeTest(); MenuInputTest(); PointerTest(); PowersTest(); UpdatesTest();
        var f = Fresh(); Check("settles to idle", f.anim.act == Act.idle, f.anim.act);
        Check("rests near the pointer with a gap", f.gap > 32 && f.gap < 45, f.gap);
        foreach (var (n, x, y) in new[] { ("right", 900.0, 500.0), ("left", 100, 500), ("up", 500, 900), ("down", 500, 100) }) { f = Fresh(); var r = Go(0.6, f, (t, i) => At(x, y)); Check("runs " + n, r.Contains(Act.run)); Check("catches up " + n, M.hypot(f.pos.x - x, f.pos.y - y) < 45, f.gap); }
        foreach (var (n, a) in new[] { ("right", 0f), ("left", M.PI), ("up", M.PI / 2), ("down", -M.PI / 2) }) foreach (var v in new[] { 60.0, 150, 400 })
            { f = Fresh(); Go(1, f, (t, i) => At(500 + Math.Cos(a) * v * t, 500 + Math.Sin(a) * v * t)); Check($"faces {n} when going {n} at {v}", M.abs(M.wrapAngle(f.anim.heading - a)) < 0.3f, f.anim.heading); }
        f = Fresh(); var start = f.pos; f.step(0.008, At(2200, 500));
        double first = f.pos.x - start.x;
        f.step(0.008, At(2200, 500));
        Check("accelerates over consecutive frames", first > 0 && first < 1 && f.pos.x - start.x > 2 * first);
        f = Fresh(); var key = At(500, 500); key.typed = true;
        key.WatchBeside(new P2(10, 990), new P2(0, 0), new P2(1500, 1000), f.size);
        Check("watches below a top-left caret", key.watch.Value.x > 10 && key.watch.Value.y < 900);
        key.WatchBeside(new P2(900, 500), new P2(0, 0), new P2(1500, 1000), f.size);
        var watch = Go(1, f, (t, i) => { var k = key; k.typed = i % 10 == 0; return k; });
        Check("runs to the text and watches silently", key.faceRight && watch.Contains(Act.run) && f.anim.act == Act.typing && f.cue == null && f.gap < 3);
        f.step(1 / 60.0, At(503, 500)); Check("mouse takes priority over typing", !f.Watching && f.anim.act != Act.typing);
        foreach (int dir in new[] { -1, 1 })
        {
            f = Fresh(); float turn = 0, last = 0;
            for (int i = 0; i < 60; i++)
            {
                var wheel = At(500, 500); if (i == 0) wheel.scroll = dir * 6;
                f.step(1 / 60.0, wheel);
                turn += M.wrapAngle(f.anim.pose.rollY - last); last = f.anim.pose.rollY;
            }
            Check("single scroll lands after one turn " + dir, Math.Abs(turn + dir * 2 * M.PI) < 0.01 && f.anim.act == Act.idle, turn);
        }
        f = Fresh(); float worst = 0; Go(20, f, (t, i) =>
        {
            var m = At(500 + 380 * Math.Sin(t * 3.1) * Math.Cos(t * 1.7), 500 + 300 * Math.Sin(t * 2.3)); m.leftClicks = i % 47 == 0 ? 1 : 0; m.scroll = i % 200 < 30 ? 6 : 0;
            var p = f.anim.pose; worst = new[] { worst, p.head.Length, p.hip.Length, p.chest.Length, p.fl.Length }.Max(); if (float.IsNaN(worst)) worst = 999; return m;
        }); Check("body holds together", worst < 95, worst);
        f = Fresh(); for (int i = 0; i < 40; i++) { var m = At(900, 500); m.leftClicks = 1; f.step(0.5, m); } Check("survives a slow computer", f.anim.pose.head.Length < 95);
        f = Fresh(); Check("slow move walks", Go(1, f, (t, i) => At(500 + 90 * t, 500)).Contains(Act.walk));
        MouseSample Still500(Action<int, Box> c, int i) { var b = new Box { m = At(500, 500) }; c(i, b); return b.m; }
        bool Does(double secs, Act a, Action<int, Box> c) { f = Fresh(); return Go(secs, f, (t, i) => Still500(c, i)).Contains(a); }
        Check("left click", Does(0.1, Act.leftPaw, (i, b) => b.m.leftClicks = i == 2 ? 1 : 0)); Check("right click", Does(0.1, Act.rightPaw, (i, b) => b.m.rightClicks = i == 2 ? 1 : 0)); Check("middle click", Does(0.1, Act.bothPaws, (i, b) => b.m.otherClicks = i == 2 ? 1 : 0));
        f = Fresh(); Check("drag", Go(0.5, f, (t, i) => { var m = At(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }).Contains(Act.drag));
        Go(1, f, (t, i) => At(550, 500)); Check("drag ends", f.anim.act == Act.idle, f.anim.act);
        Check("scroll rolls", Does(0.4, Act.roll, (i, b) => b.m.scroll = 4)); Go(1, f, (t, i) => At(500, 500)); Check("roll ends", f.anim.act == Act.idle, f.anim.act);
        Check("volume talks", Does(0.1, Act.meow, (i, b) => b.m.volume = i == 1 ? 0.5f : (float?)null)); Check("busy waits", Does(0.2, Act.loading, (i, b) => b.m.busy = true));
        f = Fresh(); var s = Go(1.6, f, (t, i) => At(500 + 35 * Math.Sin(t * 2 * Math.PI * 3), 500)); Check("gentle shake purrs", s.Contains(Act.purr) && !s.Contains(Act.fall));
        f = Fresh(); s = Go(1.6, f, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)); Check("hard shake falls", s.Contains(Act.fall) && !s.Contains(Act.purr));
        foreach (var (n, wide, fast, a) in new[] { ("spinning", 150.0, 4.0, Act.fall), ("purring", 35.0, 3.0, Act.purr) })
        {
            f = Fresh(); for (int i = 0; i < 200 && f.anim.act != a; i++) f.step(1 / 60.0, At(500 + wide * Math.Sin(i / 60.0 * 2 * Math.PI * fast), 500));
            int stalls = 0, busy = 0; double far = 0; for (int i = 0; i < 100; i++) { double q = i / 60.0 * 2.2; var p = f.pos; f.step(1 / 60.0, At(500 + 400 * Math.Sin(q), 900 - 400 * Math.Cos(q))); if (f.anim.act == a) busy++; if (i > 30) { far = Math.Max(far, f.gap); if (M.hypot(f.pos.x - p.x, f.pos.y - p.y) < 2) stalls++; } }
            Check("glides along while " + n, stalls == 0 && busy == 100 && far < 260, $"{stalls} stalls, {busy} frames, {far:0} away");
        }
        f = Fresh(); s = Go(60, f, (t, i) => At(500, 500)); Check("sits, then sleeps", s.Contains(Act.sit) && f.anim.act == Act.sleep); Check("wakes", Go(0.3, f, (t, i) => At(530, 500)).Contains(Act.wake));
        f = Fresh(); f.allowSleep = false; Check("no nap when off", !Go(60, f, (t, i) => At(500, 500)).Contains(Act.sleep));
        Follower Left(Plaything toy) { var q = Fresh(); q.toy = toy; return q; }
        f = Left(Plaything.yarn); Check("does not play too soon", !Go(8, f, (t, i) => At(500, 500)).Contains(Act.play)); s = Go(40, f, (t, i) => At(500, 500));
        Check("plays when left alone, with breaks", s.Contains(Act.play) && s.Contains(Act.sit) && !s.Contains(Act.sleep)); Go(40, f, (t, i) => At(500, 500)); Check("sleeps after playing", f.anim.act == Act.sleep);
        f = Left(Plaything.fish); Check("plays nothing while you type", !Go(60, f, (t, i) => { var m = At(500, 500); m.typed = i % 60 == 0; return m; }).Contains(Act.play));
        foreach (var toy in Toys.Real)
        {
            f = Left(toy); Go(18, f, (t, i) => At(500, 500)); Check("plays with " + toy, f.anim.act == Act.play && f.anim.toy == toy && f.anim.toyShow > 0.95f);
            float jump = 0, body = 0; var old = toy.At(0).p; for (int i = 1; i < 3000; i++) { var here = toy.At(i / 120f).p; jump = Math.Max(jump, (here - old).Length); old = here; }
            var a = new Animator { toys = toy }; a.play(Act.play); for (int i = 0; i < 1500; i++) { a.step(1 / 60f); body = new[] { body, a.pose.head.Length, a.pose.fl.Length, a.pose.hl.Length }.Max(); }
            Check(toy + " moves smoothly", jump < 5 && body < 95, jump + " " + body);
            Go(0.1, f, (t, i) => At(560, 500)); Check("drops the " + toy + " when the mouse moves", f.anim.act != Act.play); Go(0.4, f, (t, i) => At(560, 500)); Check("and it is gone", f.anim.toyShow < 0.02f);
        }
        f = Left(Plaything.none); Check("no toy, no play", !Go(39, f, (t, i) => At(500, 500)).Contains(Act.play)); f = Left(Plaything.any); Go(18, f, (t, i) => At(500, 500)); Check("surprise picks a real toy", Toys.Real.Contains(f.anim.toy) && f.anim.act == Act.play);
        Check("one sound per click", Cues(1, (t, i) => Still500((n, b) => b.m.leftClicks = n == 2 ? 1 : 0, i)).SequenceEqual(new[] { Act.leftPaw })); Check("one sound per scroll", Cues(1, (t, i) => Still500((n, b) => b.m.scroll = 4, i)).SequenceEqual(new[] { Act.roll }));
        Check("one sound per volume change", Cues(1, (t, i) => Still500((n, b) => b.m.volume = n == 1 ? 0.5f : (float?)null, i)).SequenceEqual(new[] { Act.meow }));
        Check("hard shake sounds once", Cues(1.6, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)).SequenceEqual(new[] { Act.fall })); Check("moving and resting are silent", Cues(60, (t, i) => At(500 + Math.Min(400, 300 * t), 500)).Count == 0);
        var broken = Sounds.Broken(); Check("every sound is there", broken.Length == 0, string.Join(" ", broken));
        f = Fresh(); Go(0.6, f, (t, i) => At(900, 500)); Go(1.5, f, (t, i) => At(900, 500)); Check("turns back to face you", M.abs(M.wrapAngle(f.anim.heading + 0.8f)) < 0.1f, f.anim.heading);
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); int lost = 0;
        for (int i = 0; i < 200; i++) { var r = Style.Surprise(); if (Style.FromJson(js.Deserialize<Dictionary<string, object>>(js.Serialize(r.ToJson()))).Key != r.Key) lost++; } Check("styles survive saving", lost == 0, lost);
        var imported = Style.FromJson(js.Deserialize<Dictionary<string, object>>("{\"id\":\"X\",\"name\":\"Imported\",\"animal\":\"fox\",\"pattern\":2,\"accessory\":\"bow\",\"fluff\":2.4000000953674316,\"nose\":true,\"emoji\":\"\U0001F438\"}")); Check("reads a saved style with a numeric pattern", imported.animal == Animal.fox && imported.pattern == Pattern.tuxedo && imported.accessory == Accessory.bow && imported.nose);
        var a1 = new Model(); a1.set.marker = CursorMark.paw; a1.set.watchTyping = false; a1.set.sounds = false; a1.set.soundVolume = 0.3; a1.Select("marmalade"); a1.Edit(x => x.fur = "3366FF"); a1.Edit(x => x.name = "Blue"); Check("editing a built-in makes one copy", a1.custom.Count == 1 && a1.Current.name == "Blue" && Style.Builtins[1].fur == "F08C2E");
        a1.set.cornerIdle = true; a1.set.cornerCapture = false;
        a1.Save(); var b1 = new Model(); Check("corner preferences survive a restart", b1.set.cornerIdle && !b1.set.cornerCapture);
        Check("pointer and typing settings survive a restart", b1.set.marker == CursorMark.paw && !b1.set.watchTyping); Check("settings and styles survive a restart", b1.custom.Count == 1 && b1.Current.Key == a1.Current.Key && !b1.set.sounds && b1.set.soundVolume == 0.3); b1.Remove(b1.Current); Check("delete falls back to Midnight", b1.custom.Count == 0 && b1.Current.id == "midnight"); b1.Save();
        var en = Lang.English.texts; var ids = Lang.All.Where(l => l.file == null).Select(l => l.id).ToArray(); Check("ships six languages", new[] { "en", "zh-Hans", "fr", "ja", "es", "ru" }.All(ids.Contains), string.Join(" ", ids));
        foreach (var l in Lang.All.Where(l => l.file == null && l.id != "en")) { var gone = en.Keys.Where(k => Language.Base(k) == k && !l.texts.ContainsKey(k)).ToArray(); Check(l.code + " is complete", gone.Length == 0, string.Join(" ", gone)); }
        var need = Enum.GetNames(typeof(Act)).Select(x => "move." + x).Concat(Enum.GetNames(typeof(CursorMark)).Select(x => "marker." + x)).Concat(Enum.GetNames(typeof(Plaything)).Select(x => "toy." + x)).Concat(Enum.GetNames(typeof(Animal)).Select(x => "animal." + x)).Concat(Enum.GetNames(typeof(Pattern)).Select(x => "pattern." + x)).Concat(Enum.GetNames(typeof(Accessory)).Select(x => "wear." + x)).Concat(Style.Builtins.Select(x => "style." + x.id)).Where(k => !en.ContainsKey(k)).ToArray(); Check("every move and style has a text", need.Length == 0, string.Join(" ", need));
        Lang.Use("en"); Check("English stays as it was", Style.Builtins.All(x => x.Title == x.name && x.Says == x.word) && Lang.L("menu.off") == "Turn off" && Lang.L("cursor.login") == "Open when I sign in");
        string Finds(params string[] w) => Lang.Match(w)?.id;
        Lang.Use("ru");
        Check("Russian follows Windows and translates the tray, settings and updates",
              Finds("ru-RU") == "ru" && Finds("ru_KZ") == "ru" && Lang.Now.name == "Русский" &&
              Lang.L("marker.dot") == "Точка" && Lang.L("menu.updates") == "Обновления" &&
              Lang.L("updates.install", "version", "2.0") == "Перезапустить и установить 2.0");
        Check("follows the computer", Finds("fr-CA") == "fr" && Finds("zh-CN") == "zh-Hans" && Finds("es-MX") == "es" && Finds("ja") == "ja" && Finds("xx", "ja-JP") == "ja" && Finds("en-GB", "fr") == "en" && Finds("") == null); Check("Traditional Chinese readers don't get Simplified", Finds("zh-Hant-TW") == null && Finds("zh-HK") == null);
        Lang.Use("fr"); var own = Style.Builtins[8].Copy(); string was = own.Title; own.id = "X"; own.word = "Hello"; Check("built-in styles are translated, own names and words are not", was == "Ours" && own.Title == "Bear" && own.Says == "Hello" && Style.Builtins[8].Says == "GROAR !");
        Check("a copy of a copy keeps its name", Model.CopyName("Ours") == "Ours à moi" && Model.CopyName("Ours à moi") == "Ours à moi"); Check("fills in words", Lang.L("delete.ask", "name", "{name} $1") == "Supprimer « {name} $1 » ?");
        Language Read(string t) { try { return new Language(t, "t", null, en); } catch (Language.Problem) { return null; } }
        var bits = Read("{\"language\":\"Test\",\"code\":\"xx\",\"texts\":{\"tab.style\":\"Look\",\"delete.ask\":\"Gone?\",\"nonsense\":\"x\",\"tab.cursor\":5,\"edit.nose\":\" \"}}"); Check("keeps only the good lines of a file", bits != null && bits.texts.Count == 1 && bits.texts["tab.style"] == "Look");
        Check("refuses broken files", Read("{") == null && Read("[]") == null && Read("{\"texts\":{\"tab.style\":\"x\"}}") == null && Read("{\"language\":\"A\",\"texts\":{}}") == null); Check("the file to translate opens again", Read(Lang.Template())?.texts.Count == en.Count && Lang.Template().Contains("My language"));
        string mineFile = Path.Combine(Store.Folder, "in.txt"); File.WriteAllText(mineFile, "{\"language\":\"Nederlands\",\"code\":\"nl\",\"author\":\"../../An na\",\"texts\":{\"tab.style\":\"Stijl\"}}"); var nl = Lang.Add(mineFile); int had = Lang.All.Count; Lang.Add(mineFile);
        b1.Speak(nl.id); Check("somebody's own language works", Lang.L("tab.style") == "Stijl" && Lang.L("tab.cursor") == "Cursor" && Finds("nl-BE") == nl.id, nl.id); Check("its file stays in its folder", Path.GetFullPath(Path.GetDirectoryName(nl.file)) == Path.GetFullPath(Lang.Folder)); Check("adding it again replaces it", Lang.All.Count == had);
        b1.Save(); Lang.Use("en"); var again = new Model(); Check("the language is remembered", again.set.language == nl.id && Lang.Now.id == nl.id); Lang.Remove(nl); again.Speak(""); Check("a language can be removed", Lang.All.Count == had - 1 && Lang.Now.file == null); again.Speak("en"); again.Save();
        b1.AtLogin = true; bool on = b1.AtLogin; b1.AtLogin = false; Check("opens at sign-in, and can be turned off", on && !b1.AtLogin);
        File.WriteAllText(path, log.ToString()); return ok;
    }
    sealed class Box { public MouseSample m; }

    static void Shot(string path) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var i = new Bitmap(b.Width, b.Height)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size); i.Save(path, ImageFormat.Png); } }

    // Deterministic sequence rendered by the same Direct3D path as the live overlay.
    // Capturing the small layer and its position keeps the test artifact compact.
    static void MotionFrames(string dir)
    {
        dir = Directory.CreateDirectory(Path.Combine(dir, "motion")).FullName;
        var screen = new DisplayArea(new Rectangle(0, 0, 960, 420));
        var style = Style.Builtins[0].Copy(); style.accessory = Accessory.santa;
        var f = new Follower(); f.jump(new P2(100, -255));
        using (var pos = new StreamWriter(Path.Combine(dir, "position.csv")))
        using (var layer = new Surface(241, 221))
        for (int i = 0; i < 510; i++)
        {
            double t = i / 60.0;
            var m = At(125 + Math.Min(220, t * 145), -255);
            if (t >= 1.6) m.p = new P2(920, -255 + Math.Min(253, (t - 1.6) * 430));
            if (t >= 2.65) m.p = new P2(1, -375);
            if (t >= 3.9) m.p = new P2(490, -250);
            // Follow 24 characters at ten per second, then settle above the line.
            if (i >= 273 && i < 273 + 24 * 6 && (i - 273) % 6 == 0)
            {
                m.typed = true;
                m.WatchBeside(new P2(408 + (i - 273) * 2, -296), new P2(0, -420), new P2(960, 0), f.size);
            }
            f.step(1.0 / 60, m);
            var frame = Still.Frame(f.anim, style);
            var p = screen.Fit(new P2(f.pos.x, -f.pos.y), 1, frame, false);
            double x0 = p.x - Rig.OriginX, y0 = p.y + Rig.OriginY;
            int x = (int)Math.Floor(x0), bottom = (int)Math.Ceiling(y0);
            Still.Live(layer, f.anim, style, 1, (float)(x - x0), (float)(y0 - bottom), frame: frame);
            layer.bmp.Save(Path.Combine(dir, $"{i:000}.png"), ImageFormat.Png);
            pos.WriteLine($"{i},{x},{bottom - layer.h},{(int)m.p.x},{(int)-m.p.y},{f.anim.act}");
        }
    }

    /// Puts the real overlay on the real screen, first with a scripted pointer, then with simulated mouse input.
    public static bool Screen(string dir)
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen.Bounds; double cx = area.Width / 2.0, cy = -area.Height / 2.0; var seen = new HashSet<Act>(); int n = 0, frames = 0; double next = 0; var end = new ManualResetEvent(false);
        var model = new Model(); model.set.sounds = false; model.Select("marmalade");
        var o = new Overlay(model) { done = () => end.Set() };
        o.script = t =>
        {
            var m = At(cx, cy);
            if (t < 1.5) m.p = new P2(cx + 300 * Math.Cos(t * 3), cy + 160 * Math.Sin(t * 3));
            else if (t < 3) m.leftClicks = t > 2.2 && !seen.Contains(Act.leftPaw) ? 1 : 0;
            else if (t < 4) m.scroll = 5;
            else if (t < 5.5) m.volume = t > 4.4 && !seen.Contains(Act.meow) ? 0.8f : (float?)null;
            else if (t < 7) m.p = new P2(cx + 160 * Math.Sin(t * 25), cy);
            else if (t > 10) return null;
            return m;
        };
        o.watch = (t, s, f) => { frames++; seen.Add(f.anim.act); if (t > next) { next = t + 0.5; s.bmp.Save(Path.Combine(dir, $"frame{++n:00}.png"), ImageFormat.Png); } };
        var w = System.Diagnostics.Stopwatch.StartNew(); o.Start(); Thread.Sleep(4800); Shot(Path.Combine(dir, "screen.png")); end.WaitOne(20000); double secs = w.Elapsed.TotalSeconds; o.Stop();
        Check("the cat runs on screen", o.failed == null && frames > 50, $"{frames} frames in {secs:0.0} s, software drawing: {Renderer.Shared.Software} {o.failed}");
        foreach (var a in new[] { Act.run, Act.leftPaw, Act.roll, Act.meow, Act.fall }) Check("shows " + a, seen.Contains(a));

        // Real input, sent through Windows itself
        var roles = (PointerRole[])Enum.GetValues(typeof(PointerRole));
        var original = roles.ToDictionary(role => role, role => SystemPointer.Fingerprint(role));
        long arrow = original[PointerRole.Arrow]; seen.Clear(); o = new Overlay(model);
        var typing = new List<Act>();
        o.watch = (t, s, f) => { lock (seen) { seen.Add(f.anim.act); if (f.Watching) typing.Add(f.anim.act); } };
        void Send(int x, int y, int data, int flags) => Native.SendInput(1, new[] { new Native.MOUSEINPUT { dx = x, dy = y, data = data, flags = flags } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
        void Move(double x, double y) => Send((int)(x * 65535), (int)(y * 65535), 0, 0x8001);
        // Headless desktops may start with the system pointer hidden until the first mouse input.
        Move(0.3, 0.5); Thread.Sleep(200);
        var cursor = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) };
        Check("the mouse has a visible system pointer", Native.GetCursorInfo(ref cursor) && !FullScreen.Hidden(cursor), cursor.flags);
        o.Start(); Thread.Sleep(1500); long dot = SystemPointer.Fingerprint(); Check("the arrow turns into a dot", dot != arrow);
        bool NativePointers() => roles.Where(role => role != PointerRole.Arrow && role != PointerRole.Starting)
                                      .All(role => SystemPointer.Fingerprint(role) == original[role]);
        Check("arrow and starting share one dot, specialized pointers stay native",
              SystemPointer.Fingerprint(PointerRole.Starting) == dot && NativePointers());
        Check("no need to reapply an unchanged theme", !SystemPointer.NeedsRefresh);
        bool Saw(Act a) { lock (seen) return seen.Contains(a); }
        for (int i = 0; i < 40; i++) { Move(0.3 + i * 0.01, 0.5); Thread.Sleep(15); } Thread.Sleep(900); Native.GetCursorPos(out var at); Check("simulated mouse moves the pointer", Math.Abs(at.x - 0.69 * area.Width) < 5, at.x); Check("follows the real pointer", Saw(Act.run) || Saw(Act.walk)); double S = Native.Scale(at);
        Check("stands at the real pointer", M.hypot(o.follower.pos.x - at.x / S, o.follower.pos.y + at.y / S) < 45, $"{o.follower.pos.x:0},{o.follower.pos.y:0} pointer {at.x},{at.y}"); Shot(Path.Combine(dir, "live.png"));
        Send(0, 0, 0, 0x8); Send(0, 0, 0, 0x10); Thread.Sleep(600); Check("hears a right click", Saw(Act.rightPaw));
        for (int i = 0; i < 6; i++) { Send(0, 0, -120, 0x800); Thread.Sleep(60); } Thread.Sleep(300); Check("hears scrolling", Saw(Act.roll));
        o.ToggleYarn(); Thread.Sleep(500); Check("throws the yarn", o.HasYarn && o.failed == null); Shot(Path.Combine(dir, "yarn.png")); o.ToggleYarn(); Thread.Sleep(300); Check("puts the yarn away", !o.HasYarn);
        model.set.hidePointer = false; Thread.Sleep(500); Check("shows the arrow when asked", SystemPointer.Fingerprint() == arrow); model.set.hidePointer = true; Thread.Sleep(500);
        // Typing keeps the overlay visible. Do not infer keystrokes from clicks in an administrator program.
        void Key() { foreach (int up in new[] { 0, 2 }) Native.SendInput(1, new[] { new Native.MOUSEINPUT { type = (IntPtr)1, dx = 0x10, dy = up } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT))); }
        bool Soon(Func<bool> f) => SpinWait.SpinUntil(() => { Thread.Sleep(30); return f(); }, 3000);
        Check("asks Windows what it may hear", Reach.Now() == Hearing.all, Reach.Now());
        using (var form = new System.Windows.Forms.Form { Width = 540, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen })
        using (var button = new System.Windows.Forms.Button())
        using (var field = new System.Windows.Forms.TextBox { Top = 45, Width = 440 })
        {
            form.Controls.Add(button); form.Controls.Add(field); form.Show(); form.Activate();
            void Pump(int ms)
            {
                var until = DateTime.UtcNow.AddMilliseconds(ms);
                while (DateTime.UtcNow < until) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(10); }
            }
            button.Focus(); Pump(500); lock (seen) seen.Clear();
            Key(); Pump(950); Check("no typing on a button", button.Focused && !Saw(Act.typing));
            field.ReadOnly = true; field.Focus(); Pump(300);
            Key(); Pump(650); Check("no typing in a read-only field", field.Focused && !Saw(Act.typing));
            field.ReadOnly = false; field.Focus(); Pump(300);
            System.Windows.Forms.SendKeys.SendWait("abc"); Pump(1200);
            Check("the cat watches a writable field", field.Text == "abc" && Saw(Act.typing));
            Check("typing keeps the marker visible", SystemPointer.Fingerprint() == dot);
            var seat = o.follower.pos;
            var gaze = o.follower.anim.typingLook;
            var corner = field.PointToScreen(Point.Empty);
            Check("sits just above the left corner of the Windows text field",
                Math.Abs(seat.x*S - corner.X) < 50*S && -seat.y*S < corner.Y - 10*S && -seat.y*S > corner.Y - 68*S);
            lock (seen) typing.Clear();
            for (int i = 0; i < 24; i++) { System.Windows.Forms.SendKeys.SendWait("m"); Pump(100); }
            Pump(950);
            lock (seen)
            {
                int starts = 0; var prior = Act.typing;
                foreach (var act in typing) { if (prior == Act.typing && act != prior) starts++; prior = act; }
                double travel = M.hypot(o.follower.pos.x - seat.x, o.follower.pos.y - seat.y);
                var look = o.follower.anim.typingLook - gaze;
                Check("the Windows caret moves the head and leaves the body seated", field.Text.Length == 27 &&
                      starts == 0 && prior == Act.typing && travel < 1 && look > 0.35,
                      $"starts {starts}, {travel:0.00} px, look {look:0.00}, final pose {prior}");
            }
        }
        var shapes = new HashSet<long> { dot };
        foreach (var marker in new[] { CursorMark.ring, CursorMark.cross, CursorMark.paw })
        {
            model.set.marker = marker;
            Check("switches the live marker to " + marker, Soon(() => { var id = SystemPointer.Fingerprint(); return id != arrow && shapes.Add(id); }));
            Check("specialized pointers stay native with " + marker, NativePointers());
        }
        model.set.marker = CursorMark.dot;
        o.hearing = () => Hearing.administrator; Thread.Sleep(350); Check("the dot is back in an administrator program", Soon(() => SystemPointer.Fingerprint() == dot));
        Key(); Thread.Sleep(700); Check("and stays there", SystemPointer.Fingerprint() == dot);
        o.hearing = () => Hearing.elsewhere; Check("the permission screen gets the normal arrow", Soon(() => SystemPointer.Fingerprint() == arrow));
        o.hearing = () => Hearing.all; Check("and the dot returns after it", Soon(() => SystemPointer.Fingerprint() == dot));
        o.Stop(); Check("gives the arrow back", SystemPointer.Fingerprint() == arrow); Check("no errors", o.failed == null, o.failed);
        Check("restores all cursor roles on exit", roles.All(role => SystemPointer.Fingerprint(role) == original[role]));
        if (ok) MotionFrames(dir);
        File.WriteAllText(Path.Combine(dir, "screen.txt"), log.ToString()); return ok;
    }

    /// If a test gets stuck, writes down what every step was doing instead of just timing out.
    static string step = "start";
    static void Watch(string file, int seconds)
    {
        var main = Thread.CurrentThread;
        new Thread(() =>
        {
            Thread.Sleep(seconds * 1000);
#pragma warning disable 618
            string where; try { main.Suspend(); where = new System.Diagnostics.StackTrace(main, false).ToString(); } catch (Exception e) { where = e.Message; } finally { try { main.Resume(); } catch (ThreadStateException) { } }
#pragma warning restore 618
            File.WriteAllText(file, log + "FAIL stuck at " + step + "\n" + where); Environment.Exit(4);
        }) { IsBackground = true }.Start();
    }

    public static bool StudioTest(string dir)
    {
        Directory.CreateDirectory(dir); Watch(Path.Combine(dir, "studio.txt"), 240);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; var model = new Model(); model.set.sounds = false; model.Select("tuxedo");
        var s = new Studio(model); s.Show(); Exception bad = null; app.DispatcherUnhandledException += (o, e) => { bad = e.Exception; e.Handled = true; };
        void Wait(double secs) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(secs) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        Wait(1.5); s.Snap(Path.Combine(dir, "studio-style.png")); Shot(Path.Combine(dir, "studio-screen.png")); int steps = 0;
        foreach (var now in s.ClickEverything()) { step = now; Wait(0.06); steps++; if (now == "cursor tab") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-cursor.png")); } if (now == "style Emoji") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-emoji.png")); } if (bad != null) { Check(now, false, bad); break; } }
        Check("every button works", bad == null, steps + " presses");
        foreach (var l in Lang.All)
        {
            step = "language " + l.id; model.Speak(l.id); var on = new[] { "bear", "fox", "marmalade", "santa", "midnight", "smoke" };
            foreach (var look in new[] { "yarn", "parts" })
            {
                s.Dress(look); for (int i = 0; i < 6; i++) { if (l.id != "en" && i != 5 && (look == "yarn") != (i % 2 == 0)) continue; model.Select(on[i]); s.OpenTab(i); Wait(0.2); s.Snap(Path.Combine(dir, l.id + "-" + look + "-" + i + ".png")); }
                Studio.Snap(s.Languages(), Path.Combine(dir, l.id + "-picker-" + look + ".png"));
            }
            s.Dress("yarn"); model.Select("frog"); s.OpenTab(0); Wait(0.2); s.Snap(Path.Combine(dir, l.id + "-emoji.png"));
            foreach (var id in new[] { "midnight", "bunny" }) using (var i = Still.Image(Style.Builtins.First(x => x.id == id), Act.meow, 0.5f)) i.Save(Path.Combine(dir, l.id + "-says-" + id + ".png"), ImageFormat.Png);
        }
        Check("switches languages while open", bad == null && model.custom.Count == 0, bad); step = "language menu"; var menu = s.Languages(); Check("the picker lists every language", Studio.Count(menu, "language") == Lang.All.Count + 1, Studio.Count(menu, "language")); s.OpenLanguages(true); Wait(0.3); Check("the picker opens", s.LanguagesOpen); Shot(Path.Combine(dir, "picker-screen.png")); s.OpenLanguages(false); Wait(0.3); Check("the picker closes", !s.LanguagesOpen && bad == null, bad); model.Speak("en");
        step = "powers"; model.Select("voltpaw"); s.OpenTab(3); Wait(1); s.Snap(Path.Combine(dir, "studio-power.png"));
        step = "own styles"; model.Select("fox"); model.Edit(x => x.fur = "3366FF"); model.Add(Style.Surprise()); Wait(0.6); s.Snap(Path.Combine(dir, "studio-own.png"));
        foreach (bool red in new[] { true, false }) { Model.Red = red; Still.AppIcon(Style.Builtins[1], 256).Save(Path.Combine(dir, red ? "icon-yarn.png" : "icon-parts.png")); }
        step = "every setting"; int pressed = 0; foreach (var look in new[] { "parts", "yarn" }) { s.Dress(look); for (int i = 0; i < 6; i++) { pressed += s.ClickForm(i); Wait(0.05); } } Check("every setting moves", pressed > 100 && bad == null, pressed + " " + bad); Check("the design is remembered", model.set.look == "yarn"); s.Snap(Path.Combine(dir, "studio-after.png")); Check("own styles appear", model.custom.Count == 2 && bad == null, bad);
        step = "closing"; s.Close(); Wait(0.2); Check("closes", bad == null, bad); File.WriteAllText(Path.Combine(dir, "studio.txt"), log.ToString()); return ok;
    }
}
