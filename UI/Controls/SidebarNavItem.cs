using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Sidebar navigation entry with a Fluent/MDL2 glyph and Windows 11 style selection.</summary>
public sealed class SidebarNavItem : Control
{
    private bool _hover;
    private bool _selected;

    public event EventHandler? Activated;

    public string Glyph { get; }

    public SidebarNavItem(string text, string glyph)
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        Text = text;
        Glyph = glyph;
        Height = 44;
        Dock = DockStyle.Top;
        BackColor = Theme.Header;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }
            _selected = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnClick(EventArgs e)
    {
        Activated?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(10f, 2f, Width - 20f, Height - 4f);
        if (_selected)
        {
            PaintHelper.FillRounded(g, Theme.NavSelected, rect, 8f);
            using var brush = new SolidBrush(Theme.Accent);
            g.FillRoundedRectangle(brush, 10f, Height / 2f - 9f, 3f, 18f, 1.5f);
        }
        else if (_hover)
        {
            PaintHelper.FillRounded(g, Theme.NavHover, rect, 8f);
        }

        Color fore = _selected ? Theme.Text : _hover ? Theme.Text : Theme.Muted;
        Color glyphColor = _selected ? Theme.Accent : fore;

        var glyphRect = new Rectangle(22, 0, 28, Height);
        TextRenderer.DrawText(
            g, Glyph, Theme.Icon, glyphRect, glyphColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

        var textRect = new Rectangle(56, 0, Width - 56 - 12, Height);
        TextRenderer.DrawText(
            g, Text, _selected ? Theme.BodyBold : Theme.Body, textRect, fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    public void SetSelectedSilently(bool value)
    {
        if (_selected == value)
        {
            return;
        }
        _selected = value;
        Invalidate();
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, float x, float y, float width, float height, float radius)
    {
        using var path = PaintHelper.RoundedPath(new RectangleF(x, y, width, height), radius);
        g.FillPath(brush, path);
    }
}
