using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

/// Sparks stay in screen space while the character moves. The editor scrolls the
/// same simulation past a stationary runner. All distances scale with the pet.
sealed class Powers
{
    enum Kind { bolt, flame, snow, rock, smoke, star, ring }
    struct Bit
    {
        public Kind kind;
        public float x, y, dx, dy, age, life, radius, floor, turn;
        public Color tint;
    }
    const int Limit = 144;
    readonly List<Bit> bits = new List<Bit>(Limit);
    readonly Random random = new Random(123);
    Power power;
    float k, x, y, carry, zig, upper, lower;
    Color main, second;
    bool anchored, pressed;
    public int Count => bits.Count;
    float R(float a, float b) => a + (b - a) * (float)random.NextDouble();

    public void Clear()
    {
        bits.Clear(); carry = zig = upper = lower = 0; anchored = pressed = false;
    }

    void Add(Kind kind, float px, float py, float dx, float dy, float r, float life, Color color)
    {
        if (bits.Count == Limit) bits.RemoveAt(0);
        bits.Add(new Bit { kind = kind, x = px, y = py, dx = dx * k, dy = dy * k,
            life = life, radius = r * k, floor = Math.Max(py, y), tint = color, turn = R(-1, 1) });
    }

    void Emit(float px, float py, float vx, float vy, bool burst)
    {
        float u = R(0, 1);
        switch (power)
        {
            case Power.fire:
                Add(Kind.flame, px, py, vx, vy - R(55, 115), u < .18f ? R(1, 3) : R(5, 10), R(.4f, .72f), u < .32f ? second : main);
                break;
            case Power.ice:
                if (!burst && u < .28f) Add(Kind.smoke, px, y, 0, -5, 5, .66f, Color.AliceBlue);
                else Add(Kind.snow, px, py, vx, vy + 15, R(3, 8), R(.6f, 1.05f), main);
                break;
            case Power.quake:
                if (!burst && u < .55f) Add(Kind.smoke, px, y, vx, -18, 6, .53f, Color.Tan);
                else Add(Kind.rock, px, burst ? py : y - 3 * k, vx * 1.5f, -R(70, 155) - Math.Abs(vy), R(3, 7), .76f, u < .74f ? main : second);
                break;
            case Power.shadow:
                Add(Kind.smoke, px, py, vx, vy - R(10, 54), R(4, 10), R(.42f, .82f), u < .45f ? main : second);
                break;
            case Power.stars:
                Add(Kind.star, px, py, vx, vy, R(5, 12), R(.52f, .95f), u < .6f ? main : second);
                break;
        }
    }

    void Burst(P2 at, bool both)
    {
        float px = (float)at.x, py = (float)at.y, size = both ? 1.4f : 1;
        Add(Kind.ring, px, py, 0, 0, size * 29, .27f, main);
        for (int i = 0; i < 10; i++)
        {
            float a = i * .628319f + R(-.15f, .15f), vx = M.cos(a) * size, vy = M.sin(a) * size;
            if (power == Power.lightning)
            {
                float r = R(19, 37), mx = vx * r * .55f - vy * 6, my = vy * r * .55f + vx * 6;
                Add(Kind.bolt, px, py, mx, my, 1, .25f, main);
                Add(Kind.bolt, px + mx*k, py + my*k, vx*r - mx, vy*r - my, 1, .25f, main);
            }
            else Emit(px, py, vx * 125, vy * 125, true);
        }
    }

    public void Step(double dt, Style style, Act act, P2 feet, double scale, P2? hit = null, P2 drift = default)
    {
        var next = style.animal == Animal.picture ? Power.none : style.hero;
        if (power != next || Math.Abs(k - scale) > .2) Clear();
        power = next; k = (float)scale;
        if (power == Power.none) return;

        float d = (float)dt, damp = (float)Math.Exp(-2.2 * dt), sx = (float)drift.x * d, sy = (float)drift.y * d;
        float ox = x + sx, oy = y + sy;
        x = (float)feet.x; y = (float)feet.y;
        float dx = x - ox, dy = y - oy, dist = (float)M.hypot(dx, dy);
        if (dist > 450) Clear();  // discontinuity between displays
        int n = 0;
        for (int i = 0; i < bits.Count; i++)
        {
            var b = bits[i]; b.age += d;
            if (b.age >= b.life) continue;
            b.x += sx; b.y += sy; b.floor += sy;
            if (b.kind != Kind.bolt)
            {
                b.x += b.dx * d; b.y += b.dy * d; b.dx *= damp;
                if (b.kind == Kind.rock)
                {
                    b.dy += 460 * k * d;
                    if (b.y > b.floor) { b.y = b.floor; b.dy *= -.35f; b.dx *= .6f; }
                }
                else b.dy *= damp;
            }
            bits[n++] = b;
        }
        bits.RemoveRange(n, bits.Count - n);
        bool fast = anchored && (act == Act.run || (act == Act.drag || act == Act.walk) && dist > 170 * d * k);
        anchored = true;
        bool tap = hit.HasValue && !pressed;
        pressed = hit.HasValue;
        if (!fast && !tap) { carry = zig = upper = lower = 0; return; }
        main = Style.Rgb(style.accent); second = Style.Rgb(style.accessoryColor);

        // Fixed spacing along the actual path keeps density independent of frame rate.
        if (fast && dist > 0)
        {
            float spacing = k * (power == Power.lightning ? 14 : power == Power.fire ? 3.2f : power == Power.shadow ? 4.5f : 7);
            spacing = Math.Max(spacing, dist / 16);
            float at = -carry;
            while (at + spacing <= dist)
            {
                float px = ox + dx * (at + spacing) / dist, py = oy + dy * (at + spacing) / dist;
                if (power == Power.lightning)
                {
                    float ax = ox + dx * at / dist, ay = oy + dy * at / dist - 30 * k;
                    py -= 30 * k;
                    // Offset each strand across the path so vertical runs spark too.
                    void Strand(ref float previous, float nextOffset, float radius, float life, Color tint)
                    {
                        float nx = -dy / dist, ny = dx / dist, difference = nextOffset - previous;
                        Add(Kind.bolt, ax + nx*previous*k, ay + ny*previous*k,
                            (px - ax)/k + nx*difference, (py - ay)/k + ny*difference, radius, life, tint);
                        previous = nextOffset;
                    }
                    Strand(ref upper, R(-22, -2), .95f, .39f, main);
                    Strand(ref lower, R(2, 22), 1, .36f, second);
                    Strand(ref zig, R(-10, 10), 1.5f, .42f, main);
                    if (R(0, 1) < .23f) Add(Kind.bolt, px, py, R(-16, 16), R(-22, 22), .85f, .21f, second);
                }
                else Emit(px + R(-6, 6) * k, py - R(8, 45) * k, R(-18, 18), R(-15, 15), false);
                at += spacing;
            }
            carry = dist - at;
        }
        if (tap) Burst(hit.Value, act == Act.bothPaws);
    }

    public Rectangle Bounds()
    {
        if (bits.Count == 0) return Rectangle.Empty;
        float left = float.MaxValue, right = float.MinValue, top = left, bottom = right;
        foreach (var b in bits)
        {
            float r = b.kind == Kind.bolt ? Math.Max(Math.Abs(b.dx), Math.Abs(b.dy)) + k * 5 : b.radius * 2.6f;
            left = Math.Min(left, b.x-r); top = Math.Min(top, b.y-r);
            right = Math.Max(right, b.x+r); bottom = Math.Max(bottom, b.y+r);
        }
        return new Rectangle((int)Math.Floor(left)-1, (int)Math.Floor(top)-1,
            64 * (int)Math.Ceiling((right-left+3)/64), 64 * (int)Math.Ceiling((bottom-top+3)/64));
    }

    public void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Color.White) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var brush = new SolidBrush(Color.White))
        using (var flame = power == Power.fire ? new GraphicsPath() : null)
        {
            if (flame != null)
            {
                flame.AddBezier(0,-1.6f, .35f,-1.1f, 1,-.48f, 1,0);
                flame.AddArc(-1,-1,2,2,0,180);
                flame.AddBezier(-1,0, -1,-.48f, -.35f,-1.1f, 0,-1.6f);
                flame.CloseFigure();
            }
            foreach (var b in bits)
            {
                float t = b.age / b.life, fade = 1 - t*t, r = b.radius * (1 - .6f*t);
                Color Tint(Color c, float alpha) => Color.FromArgb((int)(255 * alpha * fade), c);
                if (b.kind == Kind.bolt)
                {
                    void Arc(float scale, Color c)
                    {
                        pen.Width = Math.Max(.6f, scale*r); pen.Color = c;
                        g.DrawLine(pen, b.x, b.y, b.x + b.dx, b.y + b.dy);
                    }
                    Arc(6, Tint(b.tint, .16f)); Arc(3, Tint(b.tint, .9f)); Arc(1.2f, Tint(Color.White, .95f));
                    continue;
                }
                var state = g.Save();
                g.TranslateTransform(b.x, b.y);
                void Disk(float radius, Color c, float sy = 0)
                {
                    brush.Color = c; g.FillEllipse(brush, -radius, sy-radius, 2*radius, 2*radius);
                }
                switch (b.kind)
                {
                    case Kind.flame:
                        g.RotateTransform(b.turn * 14);
                        g.ScaleTransform(r, r);
                        Disk(1.5f, Tint(b.tint, .09f));
                        brush.Color = Tint(b.tint, .98f);
                        g.FillPath(brush, flame);
                        Disk(.62f, Tint(Color.FromArgb(255, 184, 67), .92f), .13f);
                        Disk(.35f, Tint(Color.FromArgb(255, 248, 175), .96f), .17f);
                        break;
                    case Kind.star:
                        g.RotateTransform(b.turn * (20 + t*50));
                        Disk(1.1f*r, Tint(b.tint, .07f));
                        brush.Color = Tint(b.tint, 1);
                        float p = r * .28f;
                        g.FillPolygon(brush, new[] { new PointF(0,-r), new PointF(p,-p), new PointF(.8f*r,0), new PointF(p,p),
                            new PointF(0,r), new PointF(-p,p), new PointF(-.8f*r,0), new PointF(-p,-p) });
                        Disk(.23f*r, Tint(Color.White, .95f));
                        break;
                    case Kind.snow:
                        g.RotateTransform(b.turn * (45 + 90*t));
                        Disk(1.4f*r, Tint(b.tint, .24f));
                        for (int i = 0; i < 3; i++)
                        {
                            pen.Width = Math.Max(1, .5f*r); pen.Color = Tint(b.tint, .95f); g.DrawLine(pen, -r, 0, r, 0);
                            pen.Width *= .44f; pen.Color = Tint(Color.White, 1); g.DrawLine(pen, -r, 0, r, 0);
                            g.RotateTransform(60);
                        }
                        break;
                    case Kind.rock:
                        g.RotateTransform(b.turn * (35 + 195*t));
                        brush.Color = Tint(b.tint, 1);
                        g.FillPolygon(brush, new[] { new PointF(-r, 0), new PointF(-.3f*r,-r), new PointF(r,-.5f*r), new PointF(.8f*r,r), new PointF(-.6f*r,.85f*r) });
                        brush.Color = Tint(Color.Black, .33f);
                        g.FillPolygon(brush, new[] { new PointF(-r, 0), new PointF(.6f*r,-.1f*r), new PointF(.8f*r,r), new PointF(-.6f*r,.85f*r) });
                        break;
                    case Kind.smoke:
                        r = b.radius * (1 + .9f*t);
                        Disk(1.25f*r, Tint(b.tint, .16f)); Disk(r, Tint(b.tint, .32f));
                        break;
                    case Kind.ring:
                        r = b.radius * (1 - (1-t)*(1-t));
                        pen.Color = Tint(b.tint, .85f); pen.Width = k * (2.5f-2*t);
                        if (r > 0) g.DrawEllipse(pen, -r, -r, 2*r, 2*r);
                        break;
                }
                g.Restore(state);
            }
        }
    }
}
