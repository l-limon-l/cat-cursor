using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

/// Position the visible character in physical desktop pixels. The transparent
/// margins of the overlay can extend off screen. A shared edge is not a wall.
sealed class DisplayArea
{
    readonly List<Rectangle> regions;

    public static DisplayArea Current() => new DisplayArea(Screen.AllScreens.Select(s => s.Bounds).ToArray());

    public DisplayArea(params Rectangle[] screens)
    {
        regions = new List<Rectangle>(screens);
        foreach (var a in screens) foreach (var b in screens)
        {
            // Only the overlapping strip of two staggered monitors is traversable.
            if (a.Right == b.Left) regions.Add(Rectangle.FromLTRB(a.Left, Math.Max(a.Top, b.Top), b.Right, Math.Min(a.Bottom, b.Bottom)));
            if (a.Bottom == b.Top) regions.Add(Rectangle.FromLTRB(Math.Max(a.Left, b.Left), a.Top, Math.Min(a.Right, b.Right), b.Bottom));
        }
    }

    public int EdgeFacing(Native.POINT mouse, double scale)
    {
        int space = (int)Math.Ceiling(115 * scale);
        bool left = false, right = false;
        foreach (var r in regions)
        {
            if (!r.Contains(mouse.x, mouse.y)) continue;
            left |= mouse.x - r.Left > space;
            right |= r.Right - mouse.x > space;
        }
        return left == right ? 0 : left ? 1 : -1;
    }

    public P2 Place(Follower cat, Style style, double dpi, out RigFrame frame)
    {
        frame = Still.Frame(cat.anim, style);
        var raw = new P2(cat.pos.x * dpi, -cat.pos.y * dpi);
        double scale = dpi * cat.size * cat.shrink;
        bool picture = style.animal == Animal.picture;
        if (!cat.anim.act.IsTap()) return Fit(raw, scale, frame, picture);
        var press = cat.TapSpot;
        var anchor = new Point((int)Math.Round(press.x * dpi), (int)Math.Round(-press.y * dpi));
        var feet = Fit(raw, scale, frame, picture, anchor);
        V2 Impact() => new V2(Rig.OriginX + (float)((anchor.X - feet.x) / scale),
                              Rig.OriginY + (float)((feet.y - anchor.Y) / scale));
        if (picture || feet.x == raw.x && feet.y == raw.y)
        {
            frame.impact = Impact();
            return feet;
        }

        var a = cat.anim;
        Pose pose = a.pose;
        float side = M.cos(a.heading) < 0 ? -1 : 1;
        float height = (float)((feet.y - anchor.Y) / scale);
        float swing = M.smooth(a.t / 0.145f) * (1 - M.smooth((a.t - 0.25f) / 0.13f));
        float up = M.smooth((height - 5) / 50) * swing;
        float aside = M.smooth((height + 8) / 28) * (1 - M.smooth((height - 36) / 43)) * swing;
        float heading = a.heading + M.wrapAngle((side > 0 ? -0.55f : -M.PI + 0.55f) - a.heading) * up;
        RigFrame Build() => Rig.Build(pose, style, heading, a.eyes, -1, a.time, wind: a.wind);
        if (up > 0 || aside > 0)
        {
            pose.RearUp(side, up);
            // At eye level, leave a clear path past the cheek.
            pose.head.x -= 6 * aside;
            frame = Build();
            float offset = 33 + aside * 13;
            var stance = new P2(raw.x + (anchor.X - side * offset * scale - raw.x) * M.max(aside, up), raw.y);
            feet = Fit(stance, scale, frame, false, anchor, up);
        }
        float reach = M.max(cat.Plant, up * M.smooth((a.t - 0.035f) / 0.12f) * (1 - M.smooth((a.t - 0.23f) / 0.105f)));
        if (reach > 0)
        {
            var mark = Impact();
            pose = Rig.Reach(pose, heading, a.act, mark.x - Rig.OriginX - 2 * side, mark.y - Rig.OriginY - 4 * up, reach);
            frame = Build();
            if (cat.Contact.HasValue) frame.paw = mark;
        }
        frame.impact = Impact();
        return feet;
    }

    public P2 Fit(P2 feet, double scale, RigFrame frame, bool picture, Point? anchor = null, float up = 0)
    {
        // A stable minimum footprint prevents breathing and footsteps moving the whole
        // overlay. Extend it for long tails, ears, accessories and unusual poses.
        double left = 51 - 20 * up, right = left, top = 96 - 32 * up, bottom = 21;
        if (picture) { left = right = 74; top = 112; bottom = 32; }
        else
        {
            double pad = frame.u.p1.y + 5;
            void Include(V4 p)
            {
                double r = p.w + pad, x = p.x - Rig.OriginX, y = p.y - Rig.OriginY;
                left = Math.Max(left, r - x); right = Math.Max(right, r + x);
                top = Math.Max(top, r + y); bottom = Math.Max(bottom, r - y);
            }
            foreach (var bone in frame.prims) { Include(bone.a); Include(bone.b); }
        }
        double best = double.PositiveInfinity;
        var result = feet;
        foreach (var r in regions)
        {
            if (anchor is Point p && !r.Contains(p)) continue;
            double l = r.Left + scale * left, t = r.Top + scale * top;
            double h = r.Right - scale * right, b = r.Bottom - scale * bottom;
            if (h < l || b < t) continue;
            double x = Math.Max(l, Math.Min(h, feet.x)), y = Math.Max(t, Math.Min(b, feet.y));
            double distance = (x - feet.x) * (x - feet.x) + (y - feet.y) * (y - feet.y);
            if (distance == 0) return feet;
            if (distance < best) { best = distance; result = new P2(x, y); }
        }
        return anchor.HasValue && double.IsInfinity(best) ? Fit(feet, scale, frame, picture) : result;
    }
}
