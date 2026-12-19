using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Two-or-more option segmented button.</summary>
public sealed class SegmentedControl : Control
{
    private string[] _options = Array.Empty<string>();
    private int _selectedIndex;
    private int _hoverIndex = -1;

    public event EventHandler? SelectionChanged;

    public SegmentedControl()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        Font = Theme.SmallBold;
        Height = 32;
        Cursor = Cursors.Hand;
        TabStop = false;
        BackColor = Theme.Bg;
    }

    public string[] Options
    {
        get => _options;
        set
        {
            _options = value ?? Array.Empty<string>();
            if (_selectedIndex >= _options.Length)
            {
                _selectedIndex = Math.Max(0, _options.Length - 1);
            }
            Invalidate();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = Math.Clamp(value, 0, Math.Max(0, _options.Length - 1));
            if (_selectedIndex == index)
            {
                return;
            }
            _selectedIndex = index;
            Invalidate();
        }
    }

    private RectangleF SegmentRect(int index)
    {
        int count = Math.Max(1, _options.Length);
        float available = Width - 6f;
        float segmentWidth = available / count;
        return new RectangleF(3f + index * segmentWidth, 3f, segmentWidth, Height - 6f);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = HitTest(e.Location);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            int index = HitTest(mevent.Location);
            if (index >= 0 && index != _selectedIndex)
            {
                _selectedIndex = index;
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        base.OnMouseDown(mevent);
    }

    private int HitTest(Point point)
    {
        for (int i = 0; i < _options.Length; i++)
        {
            if (SegmentRect(i).Contains(point))
            {
                return i;
            }
        }
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var container = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        PaintHelper.FillRounded(g, Theme.Surface, container, 9f);
        PaintHelper.DrawRounded(g, Theme.Border, container, 9f);

        for (int i = 0; i < _options.Length; i++)
        {
            RectangleF rect = SegmentRect(i);
            Color fill;
            if (i == _selectedIndex)
            {
                fill = _hoverIndex == i ? Theme.AccentHover : Theme.Accent;
            }
            else
            {
                fill = _hoverIndex == i ? Theme.Border : Theme.CardHover;
            }
            PaintHelper.FillRounded(g, fill, rect, 6.5f);
            TextRenderer.DrawText(
                g, _options[i], Font, Rectangle.Round(rect), Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
