using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>iOS-style animated-free toggle switch drawn with GDI+.</summary>
public sealed class ToggleSwitch : Control
{
    private bool _checked;

    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        Size = new Size(44, 24);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
            {
                return;
            }
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Change the visual state without raising <see cref="CheckedChanged"/>.</summary>
    public void SetCheckedSilently(bool value)
    {
        if (_checked == value)
        {
            return;
        }
        _checked = value;
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        if (Enabled)
        {
            Checked = !Checked;
        }
        base.OnClick(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float alpha = Enabled ? 1f : 0.45f;
        var track = new RectangleF(0.5f, (Height - 23f) / 2f + 0.5f, Width - 1.5f, 23f - 1f);
        Color trackColor = _checked ? Theme.Success : Theme.SwitchOff;
        Color borderColor = _checked ? Theme.Success : Theme.SwitchBorder;
        PaintHelper.FillRounded(g, WithAlpha(trackColor, alpha), track, track.Height / 2f);
        PaintHelper.DrawRounded(g, WithAlpha(borderColor, alpha), track, track.Height / 2f);

        float knobSize = 17f;
        float knobX = _checked ? track.Right - knobSize - 3f : track.X + 3f;
        float knobY = track.Y + (track.Height - knobSize) / 2f;
        using var knob = new SolidBrush(WithAlpha(Theme.SwitchKnob, alpha));
        g.FillEllipse(knob, knobX, knobY, knobSize, knobSize);
    }

    private static Color WithAlpha(Color color, float alpha)
        => Color.FromArgb((int)Math.Round(255 * alpha), color.R, color.G, color.B);
}
