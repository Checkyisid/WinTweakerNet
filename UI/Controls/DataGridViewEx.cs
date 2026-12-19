namespace WinTweakerNet.UI.Controls;

/// <summary>Dark, double-buffered DataGridView configured to look like the original tables.</summary>
public sealed class DataGridViewEx : DataGridView
{
    public DataGridViewEx()
    {
        DoubleBuffered = true;
        BackgroundColor = Theme.Bg;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        GridColor = Theme.Border;
        EnableHeadersVisualStyles = false;
        RowHeadersVisible = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        AllowUserToResizeColumns = false;
        AllowUserToOrderColumns = false;
        ReadOnly = true;
        MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        AutoGenerateColumns = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = 34;
        RowTemplate.Height = 31;
        ScrollBars = ScrollBars.Both;
        ShowCellErrors = false;
        ShowRowErrors = false;
        ShowEditingIcon = false;
        StandardTab = true;
        Margin = Padding.Empty;
        Dock = DockStyle.Fill;
        Font = Theme.Body;

        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.CardHover,
            ForeColor = Theme.Muted,
            SelectionBackColor = Theme.CardHover,
            SelectionForeColor = Theme.Muted,
            Font = Theme.SmallBold,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 8, 0),
            WrapMode = DataGridViewTriState.False
        };

        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            SelectionBackColor = Theme.Accent,
            SelectionForeColor = Color.White,
            Font = Theme.Body,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 8, 0),
            WrapMode = DataGridViewTriState.False
        };
    }

    /// <summary>Create a fixed-width column that does not take part in user sorting.</summary>
    public static DataGridViewTextBoxColumn MakeColumn(string name, string header, int width, int minWidth, DataGridViewContentAlignment alignment, bool fill = false)
    {
        var column = new DataGridViewTextBoxColumn
        {
            Name = name,
            HeaderText = header,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            Width = width,
            MinimumWidth = minWidth,
            AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = alignment }
        };
        if (fill)
        {
            column.FillWeight = 100f;
        }
        return column;
    }
}
