using System;
using System.Collections.Generic;
using System.Linq;
using static M;

struct P2 { public double x, y; public P2(double x, double y) { this.x = x; this.y = y; } }

/// One frame of mouse state. The live app reads it from Windows; the self-test feeds a script. y points up.
struct MouseSample
{
    public P2 p;
    public bool left, right, other;                     // currently held
    public int leftClicks, rightClicks, otherClicks;    // new presses since last frame
    public bool Pressed => leftClicks + rightClicks + otherClicks > 0;
    public P2? pressedAt;                // button-down point even if the pointer has already moved
    public double scroll;
    public float? volume;                               // set when the volume just changed
    public bool busy, small, typed;
    public P2? watch;     // safe place to sit beside the caret, in screen points
    public double otherWatchX;
    public bool faceRight, hasCaret;
    public int edgeFacing; // 1 leaves room on the left of the pointer, -1 on the right

    public void WatchBeside(P2 anchor, P2 lower, P2 upper, double k, bool caret = true)
    {
        hasCaret = caret;
        faceRight = anchor.x - lower.x > 110 * k;
        double offset = (faceRight ? -55 : 55) * k;
        double Seat(double x) => Math.Max(lower.x + 55 * k, Math.Min(upper.x - 55 * k, x));
        otherWatchX = Seat(anchor.x - offset);
        // A mouse fallback can be below the baseline, unlike the top of a real caret.
        double above = 32 * k + (caret ? 8 : 38);
        double y = upper.y - anchor.y > 88 * k + above ? anchor.y + above : anchor.y - 96 * k - 24;
        watch = new P2(Seat(anchor.x + offset), Math.Max(lower.y + 32 * k, Math.Min(upper.y - 85 * k, y)));
    }
}

/// Decides what the cat does and where it stands. Position is the cat's feet.
sealed class Follower
{
    public readonly Animator anim = new Animator();
    public P2 pos = new P2(400, 400);
    public double size = 1;             // points per rig unit
    public bool allowSleep = true, allowRoam = true;
    public bool Roaming { get; private set; }
    P2 roamFrom, tapSpot, nextSpot;
    int roamDir;
    Act? pendingTap, nextTap;
    double downSince;
    public P2? Contact { get; private set; }
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public Act? cue;                    // set for the one frame where a move with a sound begins
    P2? last, trail, downAt;            // trail: dragged behind the pointer like a leash, so the cat faces where it is going
    double velocity, scrollIdle = 9, dirX, runX, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging, resting;
    readonly List<(double at, double speed)> reversals = new List<(double, double)>();

    double speedLimit, watchUntil, scrollAmount;
    public const double WatchTime = 1.65;
    public bool Watching { get; private set; }
    public void StopWatching() { watchUntil = 0; Watching = false; }
    bool watchingCaret, watchRight;
    P2 watchSpot, watchPointer;
    int lineDirection;

    // Measure from the original point so slow mouse travel still cancels typing.
    public bool NearWatchPointer(P2 p) => Watching && hypot(p.x - watchPointer.x, p.y - watchPointer.y) <= 2;

    void Watch(MouseSample m, P2 focus)
    {
        bool start = clock >= watchUntil;
        // Some editors intermittently drop the caret while updating the line.
        // Don't substitute the (possibly distant) mouse between two real samples.
        if (start) watchPointer = m.p;
        if (start || m.hasCaret && (!watchingCaret || Math.Abs(focus.y - watchSpot.y) > 10 * size))
        {
            watchSpot = focus; watchingCaret = m.hasCaret;
            watchRight = m.faceRight;
            lineDirection = 0;
            anim.typingLook = 0;
        }
        else if (m.hasCaret)
        {
            // Keep the same side of the line when edits cross the left margin.
            if (watchRight != m.faceRight) focus.x = m.otherWatchX;
            double reach = Math.Max(48, 76 * size);
            double dx = focus.x - watchSpot.x;
            // Small edits only turn the head. Once walking, extend the same trip
            // with each new letter and ignore brief corrections in reverse.
            if (Math.Abs(dx) >= reach || dx * lineDirection > 0)
            {
                lineDirection = Math.Sign(dx);
                watchSpot.x = focus.x;
            }
            anim.typingLook = clamp((float)((focus.x - watchSpot.x) / reach), -1, 1);
        }
        watchUntil = clock + WatchTime;
        anim.KeyBeat();
    }

    readonly CornerRoutine routine = new CornerRoutine();

    public void step(double dt, MouseSample m, P2? corner = null)
    {
        // The foreground app owns the mouse. Ignore gameplay input while the cat is in its corner.
        if (resting != corner.HasValue)
        {
            resting = corner.HasValue; last = downAt = null; trail = pos; dragging = false; pendingTap = nextTap = null;
            reversals.Clear(); dirX = runX = idle = calm = watchUntil = 0; scrollIdle = 9;
            speedLimit = velocity = 0;
            routine.Reset();
            if (!resting) anim.play(Act.idle);
        }
        Act cornerAct = Act.idle;
        if (corner is P2 edge) m = new MouseSample { p = routine.Step(dt, edge, pos, size, allowSleep, toy != Plaything.none, out cornerAct) };
        bool arriving = resting && routine.Approaching;
        clock += dt; cooldown -= dt; cue = null;
        var from = last ?? m.p; last = m.p;
        double dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y), wasIdle = idle;
        bool motion = Watching ? !NearWatchPointer(m.p) : moved > 0.5;
        if (motion || m.Pressed || m.scroll != 0) idle = 0; else idle += dt;
        if (idle == 0 || m.left || m.right || m.other || m.volume != null) watchUntil = 0;
        else if (m.typed && m.watch is P2 focus) Watch(m, focus);
        bool watching = clock < watchUntil;
        Watching = watching;
        if (watching) m.p = watchSpot;
        if (idle < wasIdle) nextStretch = random(12, 17);
        if (idle == 0 || m.typed || m.left || m.right || m.other || m.busy || m.volume != null) { if (calm > 0) { playFrom = random(11, 14); playFor = random(14, 20); } calm = 0; } else calm += dt;
        shrink += ((m.small ? 0.62 : 1) - shrink) * (1 - Math.Exp(-12 * dt));
        double k = size * shrink; var act = anim.act;

        // A brief, interruptible outing stays near the real mouse. Never feed
        // this motion back into shake detection or the keyboard idle timer.
        double outing = calm - 7;
        bool roam = allowRoam && !resting && !watching && !m.small && outing >= 0 && outing < 4;
        if (roam)
        {
            if (!Roaming) { roamFrom = pos; roamDir = m.edgeFacing != 0 ? -m.edgeFacing : pos.x < m.p.x ? -1 : 1; }
            m.p = new P2(roamFrom.x + roamDir * 80 * k * Animator.ScootTravel(outing), roamFrom.y);
        }
        Roaming = roam;

        // A game may warp the cursor while the button is still down. Give
        // the paw time to land before turning a sustained hold into a drag.
        if (m.leftClicks > 0) { downAt = m.pressedAt ?? m.p; downSince = clock; dragging = false; }
        if (!m.left) { downAt = null; dragging = false; }
        else if (downAt is P2 d && clock - downSince >= 0.18 && hypot(m.p.x - d.x, m.p.y - d.y) > 6) dragging = true;

        bool tapping = act.IsTap();
        if (m.Pressed)
        {
            // Keep one follow-up while the paw is up. A burst cannot cancel
            // every impact or leave a long backlog after the user stops.
            nextSpot = m.pressedAt ?? m.p;
            nextTap = cue = m.leftClicks > 0 ? Act.leftPaw : m.rightClicks > 0 ? Act.rightPaw : Act.bothPaws;
        }
        if (dragging || resting || watching) pendingTap = nextTap = null;
        if (nextTap.HasValue && !pendingTap.HasValue && (!tapping || anim.t >= 0.18f))
        {
            pendingTap = nextTap; tapSpot = nextSpot; nextTap = null;
        }
        bool strike = !dragging && !resting && !watching && !roam && (pendingTap.HasValue || tapping && anim.t < 0.3f);
        if (strike) m.p = tapSpot;
        Contact = null;

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if (m.Pressed)
        {
            // Moving between two menu buttons isn't a request for petting.
            reversals.Clear(); runX = dirX = 0;
        }
        else if (!resting && dx != 0)
        {
            if (dx * dirX < 0)
            {
                if (Math.Abs(runX) > 450) reversals.Clear(); // crossing the display is not a shake
                else if (Math.Abs(runX) > 14 && clock - runStart < 0.6) reversals.Add((clock, Math.Abs(runX) / Math.Max(0.01, clock - runStart)));
                runX = 0; runStart = clock;
            }
            if (runX == 0) runStart = clock - dt;
            runX += dx; dirX = dx;
        }
        reversals.RemoveAll(r => clock - r.at > 1.3);
        Act? shake = null;
        if (reversals.Count >= 5 && cooldown <= 0 && !m.left) { shake = reversals.Average(r => r.speed) > 1100 ? Act.fall : Act.purr; reversals.Clear(); cooldown = 3; }

        // Keep the pointer clear, then close the gap only for a tap or drag.
        P2 to = new P2(m.p.x - pos.x, m.p.y - pos.y); double dist = hypot(to.x, to.y);
        var tail = trail ?? m.p; double px = m.p.x - tail.x, py = m.p.y - tail.y, leash = hypot(px, py), reachLeash = 12 * k;
        trail = leash > reachLeash
            ? new P2(m.p.x - px / leash * reachLeash, m.p.y - py / leash * reachLeash) : tail;
        // When chasing, the cat faces its own path, including the camera's foreshortening.
        // Only let the pointer steer directly once it's within a paw's reach.
        if (!watching || dist < 1.2 * k) lineDirection = 0;
        bool alongLine = lineDirection != 0;
        bool direct = resting || watching || roam;
        bool chasing = alongLine || dist > (direct ? 9 : 64) * k;
        if (roam) wanted = outing < 2.4 ? (roamDir > 0 ? -0.05f : -PI + 0.05f) : (roamDir > 0 ? -2.35f : -0.8f);
        else if (cornerAct == Act.scoot) wanted = -0.05f;
        else if (chasing) wanted = Rig.GroundHeading(to.x, to.y + (direct ? 0 : 1));
        else if (watching) wanted = watchRight ? -0.8f : -2.35f;
        else if (resting) wanted = Math.Abs(dx) > 0.01 ? (dx > 0 ? -0.1f : -PI + 0.1f) : -2.35f;
        else if (strike)
        {
            // Show the striking paw even after running up to a menu from below.
            // Keep the approach side throughout the swing.
            wanted = cos(wanted) < 0 ? -PI + 0.58f : -0.58f;
        }
        else
        {
            if (m.edgeFacing != 0 && idle > 0.12) wanted = m.edgeFacing > 0 ? -0.52f : -PI + 0.52f;
            else if (leash > reachLeash && moved > 0) wanted = Rig.GroundHeading(px, py);
            else if (idle > 0.35 && !m.left && act != Act.fall && act != Act.purr) wanted = cos(wanted) <= 0 ? -2.35f : -0.8f;
        }
        bool locked = !strike && !resting && !watching && (act == Act.fall || act == Act.purr) && !anim.finished;
        if (!locked)
        {
            float turn = wrapAngle(wanted - anim.heading);
            // Turn around through the front, so the face stays in view.
            if (!chasing && abs(turn) > 2.2f && sin(wanted) < 0.4f && sin(anim.heading + turn / 2) > 0.1f) turn -= turn > 0 ? 2 * PI : -2 * PI;
            float maxTurn = (float)dt * (arriving ? 6 : 18), now = clamp(turn * (float)(1 - Math.Exp(-23 * dt)), -maxTurn, maxTurn);
            anim.heading = wrapAngle(anim.heading + now);
            anim.turnRate += (now / (float)dt - anim.turnRate) * (float)(1 - Math.Exp(-20 * dt));
        }
        else anim.turnRate = 0;
        float reach = strike ? 38 : dragging ? 33 : 54;
        var g = Rig.ProjectGround(cos(anim.heading) * reach, sin(anim.heading) * reach);
        double ex = direct ? to.x : to.x - g.x * k, ey = direct ? to.y : to.y - (g.y * k - 1), err = hypot(ex, ey), speed = 0;
        gap = dist;
        // Busy spinning or purring: stay put, but glide along if the pointer leaves.
        double pullIn = locked ? Math.Max(0, 1 - 90 / Math.Max(err, 1)) : 1;
        // Accelerate into a run, cap long jumps, and brake before the paws reach the pointer.
        // Leaving the pointer is a deliberate trip. Ease in from rest even
        // if a game has just recentered a rapidly moving pointer.
        double remaining = err * pullIn, accel = arriving ? 590 : m.left ? 15000 : 6200;
        double top = arriving ? Math.Max(280, Math.Min(420, 485 * k)) : m.left ? 1900 : 1160;
        if (!direct && !locked)
        {
            // Catch long swipes in roughly the same time on a laptop and on
            // a 4K display. The extra speed fades before the final approach.
            accel = Math.Max(accel, Math.Min(accel + speedLimit * 40, Math.Min(105000, remaining * 52)));
            top = Math.Max(top, Math.Min(13500, remaining * 7));
        }
        double cruise = Math.Min(top, Math.Sqrt(2 * accel * remaining));
        if (chasing && !locked && err > 0)
        {
            // Brake through a reversal. Full speed sideways looks like sliding.
            double alignment = (ex * g.x + ey * g.y) / (err * hypot(g.x, g.y));
            cruise *= 0.09 + 0.91 * smooth((float)(alignment / 0.85));
            if (!direct && !strike && !dragging && alignment > 0.45)
            {
                // Steer into the turn with the body instead of sliding on the
                // line to the new target while the head is still catching up.
                double facing = Math.Atan2(g.y, g.x);
                double delta = wrapAngle((float)(Math.Atan2(ey, ex) - facing));
                double course = facing + Math.Max(-0.08, Math.Min(0.08, delta));
                ex = Math.Cos(course) * err; ey = Math.Sin(course) * err;
            }
        }
        if (alongLine)
        {
            // Smooth the discrete jumps of the caret into one walk. Leave room
            // for a run after a paste or a large jump along the line.
            double pace = Math.Min(cruise, remaining * 5.5);
            if (remaining < (act == Act.run ? 72 : 160) * k) pace = Math.Min(pace, 148 * k);
            speedLimit += (pace - speedLimit) * (1 - Math.Exp(-20 * dt));
        }
        else speedLimit = Math.Min(cruise, speedLimit + accel * dt);
        P2 before = pos;
        if (remaining > 0)
        {
            double distance = Math.Min(speedLimit * dt, remaining * (1 - Math.Exp(-(m.left ? 22 : 11) * dt)));
            pos.x += ex * distance / err; pos.y += ey * distance / err; speed = distance / dt;
        }
        double unit = speed / k;
        double groundSpeed = Rig.GroundDistance(pos.x - before.x, pos.y - before.y) / (k * dt);
        double push = (unit - velocity) * (1 - Math.Exp(-9 * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        if (m.scroll != 0) scrollAmount = m.scroll;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool moving = alongLine || unit > (act == Act.walk || act == Act.run ? 9 : 17) || err > 9 * k;
        Act stride = groundSpeed > (act == Act.run ? 135 : 175) ? Act.run : Act.walk;
        void Hit(Act a) { anim.play(a, true); cue = a; }
        if (resting)
        {
            anim.toys = toy;
            anim.play(cornerAct == Act.scoot ? cornerAct : moving ? stride : cornerAct);
        }
        else if (watching) anim.play(moving ? stride : Act.typing);
        else if (roam) anim.play(outing < 2.4 ? Act.scoot : Act.sit);
        else if (pendingTap is Act tap)
        {
            // In a sequence of nearby presses start lifting the paw on the
            // final stride. Long jumps still need a run before the first tap.
            double reachTap = tapping ? Math.Min(130, 140 * k) : 45 * k;
            if (err > reachTap) anim.play(stride);
            else { anim.play(tap, true); pendingTap = null; }
        }
        else if (strike) { }   // Finish contact before another reaction can interrupt it.
        else if (shake is Act s)
        {
            if (s == Act.fall) { anim.heading = cos(anim.heading) <= 0 ? -2.75f : -0.4f; wanted = anim.heading; }
            Hit(s);
        }
        else if (dragging) anim.play(Act.drag);
        else if (m.volume is float v)
        {
            anim.loudness = v; bool again = act == Act.meow; Hit(Act.meow);
            if (again) anim.step(0.13f);        // already talking: skip the pop-in
        }
        else if (act.Duration() != null && !anim.finished && !(moving && (act == Act.stretch || act == Act.wake) && dist > 70 * k)) { }
        else if (act == Act.roll && anim.t < anim.rollDuration) { }    // finish on the paws
        else if (m.scroll != 0 || act == Act.roll && scrollIdle < 0.14)
        {
            if (act != Act.roll) cue = Act.roll;
            anim.rollDirection = scrollAmount > 0 ? -1 : 1;
            anim.rollDuration = clamp(0.61f - 0.012f * (float)Math.Abs(scrollAmount), 0.44f, 0.6f);
            anim.play(Act.roll, true);
        }
        else if (moving)
        {
            if (act == Act.sleep && anim.t > 3 && dist < 90 * k) anim.play(Act.wake);
            else anim.play(stride);
        }
        else if (m.busy) anim.play(Act.loading);
        else if (act == Act.sleep && idle < 0.1) anim.play(Act.wake);
        else if (idle > (toy == Plaything.none ? 40 : 80) && allowSleep) anim.play(Act.sleep);
        else if (toy != Plaything.none && calm > playFrom)
        {
            anim.toys = toy;
            if (calm < playFrom + playFor) anim.play(Act.play); else { playFrom = calm + random(8, 14); playFor = random(14, 20); anim.play(Act.sit); }
        }
        else if (idle > 6) { if (idle > nextStretch) { nextStretch = idle + random(14, 24); anim.play(Act.stretch, true); } else anim.play(Act.sit); }
        else anim.play(Act.idle);

        anim.held = !nextTap.HasValue && (anim.act == Act.leftPaw ? m.left : anim.act == Act.rightPaw ? m.right : anim.act == Act.bothPaws && m.other);
        anim.Travel((float)groundSpeed);
        anim.step((float)dt);
        if (strike && !pendingTap.HasValue && anim.t >= 0.09f && anim.t < 0.3f)
        {
            // Pin the projected pad (between both pads on middle click) to the
            // recorded hit, even if the mouse has already moved on.
            var pad = Rig.Pad(anim.pose, anim.heading);
            float weight = smooth((anim.t - 0.09f) / 0.065f) * (1 - smooth((anim.t - 0.25f) / 0.05f));
            pos.x += (tapSpot.x - k * pad.x - pos.x) * weight;
            pos.y += (tapSpot.y - k * pad.y - pos.y) * weight;
            if (weight >= 0.99f) Contact = tapSpot;
        }
    }
    public void jump(P2 p) { pos = p; last = p; trail = null; speedLimit = 0; }
}
