using System.Globalization;
using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>Startup items from Run keys and Startup folders.</summary>
public sealed class StartupPage : PageBase
{
    private readonly ModernButton _refreshButton;
    private readonly ModernTextBox _searchBox;
    private readonly Label _countLabel;
    private readonly DataGridViewEx _grid = new();
    private readonly Label _detailsLabel;
    private readonly ModernButton _openButton;
    private readonly ModernButton _toggleButton;
    private readonly ModernButton _deleteButton;

    private readonly List<StartupItem> _all = new();
    private List<StartupItem> _visible = new();
    private StartupItem? _selected;
    private bool _refreshing;
    private bool _busy;
    private bool _rendering;
    private string _lastUpdated = string.Empty;

    public override string PageTitle => "Автозагрузка";

    public override string PageSubtitle =>
        "Программы из реестра и папок Startup. Отключение использует StartupApproved и не удаляет запись.";

    public StartupPage(MainForm host) : base(host)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Toolbar: search, count, refresh.
        var toolbar = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 14, 24, 10),
            Padding = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _searchBox = new ModernTextBox
        {
            PlaceholderText = "Поиск по имени, команде или источнику",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0)
        };
        _searchBox.TextChanged += (_, _) => Render();
        toolbar.Controls.Add(_searchBox, 0, 0);

        _countLabel = new Label
        {
            Text = "Элементов: —",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 12, 0),
            UseMnemonic = false
        };
        toolbar.Controls.Add(_countLabel, 1, 0);

        _refreshButton = new ModernButton("Обновить", ModernButton.ButtonVariant.Secondary, 120)
        {
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        _refreshButton.Click += (_, _) =>
        {
            if (!_refreshing && !_busy)
            {
                RefreshList(manual: true);
            }
        };
        toolbar.Controls.Add(_refreshButton, 2, 0);
        root.Controls.Add(toolbar, 0, 0);

        // Table.
        var tableCard = new CardPanel(Theme.Bg, new Padding(10), fill: true)
        {
            Margin = new Padding(24, 0, 24, 10)
        };
        _grid.Columns.Add(DataGridViewEx.MakeColumn("name", "Имя", 210, 120, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("command", "Команда / путь", 380, 180, DataGridViewContentAlignment.MiddleLeft, fill: true));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("source", "Источник", 110, 90, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("status", "Статус", 95, 85, DataGridViewContentAlignment.MiddleLeft));
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();
        tableCard.Controls.Add(_grid, 0, 0);
        root.Controls.Add(tableCard, 0, 1);

        // Footer.
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 4,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 0, 24, 14),
            Padding = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _detailsLabel = new Label
        {
            Text = "Элемент не выбран.",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0),
            UseMnemonic = false
        };
        footer.Controls.Add(_detailsLabel, 0, 0);

        _openButton = new ModernButton("Открыть расположение", ModernButton.ButtonVariant.Secondary, 190)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(12, 0, 8, 0)
        };
        _openButton.Click += (_, _) => OpenLocation();
        footer.Controls.Add(_openButton, 1, 0);

        _toggleButton = new ModernButton("Отключить", ModernButton.ButtonVariant.Primary, 130)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 8, 0)
        };
        _toggleButton.Click += (_, _) => ToggleSelected();
        footer.Controls.Add(_toggleButton, 2, 0);

        _deleteButton = new ModernButton("Удалить", ModernButton.ButtonVariant.Danger, 110)
        {
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _deleteButton.Click += (_, _) => DeleteSelected();
        footer.Controls.Add(_deleteButton, 3, 0);
        root.Controls.Add(footer, 0, 2);

        Controls.Add(root);
        UpdateDetails();
    }

    public override void OnActivated() => RefreshList(manual: false);

    // ------------------------------------------------------------------
    // Refresh and rendering
    // ------------------------------------------------------------------

    private void RefreshList(bool manual)
    {
        if (_refreshing || _busy)
        {
            return;
        }
        _refreshing = true;
        if (manual)
        {
            Host.SetStatus("Обновление автозагрузки…", StatusKind.Info);
            _refreshButton.Enabled = false;
        }

        Ui.RunAsync(this, () => (object?)Host.StartupManager.Items(), result => RefreshDone(result, manual));
    }

    private void RefreshDone(UiResult result, bool manual)
    {
        _refreshing = false;
        if (manual)
        {
            _refreshButton.Enabled = true;
        }

        if (!result.Ok)
        {
            _countLabel.Text = "Не удалось обновить";
            _countLabel.ForeColor = Theme.Danger;
            if (manual)
            {
                Host.SetStatus("Не удалось обновить автозагрузку", StatusKind.Error);
                Dialogs.Error(this, "Ошибка обновления", result.Error);
            }
            return;
        }

        _all.Clear();
        _all.AddRange((List<StartupItem>)result.Payload!);
        _lastUpdated = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Render();
        if (manual)
        {
            Host.SetStatus("Автозагрузка обновлена", StatusKind.Success);
        }
    }

    private void Render()
    {
        if (_rendering)
        {
            return;
        }

        string? selectedId = _selected?.Id;
        int firstDisplayed = -1;
        if (_grid.Rows.Count > 0)
        {
            try
            {
                firstDisplayed = _grid.FirstDisplayedScrollingRowIndex;
            }
            catch (InvalidOperationException)
            {
                firstDisplayed = -1;
            }
        }

        _visible = Startup.FilterStartupItems(_all, _searchBox.Text);

        _rendering = true;
        try
        {
            _grid.SuspendLayout();
            _grid.Rows.Clear();
            foreach (StartupItem item in _visible)
            {
                string status = item.Enabled ? "Включён" : "Отключён";
                int index = _grid.Rows.Add(item.Name, item.Command, item.Source, status);
                DataGridViewRow row = _grid.Rows[index];
                row.Tag = item;
                if (!item.Enabled)
                {
                    row.DefaultCellStyle.ForeColor = Theme.Muted;
                }
            }

            _grid.ClearSelection();
            _grid.CurrentCell = null;
            _selected = null;
            if (selectedId is not null)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.Tag is StartupItem info && info.Id == selectedId)
                    {
                        _selected = _all.FirstOrDefault(item => item.Id == selectedId) ?? info;
                        row.Selected = true;
                        _grid.CurrentCell = row.Cells[0];
                        break;
                    }
                }
            }

            if (firstDisplayed >= 0 && _grid.Rows.Count > 0)
            {
                try
                {
                    _grid.FirstDisplayedScrollingRowIndex = Math.Min(firstDisplayed, _grid.Rows.Count - 1);
                }
                catch (InvalidOperationException)
                {
                    // The grid may not be visible yet; scrolling is cosmetic.
                }
            }
        }
        finally
        {
            _grid.ResumeLayout();
            _rendering = false;
        }

        UpdateCountLabel();
        UpdateDetails();
    }

    private void UpdateCountLabel()
    {
        string suffix = _lastUpdated.Length > 0 ? $" · {_lastUpdated}" : string.Empty;
        string query = _searchBox.Text.Trim();
        _countLabel.Text = query.Length > 0
            ? $"Найдено: {_visible.Count} из {_all.Count}{suffix}"
            : $"Элементов: {_all.Count}{suffix}";
        _countLabel.ForeColor = Theme.Muted;
    }

    // ------------------------------------------------------------------
    // Selection and details
    // ------------------------------------------------------------------

    private void OnGridSelectionChanged()
    {
        if (_rendering)
        {
            return;
        }
        StartupItem? picked = _grid.SelectedRows.Count > 0
            ? _grid.SelectedRows[0].Tag as StartupItem
            : null;
        if (picked is null)
        {
            _selected = null;
        }
        else
        {
            _selected = _all.FirstOrDefault(item => item.Id == picked.Id) ?? picked;
        }
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        StartupItem? item = _selected;
        string text;
        Color color;
        if (item is null)
        {
            text = "Элемент не выбран.";
            color = Theme.Muted;
        }
        else
        {
            string status = item.Enabled ? "включён" : "отключён";
            var lines = new List<string>
            {
                $"{item.Name} · {item.Source} · {status}",
                item.Command
            };
            if (item.RequiresAdmin && !Host.IsAdmin)
            {
                lines.Add("Для изменения этого элемента нужны права администратора.");
                color = Theme.Warning;
            }
            else
            {
                color = Theme.Muted;
            }
            text = string.Join("\n", lines);
        }

        _detailsLabel.Text = text;
        _detailsLabel.ForeColor = color;
        UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        StartupItem? item = _selected;
        bool canChange = item is not null && !_busy && (!item.RequiresAdmin || Host.IsAdmin);
        _toggleButton.Enabled = canChange;
        _toggleButton.Text = item is not null && !item.Enabled ? "Включить" : "Отключить";
        _deleteButton.Enabled = canChange;

        bool openEnabled = item is not null && !_busy;
        if (openEnabled && item is not null)
        {
            openEnabled = item.IsFolder
                ? item.FilePath.Length > 0
                : Startup.CommandPath(item.Command) is not null;
        }
        _openButton.Enabled = openEnabled;
    }

    // ------------------------------------------------------------------
    // Actions
    // ------------------------------------------------------------------

    private void ToggleSelected()
    {
        StartupItem? item = _selected;
        if (item is null || _busy)
        {
            return;
        }
        if (item.RequiresAdmin && !Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }

        bool enabled = !item.Enabled;
        _busy = true;
        UpdateActionButtons();
        Host.SetStatus($"{(enabled ? "Включение" : "Отключение")}: {item.Name}…", StatusKind.Info);

        Ui.RunAsync(this, () =>
        {
            Host.StartupManager.SetEnabled(item, enabled);
            return null;
        }, result =>
        {
            _busy = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось изменить автозагрузку", result.Error);
                Host.SetStatus("Ошибка изменения автозагрузки", StatusKind.Error);
                UpdateActionButtons();
                RefreshList(manual: false);
                return;
            }
            Host.SetStatus($"{(enabled ? "Включено" : "Отключено")}: {item.Name}", StatusKind.Success);
            RefreshList(manual: false);
        });
    }

    private void DeleteSelected()
    {
        StartupItem? item = _selected;
        if (item is null || _busy)
        {
            return;
        }
        if (item.RequiresAdmin && !Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Удалить из автозагрузки?",
            $"{item.Name} ({item.Source})\n\n" +
            "Запись будет удалена из системы. Исходное значение сохранится " +
            "в резервной копии WinTweaker. Продолжить?"))
        {
            return;
        }

        _busy = true;
        UpdateActionButtons();
        Host.SetStatus($"Удаление: {item.Name}…", StatusKind.Info);

        Ui.RunAsync(this, () =>
        {
            Host.StartupManager.Delete(item);
            return null;
        }, result =>
        {
            _busy = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось удалить из автозагрузки", result.Error);
                Host.SetStatus("Ошибка удаления", StatusKind.Error);
                UpdateActionButtons();
                RefreshList(manual: false);
                return;
            }
            _selected = null;
            Dialogs.Info(this, "Удалено", $"«{item.Name}» удалён из автозагрузки.");
            Host.SetStatus($"Удалено из автозагрузки: {item.Name}", StatusKind.Success);
            RefreshList(manual: false);
        });
    }

    private void OpenLocation()
    {
        StartupItem? item = _selected;
        if (item is null)
        {
            return;
        }
        try
        {
            Startup.OpenStartupLocation(item);
        }
        catch (Exception ex)
        {
            Host.SetStatus("Не удалось открыть расположение", StatusKind.Error);
            Dialogs.Error(this, "Не удалось открыть расположение", ErrorFormatter.Format(ex));
            return;
        }
        Host.SetStatus($"Открыто расположение: {item.Name}", StatusKind.Success);
    }
}
