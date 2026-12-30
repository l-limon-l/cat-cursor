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
    int tapFacing, nextFacing;
    public float Plant { get; private set; }
    public P2 TapSpot => tapSpot;
    int roamDir;
    Act? pendingTap, nextTap;
    double downSince;
    public P2? Contact { get; private set; }
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public Act? cue;                    // set for the one frame where a move with a sound begins
    P2? last, trail, downAt;            // trail: dragged behind the pointer like a leash, so the cat faces where it is going
    double velocity, scrollIdle = 9, dirX, runX, runY, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging, resting;
    float approach;
    float? offsetHeading;
    double settling, strideSpeed;
    bool pursuing;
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
    readonly List<Act> tricks = new List<Act>();
    double nextTrick = 3.25;

    Act PickTrick()
    {
        if (tricks.Count == 0) tricks.AddRange(Acts.Tricks);
        int index = (int)random(0, tricks.Count);
        var pick = tricks[index];
        tricks.RemoveAt(index);
        nextTrick = calm + random(11, 14);
        return pick;
    }

    public void step(double dt, MouseSample m, P2? corner = null)
    {
        // The foreground app owns the mouse. Ignore gameplay input while the cat is in its corner.
        if (resting != corner.HasValue)
        {
            resting = corner.HasValue; last = downAt = null; trail = pos; dragging = false; pendingTap = nextTap = null;
            reversals.Clear(); dirX = runX = runY = idle = calm = watchUntil = 0; scrollIdle = 9;
            speedLimit = velocity = strideSpeed = settling = 0;
            pursuing = false; offsetHeading = null;
            routine.Reset();
            if (!resting) anim.play(Act.idle);
        }
        Act cornerAct = Act.idle;
        if (corner is P2 edge) m = new MouseSample { p = routine.Step(dt, edge, pos, size, allowSleep, toy != Plaything.none, out cornerAct) };
        bool arriving = resting && routine.Approaching;
        clock += dt; cooldown -= dt; cue = null;
        var from = last ?? m.p; last = m.p;
        double dx = m.p.x - from.x, dy = m.p.y - from.y, moved = hypot(dx, dy), wasIdle = idle;
        // Slow travel can be less than half a point per frame at high DPI.
        bool motion = Watching ? !NearWatchPointer(m.p) : moved > 0.001;
        if (motion || m.Pressed || m.scroll != 0) idle = 0; else idle += dt;
        if (idle == 0 || m.left || m.right || m.other || m.volume != null) watchUntil = 0;
        else if (m.typed && m.watch is P2 focus) Watch(m, focus);
        bool watching = clock < watchUntil;
        Watching = watching;
        if (watching) m.p = watchSpot;
        if (idle < wasIdle) nextStretch = random(12, 17);
        if (idle == 0 || m.typed || m.left || m.right || m.other || m.busy || m.volume != null) { if (calm > 0) { playFrom = random(11, 14); playFor = random(14, 20); } calm = 0; } else calm += dt;
        if (calm == 0 || resting) nextTrick = 3.25;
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
            nextFacing = m.edgeFacing;
            nextTap = cue = m.leftClicks > 0 ? Act.leftPaw : m.rightClicks > 0 ? Act.rightPaw : Act.bothPaws;
        }
        if (dragging || resting || watching) pendingTap = nextTap = null;
        if (nextTap.HasValue && !pendingTap.HasValue && (!tapping || anim.t >= 0.18f))
        {
            pendingTap = nextTap; tapSpot = nextSpot; tapFacing = nextFacing; nextTap = null;
        }
        // Hold a planted paw only while the pointer stays on the press. Right
        // and middle holds have no drag state to bring the cat along otherwise.
        bool onPress = hypot(m.p.x - tapSpot.x, m.p.y - tapSpot.y) <= 6;
        bool strike = !dragging && !resting && !watching && !roam && (pendingTap.HasValue || tapping && anim.t < (onPress ? 0.3f : 0.23f));
        if (strike) m.p = tapSpot;
        Contact = null; Plant = 0;

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if (m.Pressed || resting || watching || m.left || m.right || m.other)
        {
            // Moving between two menu buttons isn't a request for petting.
            reversals.Clear(); runX = runY = dirX = 0;
        }
        else
        {
            if (dx * dirX < 0)
            {
                // A circle or a zig-zag across the desktop can reverse x just
                // as often as a shake. Look for short, horizontal strokes.
                if (Math.Abs(runX) > 450 || runY > 3 + 0.30 * Math.Abs(runX)) reversals.Clear();
                else if (Math.Abs(runX) > 14 && clock - runStart < 0.6) reversals.Add((clock, Math.Abs(runX) / Math.Max(0.01, clock - runStart)));
                runX = runY = 0; runStart = clock;
            }
            if (runX == 0) runStart = clock - dt;
            runX += dx; runY += Math.Abs(dy);
            if (dx != 0) dirX = dx;
        }
        reversals.RemoveAll(r => clock - r.at > 1.3);
        Act? shake = null;
        if (reversals.Count >= 5 && cooldown <= 0 && !m.left) { shake = reversals.Average(r => r.speed) > 1100 ? Act.fall : Act.purr; reversals.Clear(); cooldown = 3; }

        // Keep the pointer clear, then close the gap only for a tap or drag.
        P2 to = new P2(m.p.x - pos.x, m.p.y - pos.y); double dist = hypot(to.x, to.y);
        var tail = trail ?? m.p; double px = m.p.x - tail.x, py = m.p.y - tail.y, leash = hypot(px, py), reachLeash = 18 * k;
        trail = leash > reachLeash
            ? new P2(m.p.x - px / leash * reachLeash, m.p.y - py / leash * reachLeash) : tail;
        // When chasing, the cat faces its own path, including the camera's foreshortening.
        // Only let the pointer steer directly once it's within a paw's reach.
        if (!watching || dist < 1.2 * k) lineDirection = 0;
        bool alongLine = lineDirection != 0;
        bool direct = resting || watching || roam;
        bool follow = !direct && !strike && !dragging;
        // Do not switch between steering by the mouse and by the path every
        // time a sample crosses the same distance threshold.
        pursuing = follow && dist > (pursuing ? 68 : 92) * k;
        bool chasing = follow ? pursuing : alongLine || dist > (direct ? 9 : 64) * k;
        bool settlingIn = follow && !chasing && idle > 0.16 && act != Act.purr && act != Act.fall;
        if (!settlingIn) settling = 0;
        if (roam) wanted = outing < 2.4 ? (roamDir > 0 ? -0.05f : -PI + 0.05f) : (roamDir > 0 ? -2.35f : -0.8f);
        else if (cornerAct == Act.scoot) wanted = -0.05f;
        else if (chasing) wanted = Rig.GroundHeading(to.x, to.y + (direct ? 0 : 1));
        else if (watching) wanted = watchRight ? -0.8f : -2.35f;
        else if (resting) wanted = Math.Abs(dx) > 0.01 ? (dx > 0 ? -0.1f : -PI + 0.1f) : -2.35f;
        else if (strike)
        {
            // Show the striking paw even after running up to a menu from below.
            // Keep the approach side throughout the swing.
            bool left = tapFacing != 0 ? tapFacing < 0 : cos(wanted) < 0;
            wanted = left ? -PI + 0.58f : -0.58f;
        }
        else if (settlingIn)
        {
            // Ease towards the viewer from the actual arrival angle. A
            // straight approach can end face-on, diagonals keep their tilt.
            if (settling == 0) approach = anim.heading;
            settling += dt;
            trail = m.p;
            float side = cos(approach);
            float pose = -PI / 2 + 0.78f * side + (side < 0 ? -0.55f : 0.55f) * max(0, sin(approach));
            if (m.edgeFacing != 0) pose = m.edgeFacing > 0 ? -0.52f : -PI + 0.52f;
            wanted = wrapAngle(approach + wrapAngle(pose - approach) * smooth((float)(settling / 0.56)));
        }
        else if (leash > reachLeash && moved > 0) wanted = Rig.GroundHeading(px, py);
        bool locked = !strike && !resting && !watching && (act == Act.fall || act == Act.purr) && !anim.finished;
        if (!locked)
        {
            float turn = wrapAngle(wanted - anim.heading);
            // Turn around through the front, so the face stays in view.
            if (!chasing && abs(turn) > 2.2f && sin(wanted) < 0.4f && sin(anim.heading + turn / 2) > 0.1f) turn -= turn > 0 ? 2 * PI : -2 * PI;
            bool near = follow && !chasing;
            float maxTurn = (float)dt * (arriving ? 6 : near ? 8 : 18);
            float now = clamp(turn * (float)(1 - Math.Exp(-(near ? 14 : 23) * dt)), -maxTurn, maxTurn);
            anim.heading = wrapAngle(anim.heading + now);
            anim.turnRate += (now / (float)dt - anim.turnRate) * (float)(1 - Math.Exp(-20 * dt));
        }
        else anim.turnRate = 0;
        float reach = strike ? 38 : dragging ? 33 : 60;
        var g = Rig.ProjectGround(cos(anim.heading) * reach, sin(anim.heading) * reach);
        var offset = g;
        if (follow)
        {
            // Turning the body must not yank the feet to the opposite side
            // of a slowly moving mouse. Spend only part of its travel on
            // changing sides. Ease into place once the mouse stops.
            float angle = offsetHeading ?? anim.heading;
            float change = wrapAngle(anim.heading - angle);
            float limit = (float)(chasing ? 18 * dt : settlingIn ? 2.8 * dt : 0.65 * moved / (k * reach));
            angle = wrapAngle(angle + clamp(change, -limit, limit));
            offsetHeading = angle;
            offset = Rig.ProjectGround(cos(angle) * reach, sin(angle) * reach);
            offset.y += 20 * min(0, sin(angle));
        }
        else offsetHeading = null;
        double ex = direct ? to.x : to.x - offset.x * k, ey = direct ? to.y : to.y - (offset.y * k - 1), err = hypot(ex, ey), speed = 0;
        gap = dist;
        // A deliberate spin can slow a chase, but must not pin it in place.
        double pullIn = locked ? 0.72 : 1;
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
        double strideTravel = groundSpeed;
        if (follow && !chasing)
        {
            // Paws plant along the local forward axis. A side step around
            // the mouse shouldn't lengthen the forward stride.
            var ground = Rig.GroundHeading(pos.x - before.x, pos.y - before.y);
            strideTravel *= Math.Max(0.35, abs(cos(ground - anim.heading)));
        }
        double push = (unit - velocity) * (1 - Math.Exp(-9 * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        if (m.scroll != 0) scrollAmount = m.scroll;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool stepping = act == Act.walk || act == Act.run;
        bool moving = alongLine || unit > (stepping ? 9 : 17) || err > 9 * k ||
            (follow && (motion || stepping && idle < 0.12) && unit > 1);
        // Select a gait from several samples. Still drive the phase from
        // actual travel so a planted foot doesn't slip on uneven frames.
        strideSpeed += (groundSpeed - strideSpeed) * (1 - Math.Exp(-10 * dt));
        bool running = follow ? strideSpeed > (act == Act.run ? 125 : 195) && (idle < 0.12 || groundSpeed > 50)
                              : groundSpeed > (act == Act.run ? 135 : 175);
        Act stride = running ? Act.run : Act.walk;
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
            if (err > reachTap || tapFacing != 0 && cos(anim.heading) * tapFacing < 0.35f) anim.play(stride);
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
        else if (act.IsTrick() && !anim.finished && calm > 0 && !moving && !m.small) { }
        else if (!act.IsTrick() && act.Duration() != null && !anim.finished && !(moving && (tapping || (act == Act.stretch || act == Act.wake) && dist > 70 * k))) { }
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
        else if (calm >= nextTrick && !m.small) anim.play(PickTrick(), true);
        else if (idle > 6) { if (idle > nextStretch) { nextStretch = idle + random(14, 24); anim.play(Act.stretch, true); } else anim.play(Act.sit); }
        else anim.play(Act.idle);

        anim.held = onPress && !nextTap.HasValue && (anim.act == Act.leftPaw ? m.left : anim.act == Act.rightPaw ? m.right : anim.act == Act.bothPaws && m.other);
        anim.Travel((float)strideTravel);
        anim.step((float)dt);
        if (strike && !pendingTap.HasValue && anim.t >= 0.09f && anim.t < 0.3f)
        {
            // Pin the projected pad (between both pads on middle click) to the
            // recorded hit, even if the mouse has already moved on.
            var pad = Rig.Pad(anim.pose, anim.heading);
            Plant = smooth((anim.t - 0.09f) / 0.065f) * (1 - smooth((anim.t - 0.25f) / 0.05f));
            if (Plant >= 0.99f) { Plant = 1; Contact = tapSpot; }
            pos.x += (tapSpot.x - k * pad.x - pos.x) * Plant;
            pos.y += (tapSpot.y - k * pad.y - pos.y) * Plant;
        }
    }
    // A click can start on one screen and land after crossing onto a
    // different DPI. Preserve its physical location through the transition.
    public void Rescale(double ratio)
    {
        P2 Scale(P2 p) => new P2(p.x * ratio, p.y * ratio);
        jump(Scale(pos));
        tapSpot = Scale(tapSpot); nextSpot = Scale(nextSpot);
        if (downAt is P2 down) downAt = Scale(down);
        roamFrom = Scale(roamFrom); watchSpot = Scale(watchSpot); watchPointer = Scale(watchPointer);
    }
    public void jump(P2 p) { pos = p; last = p; trail = null; speedLimit = strideSpeed = settling = 0; pursuing = false; offsetHeading = null; }
}
