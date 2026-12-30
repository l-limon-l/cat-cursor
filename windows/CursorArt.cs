using System.Drawing;
using System.Drawing.Drawing2D;

static class CursorArt
{
    public static Bitmap Picture(CursorMark mark)
    {
        var image = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(image)) Paint(g, mark, 32, 2.7f);
        return image;
    }

    public static void Paint(Graphics g, CursorMark mark, float middle, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(middle, middle);
        g.ScaleTransform(scale, scale);
        using (var shape = new GraphicsPath())
        using (var border = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var ink = new Pen(Color.FromArgb(52, 52, 56), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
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
}
