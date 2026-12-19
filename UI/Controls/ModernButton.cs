using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Flat owner-drawn button with rounded corners and hover/pressed states.</summary>
public sealed class ModernButton : Button
{
    public enum ButtonVariant
    {
        Primary,
        Secondary,
        Danger
    }

    private bool _hover;
    private bool _pressed;
    private bool _fitting;

    public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;

    public ModernButton()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = Theme.BodyBold;
        Height = 34;
        Width = 140;
        Margin = Padding.Empty;
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        TabStop = true;
    }

    public ModernButton(string text, ButtonVariant variant, int width) : this()
    {
        Text = text;
        Variant = variant;
        Width = width;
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
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        if (!Enabled)
        {
            _hover = false;
            _pressed = false;
        }
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        FitToText();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitToText();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitToText();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color back;
        Color fore;
        if (!Enabled)
        {
            back = Theme.CardHover;
            fore = Theme.Muted;
        }
        else
        {
            switch (Variant)
            {
                case ButtonVariant.Primary:
                    back = _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent;
                    fore = Color.White;
                    break;
                case ButtonVariant.Danger:
                    back = _pressed ? Theme.DangerPressed : _hover ? Theme.DangerHover : Theme.Danger;
                    fore = Color.White;
                    break;
                default:
                    back = _pressed ? Theme.SecondaryPressed : _hover ? Theme.SecondaryHover : Theme.CardHover;
                    fore = Theme.Text;
                    break;
            }
        }

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        PaintHelper.FillRounded(g, back, rect, 9f);
        TextRenderer.DrawText(
            g, Text, Font, ClientRectangle, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Focused && Enabled && ShowFocusCues)
        {
            var ring = new RectangleF(2.5f, 2.5f, Width - 6f, Height - 6f);
            PaintHelper.DrawRounded(g, Color.FromArgb(165, fore), ring, 6.5f, 1.2f);
        }
    }

    private void FitToText()
    {
        if (_fitting)
        {
            return;
        }
        _fitting = true;
        try
        {
            int needed = TextRenderer.MeasureText(
                Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 28;
            if (needed > Width)
            {
                Width = needed;
            }
        }
        finally
        {
            _fitting = false;
        }
    }
}
