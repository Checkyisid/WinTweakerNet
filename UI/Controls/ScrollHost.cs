namespace WinTweakerNet.UI.Controls;

/// <summary>Vertically scrollable surface whose content auto-sizes to its height.</summary>
public sealed class ScrollHost : Panel
{
    public TableLayoutPanel Content { get; }

    public ScrollHost()
    {
        AutoScroll = true;
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        Margin = Padding.Empty;
        Padding = Padding.Empty;

        Content = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(14, 14, 14, 16)
        };
        Content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Controls.Add(Content);
    }

    public int AddRow(Control control)
    {
        int row = Content.RowCount;
        Content.RowCount = row + 1;
        Content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Content.Controls.Add(control, 0, row);
        return row;
    }

    public static Panel Spacer(int height)
    {
        return new Panel
        {
            Height = height,
            BackColor = Theme.Bg,
            Margin = Padding.Empty,
            TabStop = false
        };
    }
}
