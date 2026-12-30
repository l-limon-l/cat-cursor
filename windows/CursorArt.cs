using System.Drawing;
using System.Drawing.Drawing2D;

// Shared cursor IDs from WinUser.h. Windows chooses the role at the point
// of use, including when the pointer stays still while a window changes.
enum PointerRole : uint
{
    Arrow = 32512, Starting = 32650, Link = 32649, Text = 32513,
    Wait = 32514, Blocked = 32648, Precision = 32515, Move = 32646,
    Horizontal = 32644, Vertical = 32645, DownRight = 32642, UpRight = 32643
}

static class CursorArt
{
    public static Bitmap Picture(CursorMark mark, PointerRole role = PointerRole.Arrow)
    {
        var image = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(image)) Paint(g, mark, 32, 2.7f, role);
        return image;
    }

    public static void Paint(Graphics g, CursorMark mark, float middle, float scale, PointerRole role)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(middle, middle);
        g.ScaleTransform(scale, scale);
        using (var shape = new GraphicsPath())
        using (var border = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var ink = new Pen(Color.FromArgb(52, 52, 56), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (mark == CursorMark.dot && role != PointerRole.Arrow)
            {
                PaintRole(g, role, shape, border, ink);
                return;
            }
            switch (mark)
            {
                case CursorMark.ring: shape.AddEllipse(-6, -6, 12, 12); break;
                case CursorMark.cross:
                    shape.AddLine(-8, 0, 8, 0); shape.StartFigure(); shape.AddLine(0, -8, 0, 8);
                    break;
                case CursorMark.paw:
                    shape.AddEllipse(-4.8f, -2, 9.6f, 7.5f);
                    shape.AddEllipse(-8, -5, 3, 4); shape.AddEllipse(5, -5, 3, 4);
                    shape.AddEllipse(-4, -8, 3.5f, 4.5f); shape.AddEllipse(0.5f, -8, 3.5f, 4.5f);
                    break;
                default: shape.AddEllipse(-3, -3, 6, 6); break;
            }
            bool filled = mark == CursorMark.dot || mark == CursorMark.paw;
            if (filled) border.Width = mark == CursorMark.dot ? 3 : 2.2f;
            g.DrawPath(border, shape);
            if (filled) g.FillPath(ink.Brush, shape); else g.DrawPath(ink, shape);
        }
    }

    static void PaintRole(Graphics g, PointerRole role, GraphicsPath path, Pen border, Pen ink)
    {
        // The centre of every shape is the hotspot. Use a white silhouette
        // behind dark strokes so the cue works on light and dark surfaces.
        border.LineJoin = ink.LineJoin = LineJoin.Round;
        float radius = 2.25f;
        void Line(float x0, float y0, float x1, float y1)
        {
            path.StartFigure(); path.AddLine(x0, y0, x1, y1);
        }
        void Axis()
        {
            Line(-9, 0, 9, 0);
            foreach (int end in new[] { -1, 1 })
            {
                Line(6 * end, -3, 9 * end, 0);
                Line(6 * end, 3, 9 * end, 0);
            }
        }
        switch (role)
        {
            case PointerRole.Link:
                path.AddEllipse(-7, -7, 14, 14);
                ink.Color = Color.FromArgb(0, 90, 181);
                break;
            case PointerRole.Text:
                Line(0, -9, 0, 9); Line(-3, -9, 3, -9); Line(-3, 9, 3, 9);
                radius = 1.65f;
                break;
            case PointerRole.Wait:
            case PointerRole.Starting:
                bool busy = role == PointerRole.Wait;
                path.AddArc(-8, -8, 16, 16, -65, busy ? 290 : 155);
                if (busy) { Line(0, -4, 0, 0); Line(0, 0, 3, 2); }
                ink.Color = Color.FromArgb(23, 100, 184);
                break;
            case PointerRole.Blocked:
                path.AddEllipse(-8, -8, 16, 16); Line(-5.5f, -5.5f, 5.5f, 5.5f);
                ink.Color = Color.FromArgb(187, 41, 52); break;
            case PointerRole.Precision:
                Line(-9, 0, -4, 0); Line(4, 0, 9, 0); Line(0, -9, 0, -4); Line(0, 4, 0, 9);
                radius = 1.25f; break;
            case PointerRole.Move:
                Axis();
                using (var turn = new Matrix()) { turn.Rotate(90); path.Transform(turn); }
                Axis(); break;
            case PointerRole.Horizontal: Axis(); break;
            case PointerRole.Vertical: g.RotateTransform(90); Axis(); break;
            case PointerRole.DownRight: g.RotateTransform(45); Axis(); break;
            case PointerRole.UpRight: g.RotateTransform(-45); Axis(); break;
        }
        g.DrawPath(border, path);
        g.FillEllipse(border.Brush, -radius-1, -radius-1, 2*radius+2, 2*radius+2);
        g.DrawPath(ink, path);
        g.FillEllipse(ink.Brush, -radius, -radius, 2*radius, 2*radius);
    }
}
