using System;
using System.Runtime.InteropServices;
using static M;

enum Act { idle, walk, run, sit, loading, sleep, wake, leftPaw, rightPaw, bothPaws, drag, fall, purr, stretch, meow, roll, play, typing, scoot,
           belly, groom, knead, pounce }
enum EyeMode { open = 0, happy = 1, closed = 2, dizzy = 3 }

static class Acts
{
    public static bool IsTap(this Act a) => a == Act.leftPaw || a == Act.rightPaw || a == Act.bothPaws;
    public static readonly Act[] Tricks = { Act.belly, Act.groom, Act.knead, Act.pounce };
    public static bool IsTrick(this Act a) => Array.IndexOf(Tricks, a) >= 0;
    public static string Label(this Act a) => Lang.L("move." + a);
    /// Length of one play; null = lasts as long as the situation does.
    public static float? Duration(this Act a)
    {
        switch (a)
        {
            case Act.leftPaw: case Act.rightPaw: return 0.42f;
            case Act.bothPaws: return 0.5f;
            case Act.fall: return 2.6f;
            case Act.purr: return 2;
            case Act.stretch: return 1.3f;
            case Act.wake: return 0.9f;
            case Act.meow: return 1.1f;
            case Act.belly: return 3.45f;
            case Act.groom: return 3.1f;
            case Act.knead: return 2.9f;
            case Act.pounce: return 2.45f;
            default: return null;
        }
    }
}

/// Joint positions in cat space: x forward, y left, z up. Plain floats only, so the springs can walk over the memory.
[StructLayout(LayoutKind.Sequential)]
struct Pose
{
    public V3 hip, chest, head, fl, fr, hl, hr, tailBase;
    public float headYaw, headPitch, headRoll, earBack, tailUp, tailCurl, tailSide, tailSideCurl, rollX, rollY, lift, hipR, chestR, eyeOpen, mouth, tuck, squash, tailWave;

    public static readonly Pose Rest = new Pose {
        hip = new V3(-17, 0, 33), chest = new V3(11, 0, 34), head = new V3(23, 0, 58), fl = new V3(13, 7, 5), fr = new V3(13, -7, 5), hl = new V3(-20, 7.5f, 5), hr = new V3(-20, -7.5f, 5), tailBase = new V3(-11, 0, 7),
        headPitch = 0.24f, tailUp = 0.98f, tailCurl = 0.135f, hipR = 14.5f, chestR = 13.5f, eyeOpen = 1, tailWave = 0.1f };

    // Rise on the back feet for a high swat. Lift the shoulders, tuck
    // the free paw and tip the head back to keep the face clear.
    public void RearUp(float side, float amount)
    {
        hip = V3.Mix(hip, new V3(-15, 0, 34), amount);
        chest = V3.Mix(chest, new V3(13, side * 6, 61), amount);
        head = V3.Mix(head, new V3(3, -side * 9, 62), amount);
        hl = V3.Mix(hl, new V3(-14 + 6 * side, 10, 5), amount);
        hr = V3.Mix(hr, new V3(-14 - 6 * side, -10, 5), amount);
        fl = V3.Mix(fl, new V3(22, 7 + side * 5, 32), amount);
        fr = V3.Mix(fr, new V3(22, -7 + side * 5, 32), amount);
        headPitch += (0.73f - headPitch) * amount;
        headYaw += (-side * 0.52f - headYaw) * amount;
        earBack += (0.33f - earBack) * amount;
        tailUp += (-1.12f - tailUp) * amount;
        tailCurl += (0.105f - tailCurl) * amount;
        tailSide += (-0.26f * side - tailSide) * amount;
        squash *= 1 - amount;
    }
    static V3 All(float x) => new V3(x, x, x);
    /// How fast each joint follows its target, and how much it swings past (1 = not at all). Loose parts swing most.
    static readonly Pose Speed = new Pose {
        hip = All(1), chest = All(1), head = All(0.82f), fl = All(1.5f), fr = All(1.5f), hl = All(1.5f), hr = All(1.5f), tailBase = All(1),
        headYaw = 0.8f, headPitch = 0.8f, headRoll = 0.7f, earBack = 0.95f, tailUp = 0.55f, tailCurl = 0.42f, tailSide = 0.5f, tailSideCurl = 0.4f,
        rollX = 0.8f, rollY = 0.8f, lift = 1, hipR = 1, chestR = 1, eyeOpen = 2, mouth = 1.4f, tuck = 1.2f, squash = 0.9f, tailWave = 0.6f };
    static readonly Pose Calm = new Pose {
        hip = All(0.68f), chest = All(0.68f), head = All(0.55f), fl = All(1), fr = All(1), hl = All(1), hr = All(1), tailBase = All(1),
        headYaw = 0.6f, headPitch = 0.5f, headRoll = 0.5f, earBack = 0.35f, tailUp = 0.75f, tailCurl = 0.7f, tailSide = 0.5f, tailSideCurl = 0.55f,
        rollX = 0.8f, rollY = 1, lift = 0.8f, hipR = 0.6f, chestR = 0.6f, eyeOpen = 1, mouth = 0.7f, tuck = 1, squash = 0.34f, tailWave = 1 };

    /// Moves `a` towards `goal` as if every joint hung on a spring.
    public static unsafe void Spring(ref Pose a, ref Pose v, Pose goal, float rate, float dt)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(dt * 240)); float h = dt / steps;
        Pose speed = Speed, calm = Calm;
        fixed (Pose* pa = &a, pv = &v)
        {
            float* x = (float*)pa, u = (float*)pv, g = (float*)&goal, s = (float*)&speed, c = (float*)&calm;
            for (int i = 0; i < sizeof(Pose) / 4; i++)
            {
                float w = rate * s[i];
                for (int n = 0; n < steps; n++) { u[i] = (u[i] + w * w * h * (g[i] - x[i])) / (1 + 2 * c[i] * w * h); x[i] += u[i] * h; }
            }
        }
    }
}

/// Turns "what the cat is doing" into a pose, blending smoothly between moves.
sealed class Animator
{
    public Act act = Act.idle;
    public float t, time;
    public Pose pose = Pose.Rest;
    Pose motion;                    // how fast every joint is moving
    public float turnRate, push;    // set by the follower: turning speed, and speeding up (+) or braking (-)
    public float heading = -2.3f;   // ground angle; 0 = right, -pi/2 = towards the viewer
    public float phase;             // walk cycle
    public float wind;
    public float gait = 1.3f;       // cycles per second, set by the follower
    float stride = 90, walkReach = 11;
    public void Travel(float speed)
    {
        // Advance by the distance under the paws. At high speeds lengthen the
        // airborne part of a bound instead of cycling ever faster.
        if (act == Act.run)
        {
            gait = min(5.4f, 1.5f + speed / 185);
            stride = max(60, speed / gait);
        }
        else if (act == Act.walk || act == Act.drag)
        {
            gait = min(3.5f, speed / 40);
            walkReach = gait > 0 ? min(14, speed / gait * 0.275f) : 0;
        }
        else gait = act == Act.fall ? 3.4f : 1.1f;
    }
    // Wind up, complete exactly one turn in the air, and plant the paws before another turn.
    public float rollDuration = 0.56f, rollDirection = 1, loudness = 0.7f;
    float rollPhase => frac(t / rollDuration);
    public float rollAngle => rollDirection * 2 * PI * smooth((rollPhase - 0.14f) / 0.72f);
    public float rollLift => 13 * sin(PI * clamp01((rollPhase - 0.1f) / 0.78f));
    public float typingLook, typingTilt; // horizontal and vertical gaze, from -1 to 1
    float keyAge = 1, keySide = 1;
    public void KeyBeat() { if (keyAge > 0.11f) { keyAge = 0; keySide *= -1; } }
    public float typingBeat => sin(PI * clamp01(keyAge / 0.25f));
    float blinkAt = 2, twitchAt = 3;
    public Plaything toys = Plaything.yarn, toy = Plaything.yarn;     // what it may play with, and the toy in use
    public float toyTime, toyShow;      // it pops in, and shrinks away when play stops

    public bool finished => act.Duration() is float d && t >= d;

    public void play(Act a, bool restart = false)
    {
        if (a == act && !restart) return;
        // A kick of squash and stretch sells the change of move.
        if (act == Act.run && (a == Act.idle || a == Act.walk) || act == Act.roll) motion.squash -= 2.6f;
        else if (a == Act.run) motion.squash -= 1.6f;
        else if (a == Act.sit || a == Act.sleep) motion.squash -= 1.4f;
        else if (a == Act.meow || a == Act.purr) motion.squash += 1.8f;
        else if (a == Act.bothPaws) motion.squash += 2.4f;
        else if (a == Act.stretch || a == Act.wake) motion.squash += 1;
        act = a; t = 0;
        if (a == Act.typing) KeyBeat();
        if (a == Act.play) toy = toys.Pick();
    }
    public void seek(float x) { t = x; toyTime = x; toyShow = act == Act.play ? 1 : 0; time = x; phase = x * gait; pose = target(); motion = default; }

    public void step(float dt)
    {
        time += dt;
        float liftCape = act == Act.run || act == Act.drag ? 1 : act == Act.walk ? 0.42f : 0;
        wind += (liftCape - wind) * (1 - (float)Math.Exp(-8 * dt));
        // A press plays one complete swat, even if the button stays down.
        t += dt;
        if (act.Duration() is float d && t > d) t = d;
        if (act == Act.play) toyTime = t;
        toyShow += ((act == Act.play ? 1 : 0) - toyShow) * (1 - (float)Math.Exp(-(act == Act.play ? 9 : 16) * dt));
        phase = frac(phase + gait * dt);
        keyAge += dt;
        if (time > blinkAt + 0.16f) blinkAt = time + (float)random(1.8, 4.5);
        if (time > twitchAt + 0.25f) twitchAt = time + (float)random(2.5, 6);
        float rate = 19;
        switch (act)
        {
            case Act.leftPaw: case Act.rightPaw: case Act.bothPaws: rate = 46; break;
            case Act.walk: case Act.run: case Act.drag: case Act.roll: rate = 34; break;
            case Act.sleep: case Act.sit: case Act.loading: rate = 11; break;
            case Act.play: rate = 24; break;
            case Act.belly: case Act.pounce: rate = 30; break;
        }
        // Whole-body rotations wrap, so unwind them before blending back.
        if (act != Act.roll && abs(pose.rollY) > PI) { pose.rollY = wrapAngle(pose.rollY); motion.rollY = 0; }
        var goal = target();
        Pose.Spring(ref pose, ref motion, goal, rate, min(dt, 0.05f));
        if (act == Act.walk || act == Act.run || act == Act.drag)
        {
            // Springs soften the change of pose, then release the paws so a planted
            // foot doesn't lag or float above the floor during the support phase.
            float contact = smooth(t / 0.085f);
            void Plant(ref V3 paw, ref V3 v, V3 at) { paw = V3.Mix(paw, at, contact); v *= 1 - contact; }
            Plant(ref pose.hl, ref motion.hl, goal.hl); Plant(ref pose.hr, ref motion.hr, goal.hr);
            if (act != Act.drag) { Plant(ref pose.fl, ref motion.fl, goal.fl); Plant(ref pose.fr, ref motion.fr, goal.fr); }
            pose.lift += (goal.lift - pose.lift) * contact; motion.lift *= 1 - contact;
        }
        if (act == Act.roll) { pose.rollY = goal.rollY; motion.rollY = 0; }
        pose.squash = clamp(pose.squash, -0.22f, 0.2f); pose.eyeOpen = clamp01(pose.eyeOpen); pose.mouth = max(0, pose.mouth); pose.tuck = clamp01(pose.tuck);
        pose.earBack = clamp(pose.earBack, -0.15f, 1);
        if (act != Act.roll) { pose.tailUp = max(-0.35f, pose.tailUp); pose.tailCurl = max(-0.12f, pose.tailCurl); }
    }

    public EyeMode eyes
    {
        get
        {
            switch (act)
            {
                case Act.sleep: return t > 0.8f ? EyeMode.closed : EyeMode.open;
                case Act.purr: case Act.meow: return EyeMode.happy;
                case Act.fall: return EyeMode.dizzy;
                case Act.play: return toy.Happy(t) ? EyeMode.happy : EyeMode.open;
                case Act.wake: return t < 0.55f ? EyeMode.closed : EyeMode.open;
                case Act.stretch: return t > 0.35f && t < 0.95f ? EyeMode.closed : EyeMode.open;
                case Act.belly: return t > 1 && t < 2.55f ? EyeMode.happy : EyeMode.open;
                case Act.groom: return t > 0.65f && t < 2.55f ? EyeMode.closed : EyeMode.open;
                case Act.knead: return EyeMode.happy;
                default: return EyeMode.open;
            }
        }
    }
    /// Extra turn on top of the heading (spinning, turning while purring).
    public float spin => act == Act.purr ? smooth(t / 2) * 2 * PI : act == Act.fall ? smooth(t / 0.8f) * 4 * PI : 0;
    float viewSide => cos(heading) <= 0 ? 1 : -1;

    V3 foot(float p, float amp, float lift, float support = 0.55f) {
        p = frac(p);
        if (p < support) { return new V3(amp * (1 - 2 * p / support), 0, 0); }
        float q = (p - support) / (1 - support);
        return new V3(amp * (-1 + 2 * smooth(q)), 0, lift * sin(PI * q));
    }

    Pose target() {
        var p = Pose.Rest;
        float breathe = sin(time * 2.4f);
        switch (act) {
        case Act.idle: case Act.purr: case Act.meow: case Act.leftPaw: case Act.rightPaw: case Act.bothPaws:
            p.head.z += breathe * 0.7f; p.chest.z += breathe * 0.4f;
            p.tailUp += sin(time * 1.7f) * 0.14f; p.tailCurl += sin(time * 1.7f - 0.9f) * 0.1f; p.tailSide = sin(time * 1.1f) * 0.3f;
        break; case Act.walk: walk(ref p);
        break; case Act.run: run(ref p);
        break; case Act.sit: sit(ref p);
        break; case Act.scoot: Scoot(ref p);
        break; case Act.belly: Belly(ref p);
        break; case Act.groom: Groom(ref p);
        break; case Act.knead: Knead(ref p);
        break; case Act.pounce: Pounce(ref p);
        break; case Act.play: toy.Pose(ref p, t);
        break; case Act.loading:
            sit(ref p);
            p.headRoll = sin(time * 2.6f) * 0.2f; p.head.y = -sin(time * 2.6f) * 2.5f;
        break; case Act.sleep:
            if (t < 0.45f) { sit(ref p); } else { loaf(ref p); }
        break; case Act.wake:
            if (t < 0.12f) { loaf(ref p); } else if (t < 0.65f) { bow(ref p); }
        break; case Act.stretch: if (t < 1.1f) { bow(ref p); p.tailUp += sin(time * 6) * 0.1f; }
        break; case Act.drag:
            walk(ref p);
            V3 hl = p.hl, hr = p.hr;
            bow(ref p);
            p.hl = hl; p.hr = hr;
            p.hip = new V3(-13, 0, 35); p.chest = new V3(15, 0, 24); p.head = new V3(25, 0, 41);
            p.fl = new V3(32, 5, 7); p.fr = new V3(32, -5, 7);
        break; case Act.typing:
            sit(ref p);
            float beat = typingBeat;
            p.head.x += 5 + beat; p.head.z -= 4 + beat * 1.5f;
            p.headYaw = clamp(wrapAngle(-PI / 2 - heading) + typingLook * 1.05f, -1.1f, 1.1f);
            p.headPitch = 0.22f + 0.78f * typingTilt;
            p.headRoll = -0.09f * typingLook + 0.055f * keySide * beat;
            p.earBack = beat * 0.24f; p.tailSide *= viewSide; p.tailSideCurl *= viewSide;
            p.fl += new V3(6, 2, 0); p.fr += new V3(6, -2, 0);
            var tap = new V3(7, 0, 13) * beat;
            if (keySide > 0) p.fl += tap; else p.fr += tap;
        break; case Act.roll:
            p.hip = new V3(-6, 0, 21); p.chest = new V3(6, 0, 23); p.head = new V3(9, 0, 27); p.hipR = 18.5f; p.chestR = 18;
            p.fl = new V3(12, 5, 11); p.fr = new V3(12, -5, 11); p.hl = new V3(3, 7, 7); p.hr = new V3(3, -7, 7);
            p.headPitch = -0.7f; p.earBack = 0.8f; p.tuck = 1; p.tailBase = new V3(-13, 0, -4); p.tailUp = -1.2f; p.tailCurl = 0.62f; p.tailWave = 0;
            p.rollY = rollAngle; p.lift = rollLift;
            p.squash = -0.14f * (1 - smooth(rollPhase / 0.14f)) - 0.12f * smooth((rollPhase - 0.84f) / 0.12f);
            p.head.z += 17 * smooth((rollPhase - 0.79f) / 0.21f);
        break; case Act.fall:
            p.tailUp = 0.5f;
            if (t < 0.8f) {
                run(ref p); p.head.z += 4;
            } else if (t < 2.15f) {
                float k = sin(time * 9) * 1.5f;
                p.rollX = PI * 0.9f; p.lift = 2;
                p.hip = new V3(-16, 0, 33); p.chest = new V3(12, 0, 34); p.head = new V3(34, 0, 37); p.headPitch = -0.85f; p.headYaw = 0.35f * viewSide;
                p.fl = new V3(14 + k, 8, 1); p.fr = new V3(10 - k, -8, 1); p.hl = new V3(-20 - k, 8, 1); p.hr = new V3(-16 + k, -8, 1);
                p.tailUp = 0; p.tailCurl = 0.02f;
            } else { loaf(ref p); p.head.z += 8; }
        break;
        }

        switch (act) {
        case Act.leftPaw: case Act.rightPaw: case Act.bothPaws:
            bool both = act == Act.bothPaws; float hit = 0.07f;
            if (t < hit) {   // lift the paw
                var up = new V3(25, 0, 32);
                p.squash = 0.07f;
                if (both) { p.lift = 9; p.fl = up + new V3(4, 6, -6); p.fr = up + new V3(4, -6, -6); p.chest.z += 6; p.head += new V3(0, 0, 5); }
                else {
                    p.chest += new V3(0, 0, 4); p.head += new V3(-2, 0, 4);
                    if (act == Act.leftPaw) { p.fl = up + new V3(0, 7, 0); } else { p.fr = up + new V3(0, -7, 0); }
                }
            } else if (t < 0.3f) {   // and slap it down on the pointer
                p.chest = new V3(16, 0, 26); p.head = new V3(28, 0, 45); p.headPitch = 0.05f;
                if (both || act == Act.leftPaw) { p.fl = new V3(32, 4, 5); }
                if (both || act == Act.rightPaw) { p.fr = new V3(32, -4, 5); }
                p.tailUp = 1.5f; p.squash = both ? -0.12f : -0.07f;
            }
        break; case Act.meow:
            float k = smooth(t / 0.12f) * (1 - smooth((t - 0.8f) / 0.25f));
            p.squash = 0.07f * k; p.headPitch = 0.24f + 0.3f * k; p.head.z += 3 * k; p.mouth = k; p.earBack = 0.35f * k;
        break; case Act.purr:
            p.head.y = sin(time * 40) * 0.5f; p.hip.y = -sin(time * 40) * 0.5f; p.headPitch = 0.22f;
            float f = phase * 1;
            p.fl += foot(f, 3, 4); p.hr += foot(f, 3, 4); p.fr += foot(f + 0.5f, 3, 4); p.hl += foot(f + 0.5f, 3, 4);
        break; default: break;
        }

        // At rest, look towards the person at the screen, and keep the resting tail on the visible side.
        float look = wrapAngle(-PI / 2 - heading);
        switch (act) {
        case Act.sit: case Act.loading: case Act.sleep: p.headYaw = max(-0.5f, min(0.5f, look)); p.tailSide *= viewSide; p.tailSideCurl *= viewSide;
        break; case Act.idle: p.headYaw = max(-0.25f, min(0.25f, look));
        break; default: break;
        }
        if (act == Act.idle || act == Act.walk || act == Act.run) {
            float lean = push * 6, bend = max(-1, min(1, turnRate * 0.09f));
            p.chest.x -= lean * 0.4f; p.head.x -= lean; p.head.z -= abs(lean) * 0.3f; p.hip.z -= max(0, -lean) * 0.6f; p.earBack += max(0, push) * 0.5f;
            p.tailUp -= push * 0.12f; p.tailSide -= bend * 0.8f; p.tailSideCurl -= bend * 0.05f;
            p.headYaw += bend * 0.35f; p.headRoll -= bend * 0.16f; p.head.y += bend * 3; p.hip.y -= bend * 2;
        }
        if (act == Act.idle || act == Act.sit || act == Act.walk || act == Act.loading || act == Act.play || act == Act.typing) {
            if (time > blinkAt) { p.eyeOpen = 0; }
            if (time > twitchAt) { p.earBack += 0.3f; }
        }
        return p;
    }

    void walk(ref Pose p) {
        float a = walkReach, w = phase * 2 * PI;
        p.fl += foot(phase, a, 8); p.hr += foot(phase + 0.08f, a, 7); p.fr += foot(phase + 0.5f, a, 8); p.hl += foot(phase + 0.58f, a, 7);
        float bob = sin(w * 2) * 1.6f;
        p.hip.z += bob; p.chest.z -= bob * 0.6f; p.head.z -= bob * 0.5f; p.head.x += sin(w * 2 + 0.6f) * 0.9f;
        p.hip.y = sin(w) * 1.2f; p.chest.y = -sin(w) * 1;
        p.tailUp = 0.95f + sin(w * 2) * 0.07f; p.tailSide = sin(w) * 0.32f; p.tailCurl = 0.15f; p.tailWave = 0.14f; p.squash = sin(w * 2 + 0.5f) * 0.022f; p.headRoll = sin(w) * 0.045f;
    }
    void run(ref Pose p) {
        float w = phase * 2 * PI, s = cos(w + 0.6f), c = sin(w);
        float support = clamp(38 / stride, 0.12f, 0.38f), reach = min(19, stride * support / 2);
        p.hip = new V3(-18 - s * 4, 0, 29 + c * 4); p.chest = new V3(12 + s * 4, 0, 30 - c * 3); p.head = new V3(27 + s * 3, 0, 50 - c * 2.5f);
        // Forepaws land first, then hind paws push off. Lift only between contacts.
        float flight = clamp01((frac(phase) - 0.55f - support) / (0.45f - support));
        p.lift = 5 * sin(PI * flight) * sin(PI * flight);
        p.fl = new V3(14, 6, 5) + foot(phase, reach, 13, support);
        p.fr = new V3(14, -6, 5) + foot(phase - 0.05f, reach, 13, support);
        p.hl = new V3(-17, 6.5f, 5) + foot(phase + 0.5f, reach, 10, support);
        p.hr = new V3(-17, -6.5f, 5) + foot(phase + 0.45f, reach, 10, support);
        p.squash = s * 0.05f; p.tailUp = 0.6f + c * 0.2f; p.tailCurl = 0.07f + s * 0.05f; p.tailWave = 0.16f; p.earBack = 0.35f; p.hipR = 13.5f; p.chestR = 12.5f;
    }
    // Four pulls in 2.4 seconds. The front feet reach out while the rump
    // is still, then brace as the body slides forward between them.
    public static float ScootTravel(double seconds)
    {
        float t = clamp((float)seconds / 0.6f, 0, 4);
        return ((int)t + smooth((frac(t) - 0.32f) / 0.6f)) / 4;
    }
    void Scoot(ref Pose p)
    {
        sit(ref p);
        float u = frac(t / 0.6f), pull = smooth((u - 0.32f) / 0.6f);
        float bounce = sin(PI * pull), sway = sin(t * PI / 0.6f);
        p.hip = new V3(-9, 2 * sway, 14); p.chest = new V3(4 + 6 * bounce, 0, 32 - 3 * bounce);
        p.head = new V3(11 + 9 * bounce, 0, 55 - 4 * bounce); p.headRoll = 0.13f * sway;
        p.headPitch = 0.08f - 0.23f * bounce; p.earBack = 0.32f * bounce;
        p.hl = new V3(10, 12, 7 + 2 * sway); p.hr = new V3(10, -12, 7 - 2 * sway);
        float reach = clamp01(u / 0.32f);
        p.fl = new V3(10 + 20 * (smooth(reach) - pull), 6, 5 + 10 * sin(PI * reach));
        p.fr = p.fl + new V3(0, -12, 0);
        p.tailUp = 0.38f + 0.23f * bounce; p.tailSide = 0.35f * sway; p.tailSideCurl = 0.18f * sway;
    }
    void Belly(ref Pose p)
    {
        // Fold down first. Roll around the spine, keeping the back near
        // the floor while the front paws bat and the hind feet bicycle.
        float folded = smooth(t / 0.35f) * (1 - smooth((t - 3.04f) / 0.38f));
        float back = smooth((t - 0.32f) / 0.64f) * (1 - smooth((t - 2.45f) / 0.64f));
        float wave = sin((t - 0.95f) * 11.5f), kick = sin(t * 15 + 0.8f);
        float side = viewSide;
        p.rollX = side * back * (2.93f + 0.16f * sin(t * 6));
        p.hip = V3.Mix(p.hip, new V3(-16, 0, 16 + 14 * back), folded);
        p.chest = V3.Mix(p.chest, new V3(12, 0, 16 + 15 * back), folded);
        p.head = V3.Mix(p.head, new V3(34, 0, 22 + 3 * back), folded);
        p.headPitch -= 0.95f * back; p.headYaw = -side * back * 0.48f;
        p.headRoll = -0.24f * side * back; p.earBack = 0.85f * folded; p.tuck = 0.68f * folded;
        p.fl += new V3(2 + 7 * wave, 3 + 3 * wave, -1 - 8 * wave) * back;
        p.fr += new V3(2 - 7 * wave, -3 + 3 * wave, -1 + 8 * wave) * back;
        p.hl += new V3(7 + 6 * kick, 2, 1 - 6 * kick) * back;
        p.hr += new V3(7 - 6 * kick, -2, 1 + 6 * kick) * back;
        p.tailUp *= 1 - folded; p.tailCurl *= 1 - folded;
        p.tailBase.z -= folded * 6; p.tailSide = folded * (0.38f + 0.3f * sin(t * 5)) * side;
    }

    void Groom(ref Pose p)
    {
        sit(ref p);
        float raise = smooth((t - 0.22f) / 0.4f) * (1 - smooth((t - 2.5f) / 0.42f));
        float lick = (0.5f + 0.5f * sin(t * 16)) * (1 - smooth((t - 1.3f) / 0.22f));
        float wipe = smooth((t - 1.35f) / 0.42f) * (1 - smooth((t - 1.85f) / 0.62f));
        float side = viewSide;
        p.tailSide *= side; p.tailSideCurl *= side;
        p.chest.y -= 3 * side * raise;
        p.head.z -= raise * (6 + 2 * lick); p.headPitch -= raise * (0.72f + 0.14f * lick);
        p.headYaw = side * 0.29f * raise; p.headRoll = -side * (0.15f * raise + 0.25f * wipe);
        p.mouth = lick * raise * 0.52f; p.earBack = wipe * 0.5f;
        var paw = new V3(24 - 7 * wipe, side * (10 + 11 * wipe), 38 + 3 * lick + 25 * wipe);
        if (side > 0) p.fl = V3.Mix(p.fl, paw, raise); else p.fr = V3.Mix(p.fr, paw, raise);
    }

    void Knead(ref Pose p)
    {
        sit(ref p);
        float press = smooth(t / 0.36f) * (1 - smooth((t - 2.45f) / 0.4f));
        float pulse = sin(t * 10.6f), sway = press * pulse;
        p.tailSide *= viewSide; p.tailSideCurl *= viewSide;
        p.fl += new V3(10 * press + 4 * sway, 2 * press, 10 * max(0, sway));
        p.fr += new V3(10 * press - 4 * sway, -2 * press, 10 * max(0, -sway));
        p.chest += new V3(6 * press, -4 * sway, -10 * press - 3 * abs(sway));
        p.head += new V3(9 * press, -3 * sway, -12 * press - 3 * abs(sway));
        p.headPitch -= 0.55f * press; p.headRoll = 0.13f * sway;
    }

    void Pounce(ref Pose p)
    {
        // Watch, wiggle the haunches, spring, then peek under both paws.
        float crouch = smooth(t / 0.44f) * (1 - smooth((t - 1.06f) / 0.18f));
        float wiggle = sin(t * 22) * crouch * smooth(t / 0.55f);
        float leap = clamp01((t - 1.08f) / 0.42f);
        float reach = smooth((t - 1.07f) / 0.26f) * (1 - smooth((t - 1.94f) / 0.42f));
        float land = smooth((t - 1.37f) / 0.14f) * (1 - smooth((t - 1.87f) / 0.38f));
        p.hip += new V3(-6 * crouch + 8 * reach, 5 * wiggle, -8 * crouch - 8 * land);
        p.chest += new V3(-4 * crouch + 10 * reach, 0, -16 * crouch - 16 * land);
        p.head += new V3(-4 * crouch + 10 * reach, 0, -18 * crouch - 21 * land);
        p.lift = 17 * 4 * leap * (1 - leap);
        p.fl.x += 25 * reach; p.fr.x += 25 * reach;
        p.hl.x += 6 * reach; p.hr.x += 6 * reach;
        p.headPitch -= 0.48f * crouch + 0.67f * land; p.headRoll = 0.24f * land;
        p.tailSide = wiggle * 0.48f; p.tailUp -= 0.73f * crouch; p.earBack = 0.46f * crouch;
    }
    void sit(ref Pose p) {
        float b = sin(time * 2.1f);
        p.hip = new V3(-8, 0, 17); p.chest = new V3(4, 0, 38 + b * 0.5f); p.head = new V3(9, 0, 63 + b * 0.8f); p.hipR = 18.5f + b * 0.2f; p.chestR = 14.5f;
        p.fl = new V3(12, 5, 5); p.fr = new V3(12, -5, 5); p.hl = new V3(5, 11, 5); p.hr = new V3(5, -11, 5);
        p.tailBase = new V3(-13, 0, -10); p.tailUp = -0.1f; p.tailCurl = 0.07f + max(0, sin(time * 1.3f)) * 0.09f;
        p.tailSide = 0.85f + sin(time * 0.9f) * 0.12f; p.tailSideCurl = 0.25f + sin(time * 0.9f - 0.8f) * 0.07f; p.tailWave = 0;
    }
    void loaf(ref Pose p) {
        float b = sin(time * 1.6f);
        p.hip = new V3(-12, 0, 15 + b * 0.5f); p.chest = new V3(6, 0, 14); p.head = new V3(17, 3, 20 + b * 0.5f); p.hipR = 16 + b * 0.5f; p.chestR = 14;
        p.fl = new V3(14, 7, 5); p.fr = new V3(14, -7, 5); p.hl = new V3(-6, 11, 5); p.hr = new V3(-6, -11, 5);
        p.headPitch = 0.1f; p.headRoll = 0.13f; p.tailBase = new V3(-13, 0, -9); p.tailUp = 0; p.tailCurl = 0; p.tailSide = 1; p.tailSideCurl = 0.42f; p.tailWave = 0;
    }
    void bow(ref Pose p) {
        p.hip = new V3(-14, 0, 37); p.chest = new V3(15, 0, 19); p.head = new V3(24, 0, 34); p.headPitch = 0.2f;
        p.fl = new V3(35, 6, 5); p.fr = new V3(35, -6, 5); p.tailUp = 1.2f; p.tailCurl = 0.1f;
    }
}
