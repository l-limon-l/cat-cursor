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
        var mark = new V2(Rig.OriginX + (float)((anchor.X - feet.x) / scale),
                          Rig.OriginY + (float)((feet.y - anchor.Y) / scale));
        // Keep the regular sideways tap for high clicks. Even near a corner
        // a low target can still be reached horizontally along the ground.
        if (!picture && cat.Plant > 0 && mark.y <= Rig.OriginY + 5 && (feet.x != raw.x || feet.y < raw.y))
        {
            var a = cat.anim;
            float side = M.cos(a.heading) < 0 ? -1 : 1;
            var pose = Rig.Reach(a.pose, a.heading, a.act, mark.x - Rig.OriginX - 2 * side, mark.y - Rig.OriginY, cat.Plant);
            frame = Rig.Build(pose, style, a.heading, a.eyes, -1, a.time, wind: a.wind);
            if (cat.Contact.HasValue) frame.paw = mark;
        }
        frame.impact = mark;
        return feet;
    }

    public P2 Fit(P2 feet, double scale, RigFrame frame, bool picture, Point? anchor = null)
    {
        // A stable minimum footprint prevents breathing and footsteps moving the whole
        // overlay. Extend it for long tails, ears, accessories and unusual poses.
        double left = 51, right = left, top = 96, bottom = 21;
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
