using System.Drawing.Drawing2D;

namespace WinTweakerNet.UI.Controls;

/// <summary>Rounded card container with a border, usable as an auto-sizing list or as a fill panel.</summary>
public class CardPanel : TableLayoutPanel
{
    public int CornerRadius { get; set; } = 14;
    public Color FillColor { get; set; } = Theme.Card;
    public Color BorderColor { get; set; } = Theme.Border;

    public CardPanel(Color parentBack, Padding? padding = null, bool fill = false)
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = parentBack;
        Margin = Padding.Empty;
        Padding = padding ?? Padding.Empty;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        if (fill)
        {
            RowCount = 1;
            RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Dock = DockStyle.Fill;
            AutoSize = false;
        }
        else
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;
        }
    }

    /// <summary>Add a control as a new auto-sized row (auto-size card mode).</summary>
    public int AddRow(Control control)
    {
        int row = RowCount;
        RowCount = row + 1;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(control, 0, row);
        return row;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        PaintHelper.FillRounded(g, FillColor, rect, CornerRadius);
        PaintHelper.DrawRounded(g, BorderColor, rect, CornerRadius);
        base.OnPaint(e);
    }
}
