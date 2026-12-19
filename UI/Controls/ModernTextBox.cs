using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Rounded single-line text box with placeholder support.</summary>
public sealed class ModernTextBox : Panel
{
    private readonly TextBox _box;
    private bool _focused;

    public ModernTextBox()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Bg;
        Height = 34;
        Margin = Padding.Empty;
        Padding = new Padding(11, 8, 11, 7);

        _box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Input,
            ForeColor = Theme.Text,
            Font = Theme.Body,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            TabIndex = 0
        };
        _box.TextChanged += (_, e) => OnTextChanged(e);
        _box.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _box.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(_box);
    }

    [Browsable(true)]
    [AllowNull]
    public override string Text
    {
        get => _box.Text;
        set
        {
            string text = value ?? string.Empty;
            if (_box.Text != text)
            {
                _box.Text = text;
            }
        }
    }

    public string PlaceholderText
    {
        get => _box.PlaceholderText;
        set => _box.PlaceholderText = value;
    }

    public bool ReadOnly
    {
        get => _box.ReadOnly;
        set => _box.ReadOnly = value;
    }

    public TextBox InnerTextBox => _box;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        PaintHelper.FillRounded(g, Theme.Input, rect, 9f);
        PaintHelper.DrawRounded(g, _focused ? Theme.Accent : Theme.Border, rect, 9f);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }
}

/// <summary>Rounded read-only multiline text area used for scan results.</summary>
public sealed class RoundedTextArea : Panel
{
    private readonly TextBox _box;

    public RoundedTextArea()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Card;
        Margin = Padding.Empty;
        Padding = new Padding(10, 8, 10, 8);

        _box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            Font = Theme.Body,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            TabStop = false
        };
        Controls.Add(_box);
    }

    public void SetText(string text)
    {
        _box.Text = text;
        _box.SelectionStart = 0;
        _box.SelectionLength = 0;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        PaintHelper.FillRounded(g, Theme.Bg, rect, 10f);
        PaintHelper.DrawRounded(g, Theme.Border, rect, 10f);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }
}
