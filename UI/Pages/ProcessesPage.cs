using System.Globalization;
using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>Live list of running processes with search, sorting and actions.</summary>
public sealed class ProcessesPage : PageBase
{
    private const int AutoRefreshMs = 3000;

    private readonly ModernButton _refreshButton;
    private readonly ModernTextBox _searchBox;
    private readonly SegmentedControl _sortControl;
    private readonly ModernButton _directionButton;
    private readonly Label _countLabel;
    private readonly DataGridViewEx _grid = new();
    private readonly Label _detailsLabel;
    private readonly ModernButton _openButton;
    private readonly ModernButton _killButton;
    private readonly System.Windows.Forms.Timer _autoTimer = new() { Interval = AutoRefreshMs };

    private readonly List<ProcessInfo> _all = new();
    private List<ProcessInfo> _visible = new();
    private ProcessInfo? _selected;
    private string _sortKey = "memory";
    private bool _sortDescending = true;
    private bool _refreshing;
    private bool _terminating;
    private bool _rendering;
    private bool _active;
    private string _lastUpdated = string.Empty;

    public override string PageTitle => "Диспетчер задач";

    public override string PageSubtitle =>
        "Активные процессы Windows: память, PID и путь к файлу. Список обновляется автоматически каждые 3 секунды.";

    public ProcessesPage(MainForm host) : base(host)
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

        // Toolbar.
        var toolbar = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 6,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 14, 24, 10),
            Padding = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 5; i++)
        {
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _searchBox = new ModernTextBox
        {
            PlaceholderText = "Поиск по имени или PID",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0)
        };
        _searchBox.TextChanged += (_, _) => Render();
        toolbar.Controls.Add(_searchBox, 0, 0);

        var sortLabel = new Label
        {
            Text = "Сортировка:",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0),
            UseMnemonic = false
        };
        toolbar.Controls.Add(sortLabel, 1, 0);

        _sortControl = new SegmentedControl
        {
            Width = 150,
            Height = 32,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0),
            BackColor = Theme.Bg,
            Options = ["Память", "Имя"],
            SelectedIndex = 0
        };
        _sortControl.SelectionChanged += (_, _) =>
            SetSort(_sortControl.SelectedIndex == 0 ? "memory" : "name", toggleIfSame: false);
        toolbar.Controls.Add(_sortControl, 2, 0);

        _directionButton = new ModernButton("↓", ModernButton.ButtonVariant.Secondary, 38)
        {
            Height = 32,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 12, 0)
        };
        _directionButton.Click += (_, _) => ToggleSortDirection();
        toolbar.Controls.Add(_directionButton, 3, 0);

        _countLabel = new Label
        {
            Text = "Процессов: —",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 12, 0),
            UseMnemonic = false
        };
        toolbar.Controls.Add(_countLabel, 4, 0);

        _refreshButton = new ModernButton("Обновить", ModernButton.ButtonVariant.Secondary, 120)
        {
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        _refreshButton.Click += (_, _) =>
        {
            if (!_refreshing)
            {
                RefreshList(manual: true);
            }
        };
        toolbar.Controls.Add(_refreshButton, 5, 0);
        root.Controls.Add(toolbar, 0, 0);

        // Table.
        var tableCard = new CardPanel(Theme.Bg, new Padding(10), fill: true)
        {
            Margin = new Padding(24, 0, 24, 10)
        };
        _grid.Columns.Add(DataGridViewEx.MakeColumn("name", "Имя", 230, 140, DataGridViewContentAlignment.MiddleLeft));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("pid", "PID", 80, 60, DataGridViewContentAlignment.MiddleRight));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("memory", "Память, МБ", 110, 90, DataGridViewContentAlignment.MiddleRight));
        _grid.Columns.Add(DataGridViewEx.MakeColumn("path", "Путь к файлу", 460, 200, DataGridViewContentAlignment.MiddleLeft, fill: true));
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex == 0)
            {
                SetSort("name", toggleIfSame: true);
            }
            else if (e.ColumnIndex == 2)
            {
                SetSort("memory", toggleIfSame: true);
            }
        };
        _grid.SelectionChanged += (_, _) => OnGridSelectionChanged();
        tableCard.Controls.Add(_grid, 0, 0);
        root.Controls.Add(tableCard, 0, 1);

        // Footer.
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(24, 0, 24, 14),
            Padding = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _detailsLabel = new Label
        {
            Text = "Процесс не выбран.",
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

        _killButton = new ModernButton("Завершить", ModernButton.ButtonVariant.Danger, 130)
        {
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _killButton.Click += (_, _) => TerminateSelected();
        footer.Controls.Add(_killButton, 2, 0);
        root.Controls.Add(footer, 0, 2);

        Controls.Add(root);

        _autoTimer.Tick += (_, _) =>
        {
            if (_active && !_refreshing)
            {
                RefreshList(manual: false);
            }
        };

        SyncSortControls();
        UpdateDetails();
    }

    public override void OnActivated()
    {
        _active = true;
        _autoTimer.Start();
        RefreshList(manual: false);
    }

    public override void OnDeactivated()
    {
        _active = false;
        _autoTimer.Stop();
    }

    // ------------------------------------------------------------------
    // Refresh and rendering
    // ------------------------------------------------------------------

    private void RefreshList(bool manual)
    {
        if (_refreshing)
        {
            return;
        }
        _refreshing = true;
        if (manual)
        {
            Host.SetStatus("Обновление списка процессов…", StatusKind.Info);
            _refreshButton.Enabled = false;
        }

        Ui.RunAsync(this, () => (object?)Processes.ListProcesses(), result => RefreshDone(result, manual));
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
                Host.SetStatus("Не удалось обновить список процессов", StatusKind.Error);
                Dialogs.Error(this, "Ошибка обновления", result.Error);
            }
            return;
        }

        _all.Clear();
        _all.AddRange((List<ProcessInfo>)result.Payload!);
        _lastUpdated = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Render();
        if (manual)
        {
            Host.SetStatus("Список процессов обновлён", StatusKind.Success);
        }
    }

    private void Render()
    {
        if (_rendering)
        {
            return;
        }

        int? selectedPid = _selected?.Pid;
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

        _visible = Processes.SortProcesses(
            Processes.FilterProcesses(_all, _searchBox.Text),
            _sortKey,
            _sortDescending);

        _rendering = true;
        try
        {
            _grid.SuspendLayout();
            _grid.Rows.Clear();
            foreach (ProcessInfo process in _visible)
            {
                string memory = process.MemoryMb is null
                    ? "—"
                    : process.MemoryMb.Value.ToString("0.0", CultureInfo.InvariantCulture);
                int index = _grid.Rows.Add(
                    process.Name,
                    process.Pid.ToString(CultureInfo.InvariantCulture),
                    memory,
                    process.Path.Length > 0 ? process.Path : "—");
                _grid.Rows[index].Tag = process;
            }

            _grid.ClearSelection();
            _grid.CurrentCell = null;
            _selected = null;
            if (selectedPid is int pid)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.Tag is ProcessInfo info && info.Pid == pid)
                    {
                        _selected = _all.FirstOrDefault(item => item.Pid == pid) ?? info;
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
            : $"Процессов: {_all.Count}{suffix}";
        _countLabel.ForeColor = Theme.Muted;
    }

    // ------------------------------------------------------------------
    // Search and sorting
    // ------------------------------------------------------------------

    private void SetSort(string key, bool toggleIfSame = false)
    {
        if (key is not ("memory" or "name"))
        {
            return;
        }
        if (key == _sortKey)
        {
            if (toggleIfSame)
            {
                _sortDescending = !_sortDescending;
            }
        }
        else
        {
            _sortKey = key;
            _sortDescending = key == "memory";
        }
        SyncSortControls();
        Render();
    }

    private void ToggleSortDirection()
    {
        _sortDescending = !_sortDescending;
        SyncSortControls();
        Render();
    }

    private void SyncSortControls()
    {
        _sortControl.SelectedIndex = _sortKey == "memory" ? 0 : 1;
        string arrow = _sortDescending ? "↓" : "↑";
        _directionButton.Text = arrow;
        string nameArrow = _sortKey == "name" ? " " + arrow : string.Empty;
        string memoryArrow = _sortKey == "memory" ? " " + arrow : string.Empty;
        _grid.Columns[0].HeaderText = "Имя" + nameArrow;
        _grid.Columns[2].HeaderText = "Память, МБ" + memoryArrow;
    }

    // ------------------------------------------------------------------
    // Selection and actions
    // ------------------------------------------------------------------

    private void OnGridSelectionChanged()
    {
        if (_rendering)
        {
            return;
        }
        ProcessInfo? picked = _grid.SelectedRows.Count > 0
            ? _grid.SelectedRows[0].Tag as ProcessInfo
            : null;
        if (picked is null)
        {
            _selected = null;
        }
        else
        {
            _selected = _all.FirstOrDefault(item => item.Pid == picked.Pid) ?? picked;
        }
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        ProcessInfo? process = _selected;
        string text;
        Color color;
        if (process is null)
        {
            text = "Процесс не выбран.";
            color = Theme.Muted;
        }
        else
        {
            string memory = process.MemoryMb is null
                ? "недоступно"
                : $"{process.MemoryMb.Value.ToString("0.0", CultureInfo.InvariantCulture)} МБ";
            var lines = new List<string>
            {
                $"{process.Name} (PID {process.Pid}) · {memory}",
                process.Path.Length > 0 ? process.Path : "Путь к файлу недоступен."
            };
            if (process.Pid == Environment.ProcessId)
            {
                lines.Add("Это процесс WinTweaker — завершение запрещено.");
                color = Theme.Warning;
            }
            else if (process.IsProtected)
            {
                lines.Add("Защищённый системный процесс — завершение запрещено.");
                color = Theme.Warning;
            }
            else if (!Host.IsAdmin)
            {
                lines.Add("Для завершения процесса нужны права администратора.");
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
        ProcessInfo? process = _selected;
        bool killEnabled = process is not null &&
                           Host.IsAdmin &&
                           !_terminating &&
                           process.Pid != Environment.ProcessId &&
                           !process.IsProtected;
        bool openEnabled = process is not null && !_terminating && process.Path.Length > 0;
        _killButton.Enabled = killEnabled;
        _openButton.Enabled = openEnabled;
    }

    private void TerminateSelected()
    {
        ProcessInfo? process = _selected;
        if (process is null || _terminating)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (process.Pid == Environment.ProcessId)
        {
            Dialogs.Warning(
                this,
                "Этот процесс завершить нельзя",
                "Выбран процесс WinTweaker. Завершение закроет приложение.");
            return;
        }
        if (process.IsProtected)
        {
            Dialogs.Warning(
                this,
                "Защищённый процесс",
                $"Процесс «{process.Name}» (PID {process.Pid}) защищён системой. Завершение запрещено.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Завершить процесс?",
            $"Завершить «{process.Name}» (PID {process.Pid})?\n\n" +
            "Несохранённые данные этой программы будут потеряны. Продолжить?"))
        {
            return;
        }

        _terminating = true;
        UpdateActionButtons();
        Host.SetStatus($"Завершение процесса {process.Name}…", StatusKind.Info);
        int pid = process.Pid;
        string name = process.Name;

        Ui.RunAsync(this, () =>
        {
            Processes.TerminateProcess(pid, name);
            return null;
        }, result =>
        {
            _terminating = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось завершить процесс", result.Error);
                Host.SetStatus("Ошибка завершения процесса", StatusKind.Error);
                UpdateActionButtons();
                RefreshList(manual: false);
                return;
            }

            Dialogs.Info(this, "Процесс завершён", $"Процесс {name} (PID {pid}) завершён.");
            Host.SetStatus($"Процесс завершён: {name}", StatusKind.Success);
            RefreshList(manual: false);
            // TerminateProcess is asynchronous; refresh again after the process has disappeared.
            Ui.Delay(this, 600, () => RefreshList(manual: false));
        });
    }

    private void OpenLocation()
    {
        ProcessInfo? process = _selected;
        if (process is null)
        {
            return;
        }
        try
        {
            Processes.OpenProcessLocation(process.Pid);
        }
        catch (Exception ex)
        {
            Host.SetStatus("Не удалось открыть расположение", StatusKind.Error);
            Dialogs.Error(this, "Не удалось открыть расположение", ErrorFormatter.Format(ex));
            return;
        }
        Host.SetStatus(
            $"Открыто расположение: {(process.Path.Length > 0 ? process.Path : process.Name)}",
            StatusKind.Success);
    }
}
