using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>The «Разблокировка» page: policies, locked files and hosts.</summary>
public sealed class UnlockPage : PageBase
{
    private readonly RestrictionManager _manager;
    private readonly Dictionary<string, RestrictionRow> _rows = new(StringComparer.Ordinal);
    private readonly ScrollHost _scroll = new();

    private readonly ModernButton _restoreButton;
    private readonly ModernButton _unlockAllButton;

    // File unlocker section.
    private readonly ModernTextBox _pathBox = new();
    private readonly ModernButton _fileButton;
    private readonly ModernButton _folderButton;
    private readonly ModernButton _scanButton;
    private readonly Label _fileHint;
    private readonly RoundedTextArea _results = new();
    private readonly ModernButton _killButton;
    private readonly ModernButton _deleteButton;

    // hosts section.
    private readonly StatusBadge _hostsBadge;
    private readonly Label _hostsStats;
    private readonly ModernButton _hostsCheckButton;
    private readonly ModernButton _hostsResetButton;

    private bool _bulkBusy;
    private string? _path;
    private List<LockingProcess> _processes = new();
    private bool _fileBusy;

    public override string PageTitle => "Разблокировка";

    public override string PageSubtitle =>
        "Снятие ограничений Windows, блокировок файлов и проверка hosts.";

    public UnlockPage(MainForm host) : base(host)
    {
        _manager = host.Restrictions;
        Controls.Add(_scroll);
        _scroll.Dock = DockStyle.Fill;

        // --------------------------------------------------------------
        // System restrictions
        // --------------------------------------------------------------
        var restrictionsSection = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 18),
            Padding = Padding.Empty
        };
        restrictionsSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        restrictionsSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        restrictionsSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var top = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        top.Controls.Add(
            MakeSectionHeader("Системные ограничения", "Вирусы и политики иногда запрещают системные инструменты."),
            0, 0);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Bg,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Right
        };
        _restoreButton = new ModernButton("Вернуть исходные", ModernButton.ButtonVariant.Secondary, 160)
        {
            Height = 32,
            Margin = new Padding(0, 0, 8, 0)
        };
        _restoreButton.Click += (_, _) => RestoreAll();
        actions.Controls.Add(_restoreButton);
        _unlockAllButton = new ModernButton("Разблокировать всё", ModernButton.ButtonVariant.Primary, 180)
        {
            Height = 32,
            Margin = Padding.Empty
        };
        _unlockAllButton.Click += (_, _) => UnlockAll();
        actions.Controls.Add(_unlockAllButton);
        top.Controls.Add(actions, 1, 0);
        restrictionsSection.Controls.Add(top, 0, 0);

        var restrictionsCard = new CardPanel(Theme.Bg, new Padding(0, 2, 0, 2));
        for (int index = 0; index < _manager.Restrictions.Count; index++)
        {
            Restriction restriction = _manager.Restrictions[index];
            var row = new RestrictionRow(restriction, Host, UnlockRestriction)
            {
                Dock = DockStyle.Fill
            };
            restrictionsCard.AddRow(row);
            _rows[restriction.Id] = row;
            if (index < _manager.Restrictions.Count - 1)
            {
                restrictionsCard.AddRow(new Panel
                {
                    Height = 1,
                    BackColor = Theme.Border,
                    Dock = DockStyle.Top,
                    Margin = new Padding(18, 0, 18, 0)
                });
            }
        }
        restrictionsSection.Controls.Add(restrictionsCard, 0, 1);
        _scroll.AddRow(restrictionsSection);

        // --------------------------------------------------------------
        // File unlocker
        // --------------------------------------------------------------
        var fileSection = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 18),
            Padding = Padding.Empty
        };
        fileSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        fileSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fileSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        fileSection.Controls.Add(
            MakeSectionHeader("Блокирующие процессы", "Найдите процессы, которые мешают удалить файл или папку.", bottomMargin: 8),
            0, 0);

        var fileCard = new CardPanel(Theme.Bg, new Padding(0, 2, 0, 2));
        fileCard.ColumnCount = 3;
        fileCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        fileCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fileCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fileCard.RowCount = 4;
        for (int r = 0; r < 4; r++)
        {
            fileCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        _pathBox.BackColor = Theme.Card;
        _pathBox.PlaceholderText = "Файл или папка не выбраны";
        _pathBox.Dock = DockStyle.Fill;
        _pathBox.Margin = new Padding(18, 16, 10, 0);
        _pathBox.TextChanged += (_, _) => OnPathChanged();
        fileCard.Controls.Add(_pathBox, 0, 0);

        _fileButton = new ModernButton("Выбрать файл", ModernButton.ButtonVariant.Secondary, 130)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(0, 16, 0, 0)
        };
        _fileButton.Click += (_, _) => ChooseFile();
        fileCard.Controls.Add(_fileButton, 1, 0);

        _folderButton = new ModernButton("Выбрать папку", ModernButton.ButtonVariant.Secondary, 140)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(8, 16, 18, 0)
        };
        _folderButton.Click += (_, _) => ChooseFolder();
        fileCard.Controls.Add(_folderButton, 2, 0);

        _scanButton = new ModernButton("Найти процессы", ModernButton.ButtonVariant.Primary, 170)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(18, 10, 0, 0)
        };
        _scanButton.Click += (_, _) => Scan();
        fileCard.Controls.Add(_scanButton, 0, 1);

        _fileHint = new Label
        {
            Text = "Выберите файл или папку.",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 10, 18, 0),
            UseMnemonic = false
        };
        fileCard.Controls.Add(_fileHint, 1, 1);
        fileCard.SetColumnSpan(_fileHint, 2);

        _results.BackColor = Theme.Card;
        _results.Height = 120;
        _results.Dock = DockStyle.Fill;
        _results.Margin = new Padding(18, 10, 18, 0);
        fileCard.Controls.Add(_results, 0, 2);
        fileCard.SetColumnSpan(_results, 3);
        _results.SetText("Блокирующие процессы не проверялись.");

        _killButton = new ModernButton("Завершить процессы", ModernButton.ButtonVariant.Danger, 180)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 10, 8, 16)
        };
        _killButton.Click += (_, _) => KillProcesses();
        fileCard.Controls.Add(_killButton, 1, 3);

        _deleteButton = new ModernButton("Удалить файл/папку", ModernButton.ButtonVariant.Danger, 180)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 10, 18, 16)
        };
        _deleteButton.Click += (_, _) => DeletePath();
        fileCard.Controls.Add(_deleteButton, 2, 3);

        fileSection.Controls.Add(fileCard, 0, 1);
        _scroll.AddRow(fileSection);
        UpdateFileButtons();

        // --------------------------------------------------------------
        // hosts
        // --------------------------------------------------------------
        var hostsSection = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 4),
            Padding = Padding.Empty
        };
        hostsSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hostsSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        hostsSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        hostsSection.Controls.Add(
            MakeSectionHeader("Файл hosts", "Проверка нестандартных записей и сброс к стандартному виду.", bottomMargin: 8),
            0, 0);

        var hostsCard = new CardPanel(Theme.Bg, new Padding(0, 2, 0, 2));
        hostsCard.ColumnCount = 2;
        hostsCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hostsCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hostsCard.RowCount = 3;
        for (int r = 0; r < 3; r++)
        {
            hostsCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        var hostsPath = new Label
        {
            Text = AppPaths.HostsFile,
            Font = Theme.Body,
            ForeColor = Theme.Text,
            BackColor = Theme.Card,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(18, 16, 0, 0),
            UseMnemonic = false
        };
        hostsCard.Controls.Add(hostsPath, 0, 0);

        _hostsBadge = new StatusBadge
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(12, 16, 18, 0)
        };
        _hostsBadge.Set("Проверка…", BadgeKind.Info);
        hostsCard.Controls.Add(_hostsBadge, 1, 0);

        _hostsStats = new Label
        {
            Text = string.Empty,
            Font = Theme.Body,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(18, 6, 18, 0),
            UseMnemonic = false
        };
        hostsCard.Controls.Add(_hostsStats, 0, 1);
        hostsCard.SetColumnSpan(_hostsStats, 2);

        var hostsButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(18, 12, 18, 16),
            Padding = Padding.Empty
        };
        _hostsCheckButton = new ModernButton("Проверить", ModernButton.ButtonVariant.Secondary, 120)
        {
            BackColor = Theme.Card,
            Margin = new Padding(0, 0, 8, 0)
        };
        _hostsCheckButton.Click += (_, _) => RefreshHosts();
        hostsButtons.Controls.Add(_hostsCheckButton);

        _hostsResetButton = new ModernButton("Сбросить hosts", ModernButton.ButtonVariant.Danger, 160)
        {
            BackColor = Theme.Card,
            Margin = Padding.Empty,
            Enabled = Host.IsAdmin
        };
        _hostsResetButton.Click += (_, _) => ResetHosts();
        hostsButtons.Controls.Add(_hostsResetButton);
        hostsCard.Controls.Add(hostsButtons, 0, 2);
        hostsCard.SetColumnSpan(hostsButtons, 2);

        hostsSection.Controls.Add(hostsCard, 0, 1);
        _scroll.AddRow(hostsSection);
    }

    public override void OnActivated() => RefreshAll();

    private static TableLayoutPanel MakeSectionHeader(string title, string subtitle, int bottomMargin = 0)
    {
        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, bottomMargin),
            Padding = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label
        {
            Text = title,
            Font = Theme.LargeBold,
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            AutoSize = true,
            Margin = Padding.Empty,
            UseMnemonic = false
        }, 0, 0);
        panel.Controls.Add(new Label
        {
            Text = subtitle,
            Font = Theme.Body,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0),
            UseMnemonic = false
        }, 0, 1);
        return panel;
    }

    // ------------------------------------------------------------------
    // System restrictions
    // ------------------------------------------------------------------

    private void RefreshAll()
    {
        foreach (RestrictionRow row in _rows.Values)
        {
            row.RefreshState();
        }
        UpdateBulkButtons();
        RefreshHosts();
    }

    private void UpdateBulkButtons()
    {
        bool blocked = _rows.Values.Any(row => row.Blocked);
        bool ready = Host.IsAdmin && !_bulkBusy;
        _unlockAllButton.Enabled = ready && blocked;
        _restoreButton.Enabled = ready && _manager.HasChanges();
    }

    private void UnlockRestriction(Restriction restriction)
    {
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!_rows.TryGetValue(restriction.Id, out RestrictionRow? row))
        {
            return;
        }
        row.SetBusy(true);
        UpdateBulkButtons();
        Host.SetStatus($"Разблокировка: {restriction.Title}…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)_manager.Unlock(restriction.Id), result =>
        {
            row.SetBusy(false);
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось снять ограничение", result.Error);
                Host.SetStatus("Ошибка разблокировки", StatusKind.Error);
                RefreshAll();
                return;
            }
            var warnings = result.Payload as List<string> ?? new List<string>();
            RefreshAll();
            if (warnings.Count > 0)
            {
                Dialogs.Warning(this, "Ограничение снято с замечаниями", string.Join("\n\n", warnings));
            }
            Host.SetStatus($"Готово: {restriction.Title}", StatusKind.Success);
        });
    }

    private void UnlockAll()
    {
        int blockedCount = _rows.Values.Count(row => row.Blocked);
        if (blockedCount == 0)
        {
            Dialogs.Info(this, "Нечего разблокировать", "Ограничения не обнаружены.");
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Разблокировать всё?",
            $"Будет снято ограничений: {blockedCount}.\n\n" +
            "Исходные значения сохранятся в резервной копии, их можно вернуть кнопкой «Вернуть исходные». Продолжить?"))
        {
            return;
        }

        _bulkBusy = true;
        foreach (RestrictionRow row in _rows.Values)
        {
            row.SetBusy(true);
        }
        UpdateBulkButtons();
        Host.SetStatus("Снятие системных ограничений…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)_manager.UnlockAll(), result =>
        {
            _bulkBusy = false;
            foreach (RestrictionRow row in _rows.Values)
            {
                row.SetBusy(false);
            }
            RefreshAll();
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось снять ограничения", result.Error);
                Host.SetStatus("Ошибка разблокировки", StatusKind.Error);
                return;
            }
            var warnings = result.Payload as List<string> ?? new List<string>();
            if (warnings.Count > 0)
            {
                Dialogs.Warning(this, "Разблокировка завершена с замечаниями", string.Join("\n\n", warnings));
            }
            else
            {
                Dialogs.Info(this, "Готово", "Все обнаруженные ограничения сняты.");
            }
            Host.SetStatus("Ограничения сняты", StatusKind.Success);
        });
    }

    private void RestoreAll()
    {
        if (!_manager.HasChanges())
        {
            Dialogs.Info(this, "Нечего восстанавливать", "WinTweaker ещё не снимал ограничения на этом компьютере.");
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Вернуть исходные значения?",
            "Будут восстановлены значения, которые были до разблокировки. Ограничения могут снова включиться. Продолжить?"))
        {
            return;
        }

        _bulkBusy = true;
        foreach (RestrictionRow row in _rows.Values)
        {
            row.SetBusy(true);
        }
        UpdateBulkButtons();
        Host.SetStatus("Восстановление исходных значений…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)_manager.RestoreAll(), result =>
        {
            _bulkBusy = false;
            foreach (RestrictionRow row in _rows.Values)
            {
                row.SetBusy(false);
            }
            RefreshAll();
            if (!result.Ok)
            {
                Dialogs.Error(this, "Ошибка восстановления", result.Error);
                Host.SetStatus("Ошибка восстановления", StatusKind.Error);
                return;
            }
            var warnings = result.Payload as List<string> ?? new List<string>();
            if (warnings.Count > 0)
            {
                Dialogs.Warning(this, "Восстановление завершено с замечаниями", string.Join("\n\n", warnings));
            }
            else
            {
                Dialogs.Info(this, "Готово", "Исходные значения восстановлены.");
            }
            Host.SetStatus("Исходные значения восстановлены", StatusKind.Success);
        });
    }

    // ------------------------------------------------------------------
    // File unlocker
    // ------------------------------------------------------------------

    private void SetHint(string text, Color color)
    {
        _fileHint.Text = text;
        _fileHint.ForeColor = color;
    }

    private void ChooseFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Выберите файл",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.FileName.Length > 0)
        {
            SetPath(dialog.FileName);
        }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите папку",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SelectedPath.Length > 0)
        {
            SetPath(dialog.SelectedPath);
        }
    }

    private void SetPath(string path)
    {
        _path = path;
        _processes.Clear();
        _pathBox.Text = path;
        SetHint("Путь выбран.", Theme.Muted);
        _results.SetText("Нажмите «Найти процессы», чтобы проверить блокировки.");
        UpdateFileButtons();
    }

    private void OnPathChanged()
    {
        string text = _pathBox.Text.Trim().Trim('"');
        string? path = text.Length > 0 ? text : null;
        if (path == _path)
        {
            return;
        }
        _path = path;
        _processes.Clear();
        if (path is null)
        {
            SetHint("Выберите файл или папку.", Theme.Muted);
            _results.SetText("Блокирующие процессы не проверялись.");
        }
        else
        {
            SetHint("Путь изменён.", Theme.Muted);
            _results.SetText("Нажмите «Найти процессы», чтобы проверить блокировки.");
        }
        UpdateFileButtons();
    }

    private void UpdateFileButtons()
    {
        bool busy = _fileBusy;
        bool selected = _path is not null;
        bool scanEnabled = selected && !busy;
        bool killEnabled = _processes.Count > 0 && Host.IsAdmin && !busy;
        bool deleteEnabled = selected && Host.IsAdmin && !busy;

        _fileButton.Enabled = !busy;
        _folderButton.Enabled = !busy;
        _scanButton.Enabled = scanEnabled;
        _killButton.Enabled = killEnabled;
        _deleteButton.Enabled = deleteEnabled;
    }

    private void Scan()
    {
        if (_path is null || _fileBusy)
        {
            return;
        }
        string path = _path;
        _fileBusy = true;
        UpdateFileButtons();
        SetHint("Поиск…", Theme.Muted);
        _results.SetText("Поиск блокирующих процессов…");
        Host.SetStatus("Поиск блокирующих процессов…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)FileUnlocker.FindLockingProcesses(path), result =>
        {
            _fileBusy = false;
            if (!result.Ok)
            {
                _processes.Clear();
                SetHint("Ошибка поиска", Theme.Danger);
                _results.SetText(result.Error);
                UpdateFileButtons();
                Dialogs.Error(this, "Ошибка поиска процессов", result.Error);
                Host.SetStatus("Не удалось найти процессы", StatusKind.Error);
                return;
            }

            var scan = (UnlockScan)result.Payload!;
            _processes = scan.Processes.ToList();
            var lines = new List<string>();
            foreach (LockingProcess process in scan.Processes)
            {
                lines.Add(
                    $"{process.Name}  (PID {process.Pid})" +
                    (process.Service.Length > 0 ? $" · служба {process.Service}" : string.Empty));
            }
            if (lines.Count == 0)
            {
                lines.Add("Блокирующие процессы не найдены.");
            }
            if (scan.Truncated)
            {
                lines.Add(string.Empty);
                lines.Add($"Проверены первые {FileUnlocker.MaxScanFiles} файлов: папка слишком большая.");
            }
            _results.SetText(string.Join("\n", lines));

            int count = scan.Processes.Count;
            if (count > 0)
            {
                SetHint($"Найдено процессов: {count}", Theme.Warning);
            }
            else
            {
                SetHint("Блокирующих процессов нет.", Theme.Success);
            }
            UpdateFileButtons();
            Host.SetStatus("Поиск процессов завершён", count > 0 ? StatusKind.Warning : StatusKind.Success);
        });
    }

    private void KillProcesses()
    {
        if (_processes.Count == 0)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }

        IEnumerable<string> listingLines = _processes.Take(8).Select(p => $"• {p.Name} (PID {p.Pid})");
        string listing = string.Join("\n", listingLines);
        if (_processes.Count > 8)
        {
            listing += $"\n• и ещё {_processes.Count - 8}";
        }
        if (!Dialogs.Confirm(
            this,
            "Завершить процессы?",
            $"Будут завершены:\n\n{listing}\n\n" +
            "Несохранённые данные в этих программах могут быть потеряны. Продолжить?"))
        {
            return;
        }

        _fileBusy = true;
        UpdateFileButtons();
        Host.SetStatus("Завершение процессов…", StatusKind.Info);
        List<int> pids = _processes.Select(p => p.Pid).ToList();

        Ui.RunAsync(this, () => (object?)FileUnlocker.TerminateProcesses(pids), result =>
        {
            _fileBusy = false;
            UpdateFileButtons();
            if (!result.Ok)
            {
                Dialogs.Error(this, "Ошибка завершения", result.Error);
                Host.SetStatus("Не удалось завершить процессы", StatusKind.Error);
                return;
            }

            var report = (KillReport)result.Payload!;
            var lines = new List<string>();
            if (report.Killed.Count > 0)
            {
                lines.Add("Завершено PID: " + string.Join(", ", report.Killed));
            }
            if (report.Failed.Count > 0)
            {
                lines.Add("Не удалось завершить:");
                lines.AddRange(report.Failed.Select(item => $"• PID {item.Pid}: {item.Reason}"));
            }
            string message = lines.Count > 0 ? string.Join("\n", lines) : "Процессы не были завершены.";
            if (report.Failed.Count > 0)
            {
                Dialogs.Warning(this, "Завершение с замечаниями", message);
                Host.SetStatus("Часть процессов не завершена", StatusKind.Warning);
            }
            else
            {
                Dialogs.Info(this, "Процессы завершены", message);
                Host.SetStatus("Процессы завершены", StatusKind.Success);
            }
            if (_path is not null)
            {
                Scan();
            }
        });
    }

    private void DeletePath()
    {
        if (_path is null || _fileBusy)
        {
            return;
        }
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        string path = _path;
        if (!Dialogs.Confirm(
            this,
            "Удалить безвозвратно?",
            $"{path}\n\nФайл или папка будет удалён без возможности восстановления. Продолжить?"))
        {
            return;
        }

        _fileBusy = true;
        UpdateFileButtons();
        Host.SetStatus("Удаление…", StatusKind.Info);

        Ui.RunAsync(this, () =>
        {
            FileUnlocker.DeletePath(path);
            return null;
        }, result =>
        {
            _fileBusy = false;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось удалить", result.Error);
                Host.SetStatus("Ошибка удаления", StatusKind.Error);
                UpdateFileButtons();
                return;
            }

            _path = null;
            _processes.Clear();
            _pathBox.Text = string.Empty;
            _results.SetText("Файл или папка удалены.");
            SetHint("Путь удалён.", Theme.Muted);
            UpdateFileButtons();
            Dialogs.Info(this, "Готово", "Файл или папка удалены.");
            Host.SetStatus("Удалено", StatusKind.Success);
        });
    }

    // ------------------------------------------------------------------
    // hosts
    // ------------------------------------------------------------------

    public void RefreshHosts()
    {
        HostsReport report;
        try
        {
            report = HostsFile.InspectHosts();
        }
        catch (Exception ex)
        {
            _hostsBadge.Set("Ошибка", BadgeKind.Danger);
            _hostsStats.Text = ErrorFormatter.Format(ex);
            _hostsStats.ForeColor = Theme.Danger;
            return;
        }

        if (report.Error.Length > 0)
        {
            _hostsBadge.Set("Ошибка", BadgeKind.Danger);
            _hostsStats.Text = report.Error;
            _hostsStats.ForeColor = Theme.Danger;
            return;
        }
        if (!report.Exists)
        {
            _hostsBadge.Set("Не найден", BadgeKind.Warning);
            _hostsStats.Text = "Файл hosts отсутствует.";
            _hostsStats.ForeColor = Theme.Warning;
            return;
        }

        int count = report.NonstandardCount;
        string text = $"Активных строк: {report.ActiveCount} · нестандартных записей: {count}";
        if (count > 0)
        {
            text += "\n" + string.Join("\n", report.NonstandardLines.Take(3));
            if (count > 3)
            {
                text += "\n…";
            }
            _hostsBadge.Set($"{count} {Ui.PluralEntries(count)}", BadgeKind.Danger);
            _hostsStats.Text = text;
            _hostsStats.ForeColor = Theme.Warning;
        }
        else
        {
            _hostsBadge.Set("Стандартный", BadgeKind.Success);
            _hostsStats.Text = text;
            _hostsStats.ForeColor = Theme.Muted;
        }
    }

    private sealed record HostsResetResult(string? Backup, string FlushError);

    private void ResetHosts()
    {
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Сбросить файл hosts?",
            "Текущий файл будет сохранён в папку WinTweaker, после чего заменён стандартным. " +
            "Пользовательские записи перестанут действовать. Продолжить?"))
        {
            return;
        }

        _hostsCheckButton.Enabled = false;
        _hostsResetButton.Enabled = false;
        Host.SetStatus("Сброс файла hosts…", StatusKind.Info);

        Ui.RunAsync(this, () =>
        {
            string? backup = HostsFile.ResetHosts();
            string flushError = string.Empty;
            try
            {
                CleanupManager.FlushDns();
            }
            catch (Exception ex)
            {
                flushError = ErrorFormatter.Format(ex);
            }
            return (object?)new HostsResetResult(backup, flushError);
        }, result =>
        {
            _hostsCheckButton.Enabled = true;
            _hostsResetButton.Enabled = Host.IsAdmin;
            if (!result.Ok)
            {
                Dialogs.Error(this, "Не удалось сбросить hosts", result.Error);
                Host.SetStatus("Ошибка сброса hosts", StatusKind.Error);
                RefreshHosts();
                return;
            }

            var payload = (HostsResetResult)result.Payload!;
            string message = "Файл hosts заменён стандартным.";
            message += payload.Backup is not null
                ? $"\n\nРезервная копия:\n{payload.Backup}"
                : "\n\nПредыдущий файл отсутствовал.";
            message += payload.FlushError.Length > 0
                ? $"\n\nDNS-кэш не сброшен: {payload.FlushError}"
                : "\n\nDNS-кэш сброшен.";
            Dialogs.Info(this, "hosts сброшен", message);
            Host.SetStatus("Файл hosts сброшен", StatusKind.Success);
            RefreshHosts();
        });
    }
}

/// <summary>One restriction with its state, details and unlock button.</summary>
internal sealed class RestrictionRow : TableLayoutPanel
{
    public Restriction Restriction { get; }
    public bool Blocked { get; private set; }

    private readonly MainForm _host;
    private readonly StatusBadge _status;
    private readonly Label _detailsLabel;
    private readonly ModernButton _button;
    private bool _busy;

    public RestrictionRow(Restriction restriction, MainForm host, Action<Restriction> onUnlock)
    {
        Restriction = restriction;
        _host = host;

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Card;
        ColumnCount = 3;
        RowCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Margin = new Padding(18, 12, 18, 12);
        Padding = Padding.Empty;

        var textPanel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        textPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        Label title = Theme.MakeLabel(restriction.Title, Theme.MediumBold, Theme.Text, Theme.Card, wrap: true);
        AddRow(textPanel, title);

        Label description = Theme.MakeLabel(restriction.Description, Theme.Body, Theme.Muted, Theme.Card, wrap: true);
        description.Margin = new Padding(0, 3, 0, 0);
        AddRow(textPanel, description);

        _detailsLabel = Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted, Theme.Card, wrap: true);
        _detailsLabel.Margin = new Padding(0, 5, 0, 0);
        AddRow(textPanel, _detailsLabel);
        Controls.Add(textPanel, 0, 0);

        _status = new StatusBadge
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(12, 2, 12, 0)
        };
        _status.Set("Проверка…", BadgeKind.Info);
        Controls.Add(_status, 1, 0);

        _button = new ModernButton("Разблокировать", ModernButton.ButtonVariant.Secondary, 150)
        {
            Height = 30,
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _button.Click += (_, _) =>
        {
            if (_host.IsAdmin && !_busy)
            {
                onUnlock(restriction);
            }
        };
        Controls.Add(_button, 2, 0);

        RefreshState();
    }

    private static void AddRow(TableLayoutPanel panel, Control control)
    {
        int row = panel.RowCount;
        panel.RowCount = row + 1;
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(control, 0, row);
    }

    public void RefreshState()
    {
        _busy = false;
        RestrictionState state;
        try
        {
            state = Restriction.ReadState();
        }
        catch (Exception ex)
        {
            Blocked = false;
            _status.Set("Ошибка", BadgeKind.Danger);
            _detailsLabel.Text = ErrorFormatter.Format(ex);
            _detailsLabel.ForeColor = Theme.Danger;
            _button.Enabled = false;
            return;
        }

        Blocked = state.Blocked;
        if (state.Blocked)
        {
            string detail = string.Join("\n", state.Details);
            if (!_host.IsAdmin)
            {
                detail += "\nНужны права администратора.";
            }
            _detailsLabel.Text = detail;
            _detailsLabel.ForeColor = _host.IsAdmin ? Theme.Warning : Theme.Danger;
            _status.Set("Заблокировано", BadgeKind.Danger);
            _button.Enabled = _host.IsAdmin;
        }
        else
        {
            _status.Set("Доступно", BadgeKind.Success);
            _detailsLabel.Text = "Ограничение не обнаружено.";
            _detailsLabel.ForeColor = Theme.Muted;
            _button.Enabled = false;
        }
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _status.Set("Снятие…", BadgeKind.Info);
            _button.Enabled = false;
        }
        else
        {
            RefreshState();
        }
    }
}
