using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Rounded-rectangle drawing helpers.</summary>
public static class PaintHelper
{
    public static GraphicsPath RoundedPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
        if (diameter <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        var arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
        path.AddArc(arc, 180, 90);
        arc.X = rect.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = rect.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = rect.X;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Color color, RectangleF rect, float radius)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }
        using GraphicsPath path = RoundedPath(rect, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics g, Color color, RectangleF rect, float radius, float width = 1f)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }
        using GraphicsPath path = RoundedPath(rect, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }
}
