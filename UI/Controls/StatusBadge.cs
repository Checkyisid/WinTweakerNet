using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

public enum BadgeKind
{
    Success,
    Danger,
    Warning,
    Info,
    Off
}

/// <summary>Small pill-shaped status label.</summary>
public sealed class StatusBadge : Control
{
    private string _text = string.Empty;
    private BadgeKind _kind = BadgeKind.Info;

    public StatusBadge()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        Font = Theme.SmallBold;
        TabStop = false;
        Height = 24;
        Width = 24;
    }

    public BadgeKind Kind => _kind;

    public string BadgeText => _text;

    public void Set(string text, BadgeKind kind)
    {
        _text = text;
        _kind = kind;
        Size measured = TextRenderer.MeasureText(text, Font);
        int width = Math.Max(24, measured.Width + 22);
        if (Width != width || Height != 24)
        {
            Size = new Size(width, 24);
        }
        Invalidate();
    }

    private (Color Fore, Color Back) Colors()
    {
        return _kind switch
        {
            BadgeKind.Success => (Theme.Success, Theme.BadgeAdminBg),
            BadgeKind.Danger => (Theme.Danger, Theme.BadgeUserBg),
            BadgeKind.Warning => (Theme.Warning, Theme.BadgeWarningBg),
            _ => (Theme.Muted, Theme.CardHover)
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        (Color fore, Color back) = Colors();
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Height / 2f;
        PaintHelper.FillRounded(g, back, rect, radius);
        PaintHelper.DrawRounded(g, fore, rect, radius);
        TextRenderer.DrawText(
            g, _text, Font, ClientRectangle, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}
