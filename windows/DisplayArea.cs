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

    public P2 Fit(P2 feet, double scale, RigFrame frame, bool picture)
    {
        // A stable minimum footprint prevents breathing and footsteps moving the whole
        // overlay. Extend it for long tails, ears, accessories and unusual poses.
        double left = 51, right = 51, top = 96, bottom = 21;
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
            double l = r.Left + scale * left, t = r.Top + scale * top;
            double h = r.Right - scale * right, b = r.Bottom - scale * bottom;
            if (h < l || b < t) continue;
            double x = Math.Max(l, Math.Min(h, feet.x)), y = Math.Max(t, Math.Min(b, feet.y));
            double distance = (x - feet.x) * (x - feet.x) + (y - feet.y) * (y - feet.y);
            if (distance == 0) return feet;
            if (distance < best) { best = distance; result = new P2(x, y); }
        }
        return result;
    }
}
