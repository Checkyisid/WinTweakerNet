using System.Globalization;
using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>Windows service manager with search, filters and start/stop actions.</summary>
public sealed class ServicesPage : PageBase
{
    private readonly ModernButton _refreshButton;
    private readonly ModernTextBox _searchBox;
    private readonly SegmentedControl _filterControl;
    private readonly Label _countLabel;
    private readonly DataGridViewEx _grid = new();
    private readonly Label _detailsLabel;
    private readonly SegmentedControl _startModeControl;
    private readonly ModernButton _openButton;
    private readonly ModernButton _startButton;
    private readonly ModernButton _stopButton;
    private readonly ModernButton _restartButton;

    private readonly List<ServiceInfo> _all = new();
    private List<ServiceInfo> _visible = new();
    private ServiceInfo? _selected;
    private bool _refreshing;
    private bool _busy;
    private bool _rendering;
    private string _lastUpdated = string.Empty;

    public override string PageTitle => "Службы";

    public override string PageSubtitle =>
        "Службы Windows: состояние, тип запуска и путь к файлу. Системные службы защищены.";

    public ServicesPage(MainForm host) : base(host)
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

        // Toolbar: search, filter, count, refresh.
        var toolbar = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 4,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 14, 24, 10),
            Padding = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _searchBox = new ModernTextBox
        {
            PlaceholderText = "Поиск по имени службы",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0)
        };
        _searchBox.TextChanged += (_, _) => Render();
        toolbar.Controls.Add(_searchBox, 0, 0);

        _filterControl = new SegmentedControl
        {
            Width = 330,
            Height = 32,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 12, 0),
            BackColor = Theme.Bg,
            Options = ["Все", "Запущенные", "Сторонние", "Отключённые"],
            SelectedIndex = 0
        };
        _filterControl.SelectionChanged += (_, _) => Render();
        toolbar.Controls.Add(_filterControl, 1, 0);

        _countLabel = new Label
        {
            Text = "Служб: —",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 12, 0),
            UseMnemonic = false
        };
        toolbar.Controls.Add(_countLabel, 2, 0);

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
        toolbar.Controls.Add(_refreshButton, 3, 0);
        root.Controls.Add(toolbar, 0, 0);

        // Table.
        var tableCard = new CardPanel(Theme.Bg, new Padding(10), fill: true)
        {
            Margin = new Padding(24, 0, 24, 10)
        };
        _grid.Columns.Add(DataGridViewEx.MakeColumn("service", "Служба", 135, 110, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("display", "Отображаемое имя", 175, 120, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("status", "Статус", 118, 100, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("start", "Запуск", 135, 110, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("flag", "Признак", 90, 80, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("path", "Путь к файлу", 400, 140, DataGridViewContentAlignment.MiddleLeft, fill: true));
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();
        tableCard.Controls.Add(_grid, 0, 0);
        root.Controls.Add(tableCard, 0, 1);

        // Footer: details, start type selector and action buttons.
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 3,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 0, 24, 14),
            Padding = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _detailsLabel = new Label
        {
            Text = "Служба не выбрана.",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0),
            UseMnemonic = false
        };
        footer.Controls.Add(_detailsLabel, 0, 0);

        var startModeLabel = new Label
        {
            Text = "Тип запуска:",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 6, 0),
            UseMnemonic = false
        };
        footer.Controls.Add(startModeLabel, 1, 0);

        _startModeControl = new SegmentedControl
        {
            Width = 210,
            Height = 32,
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty,
            BackColor = Theme.Bg,
            Options = ["Авто", "Вручную", "Отключена"],
            SelectedIndex = 0
        };
        _startModeControl.SelectionChanged += (_, _) => ChangeStartMode();
        footer.Controls.Add(_startModeControl, 2, 0);

        var actions = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 5,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 8, 0, 0),
            Padding = Padding.Empty
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 4; i++)
        {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }
        actions.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _openButton = new ModernButton("Открыть расположение", ModernButton.ButtonVariant.Secondary, 190)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 8, 0)
        };
        _openButton.Click += (_, _) => OpenLocation();
        actions.Controls.Add(_openButton, 1, 0);

        _startButton = new ModernButton("Запустить", ModernButton.ButtonVariant.Primary, 120)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 8, 0)
        };
        _startButton.Click += (_, _) => StartSelected();
        actions.Controls.Add(_startButton, 2, 0);

        _stopButton = new ModernButton("Остановить", ModernButton.ButtonVariant.Secondary, 120)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 8, 0)
        };
        _stopButton.Click += (_, _) => StopSelected();
        actions.Controls.Add(_stopButton, 3, 0);

        _restartButton = new ModernButton("Перезапустить", ModernButton.ButtonVariant.Secondary, 140)
        {
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _restartButton.Click += (_, _) => RestartSelected();
        actions.Controls.Add(_restartButton, 4, 0);

        footer.Controls.Add(actions, 0, 1);
        footer.SetColumnSpan(actions, 3);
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
            Host.SetStatus("Обновление списка служб…", StatusKind.Info);
            _refreshButton.Enabled = false;
        }

        Ui.RunAsync(this, () => (object?)Host.Services.List(), result => RefreshDone(result, manual));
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
                Host.SetStatus("Не удалось обновить список служб", StatusKind.Error);
                Dialogs.Error(this, "Ошибка обновления", result.Error);
            }
            return;
        }

        _all.Clear();
        _all.AddRange((List<ServiceInfo>)result.Payload!);
        _lastUpdated = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Render();
        if (manual)
        {
            Host.SetStatus("Список служб обновлён", StatusKind.Success);
        }
    }

    private void Render()
    {
        if (_rendering)
        {
            return;
        }

        string? selectedName = _selected?.ServiceName;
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

        _visible = ServicesManager.FilterServices(_all, _searchBox.Text, _filterControl.SelectedIndex);

        _rendering = true;
        try
        {
            _grid.SuspendLayout();
            _grid.Rows.Clear();
            foreach (ServiceInfo service in _visible)
            {
                int index = _grid.Rows.Add(
                    service.ServiceName,
                    service.DisplayName,
                    service.StatusText,
                    service.StartModeText,
                    service.IsProtected ? "Системная" : "—",
                    service.ImagePath.Length > 0 ? service.ImagePath : "—");
                DataGridViewRow row = _grid.Rows[index];
                row.Tag = service;
                if (service.IsProtected)
                {
                    row.Cells[4].Style.ForeColor = Theme.Warning;
                }
                if (service.StartMode == ServiceStartMode.Disabled)
                {
                    row.DefaultCellStyle.ForeColor = Theme.Muted;
                }
            }

            _grid.ClearSelection();
            _grid.CurrentCell = null;
            _selected = null;
            if (selectedName is not null)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.Tag is ServiceInfo info && info.ServiceName == selectedName)
                    {
                        _selected = _all.FirstOrDefault(item => item.ServiceName == selectedName) ?? info;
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
        _countLabel.Text = query.Length > 0 || _filterControl.SelectedIndex != 0
            ? $"Найдено: {_visible.Count} из {_all.Count}{suffix}"
            : $"Служб: {_all.Count}{suffix}";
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
        ServiceInfo? picked = _grid.SelectedRows.Count > 0
            ? _grid.SelectedRows[0].Tag as ServiceInfo
            : null;
        if (picked is null)
        {
            _selected = null;
        }
        else
        {
            _selected = _all.FirstOrDefault(item => item.ServiceName == picked.ServiceName) ?? picked;
        }
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        ServiceInfo? service = _selected;
        string text;
        Color color;
        if (service is null)
        {
            text = "Служба не выбрана.";
            color = Theme.Muted;
        }
        else
        {
            var lines = new List<string>
            {
                $"{service.ServiceName} · {service.DisplayName}",
                $"{service.StatusText} · {service.StartModeText}",
                service.ImagePath.Length > 0 ? service.ImagePath : "Путь к исполняемому файлу недоступен."
            };
            if (service.IsProtected)
            {
                lines.Add("Системная служба — остановка, перезапуск и изменение типа запуска запрещены.");
                color = Theme.Warning;
            }
            else if (!Host.IsAdmin)
            {
                lines.Add("Для управления службами нужны права администратора.");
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
        ServiceInfo? service = _selected;
        bool admin = Host.IsAdmin && !_busy;
        _startButton.Enabled = admin && service is not null && service.State == ServiceState.Stopped;
        _stopButton.Enabled = admin && service is not null && service.IsActive && !service.IsProtected;
        _restartButton.Enabled = admin && service is not null && service.IsActive && !service.IsProtected;
        _openButton.Enabled = service is not null && !_busy && service.ImagePath.Length > 0;
        _startModeControl.Enabled = admin && service is not null && !service.IsProtected;
        SyncStartModeControl();
    }

    private void SyncStartModeControl()
    {
        if (_selected is null)
        {
            return;
        }
        _startModeControl.SelectedIndex = _selected.StartMode switch
        {
            ServiceStartMode.Automatic or ServiceStartMode.DelayedAutomatic => 0,
            ServiceStartMode.Disabled => 2,
            _ => 1
        };
    }

    // ------------------------------------------------------------------
    // Actions
    // ------------------------------------------------------------------

    private void StartSelected()
    {
        ServiceInfo? service = _selected;
        if (service is null || _busy)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (service.StartMode == ServiceStartMode.Disabled)
        {
            Dialogs.Warning(
                this,
                "Служба отключена",
                $"Служба «{service.DisplayName}» ({service.ServiceName}) отключена. Сначала измените тип запуска.");
            return;
        }

        RunAction(
            service,
            $"Запуск службы {service.ServiceName}…",
            "Не удалось запустить службу",
            $"Служба запущена: {service.ServiceName}",
            () => Host.Services.Start(service));
    }

    private void StopSelected()
    {
        ServiceInfo? service = _selected;
        if (service is null || _busy)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (service.IsProtected)
        {
            Dialogs.Warning(
                this,
                "Системная служба",
                $"Служба «{service.DisplayName}» ({service.ServiceName}) защищена. Остановка запрещена.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Остановить службу?",
            $"Остановить «{service.DisplayName}» ({service.ServiceName})?\n\n" +
            "Зависящие от неё службы и программы могут перестать работать. Продолжить?"))
        {
            return;
        }

        RunAction(
            service,
            $"Остановка службы {service.ServiceName}…",
            "Не удалось остановить службу",
            $"Служба остановлена: {service.ServiceName}",
            () => Host.Services.Stop(service));
    }

    private void RestartSelected()
    {
        ServiceInfo? service = _selected;
        if (service is null || _busy)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (service.IsProtected)
        {
            Dialogs.Warning(
                this,
                "Системная служба",
                $"Служба «{service.DisplayName}» ({service.ServiceName}) защищена. Перезапуск запрещён.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Перезапустить службу?",
            $"Перезапустить «{service.DisplayName}» ({service.ServiceName})?\n\n" +
            "Служба будет остановлена и запущена снова. Продолжить?"))
        {
            return;
        }

        RunAction(
            service,
            $"Перезапуск службы {service.ServiceName}…",
            "Не удалось перезапустить службу",
            $"Служба перезапущена: {service.ServiceName}",
            () => Host.Services.Restart(service));
    }

    private void ChangeStartMode()
    {
        ServiceInfo? service = _selected;
        if (service is null || _busy)
        {
            SyncStartModeControl();
            return;
        }
        if (!Host.IsAdmin)
        {
            SyncStartModeControl();
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (service.IsProtected)
        {
            SyncStartModeControl();
            Dialogs.Warning(
                this,
                "Системная служба",
                $"Служба «{service.DisplayName}» ({service.ServiceName}) защищена. Изменение типа запуска запрещено.");
            return;
        }

        ServiceStartMode mode = _startModeControl.SelectedIndex switch
        {
            0 => ServiceStartMode.Automatic,
            2 => ServiceStartMode.Disabled,
            _ => ServiceStartMode.Manual
        };
        string modeText = mode switch
        {
            ServiceStartMode.Automatic => "Автоматически",
            ServiceStartMode.Disabled => "Отключена",
            _ => "Вручную"
        };

        if (!Dialogs.Confirm(
            this,
            "Изменить тип запуска?",
            $"Служба «{service.DisplayName}» ({service.ServiceName})\n\n" +
            $"Новый тип запуска: {modeText}.\n\n" +
            "Исходное значение сохранится в резервной копии WinTweaker. Продолжить?"))
        {
            SyncStartModeControl();
            return;
        }

        _busy = true;
        UpdateActionButtons();
        Host.SetStatus($"Изменение типа запуска: {service.ServiceName}…", StatusKind.Info);
        Ui.RunAsync(this, () =>
        {
            Host.Services.SetStartType(service, mode);
            return null;
        }, result =>
        {
            _busy = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось изменить тип запуска", result.Error);
                Host.SetStatus("Ошибка изменения типа запуска", StatusKind.Error);
                UpdateActionButtons();
                RefreshList(manual: false);
                return;
            }
            Host.SetStatus($"Тип запуска изменён: {service.ServiceName}", StatusKind.Success);
            RefreshList(manual: false);
        });
    }

    private void RunAction(ServiceInfo service, string progress, string errorTitle, string success, Action action)
    {
        _busy = true;
        UpdateActionButtons();
        Host.SetStatus(progress, StatusKind.Info);
        Ui.RunAsync(this, () =>
        {
            action();
            return null;
        }, result =>
        {
            _busy = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, errorTitle, result.Error);
                Host.SetStatus("Ошибка управления службой", StatusKind.Error);
                UpdateActionButtons();
                RefreshList(manual: false);
                return;
            }
            Host.SetStatus(success, StatusKind.Success);
            RefreshList(manual: false);
        });
    }

    private void OpenLocation()
    {
        ServiceInfo? service = _selected;
        if (service is null)
        {
            return;
        }
        try
        {
            ServicesManager.OpenLocation(service);
        }
        catch (ServiceException ex)
        {
            Host.SetStatus("Не удалось открыть расположение", StatusKind.Error);
            Dialogs.Error(this, "Не удалось открыть расположение", ErrorFormatter.Format(ex));
            return;
        }
        Host.SetStatus($"Открыто расположение: {service.ServiceName}", StatusKind.Success);
    }
}
