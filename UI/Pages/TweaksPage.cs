using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>The «Твики системы» page.</summary>
public sealed class TweaksPage : PageBase
{
    private readonly TweakManager _manager;
    private readonly Dictionary<string, TweakRow> _rows = new(StringComparer.Ordinal);
    private readonly ModernButton _resetButton;
    private readonly ScrollHost _scroll = new();

    public override string PageTitle => "Твики системы";

    public override string PageSubtitle =>
        "Переключатели применяются сразу. Исходные значения сохраняются для безопасного отката.";

    public TweaksPage(MainForm host) : base(host)
    {
        _manager = host.Tweaks;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 1,
            Margin = new Padding(24, 14, 24, 8),
            Padding = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _resetButton = new ModernButton("Вернуть исходные значения", ModernButton.ButtonVariant.Secondary, 230)
        {
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _resetButton.Click += (_, _) => ResetAll();
        toolbar.Controls.Add(_resetButton, 0, 0);
        root.Controls.Add(toolbar, 0, 0);

        BuildGroups();
        root.Controls.Add(_scroll, 0, 1);
        Controls.Add(root);
        RefreshRows();
    }

    public override void OnActivated() => RefreshRows();

    private void BuildGroups()
    {
        Dictionary<string, List<Tweak>> grouped = _manager.Grouped();
        foreach (string group in TweakGroups.Order)
        {
            if (!grouped.TryGetValue(group, out List<Tweak>? tweaks) || tweaks.Count == 0)
            {
                continue;
            }

            var header = new Label
            {
                Text = group,
                Font = Theme.MediumBold,
                ForeColor = Theme.Muted,
                BackColor = Theme.Bg,
                AutoSize = true,
                Margin = new Padding(6, 4, 0, 6),
                UseMnemonic = false
            };
            _scroll.AddRow(header);

            var card = new CardPanel(Theme.Bg, new Padding(0, 2, 0, 2))
            {
                Margin = new Padding(0, 0, 0, 14)
            };

            for (int i = 0; i < tweaks.Count; i++)
            {
                Tweak tweak = tweaks[i];
                var row = new TweakRow(tweak, Host, OnToggleRequested)
                {
                    Dock = DockStyle.Fill
                };
                card.AddRow(row);
                _rows[tweak.Id] = row;

                if (i < tweaks.Count - 1)
                {
                    card.AddRow(new Panel
                    {
                        Height = 1,
                        BackColor = Theme.Border,
                        Dock = DockStyle.Top,
                        Margin = new Padding(18, 0, 18, 0)
                    });
                }
            }

            _scroll.AddRow(card);
        }
    }

    private void RefreshRows()
    {
        foreach (TweakRow row in _rows.Values)
        {
            row.RefreshState();
        }
        _resetButton.Enabled = _manager.HasChanges();
    }

    private void OnToggleRequested(Tweak tweak, bool enabled)
    {
        if (!Host.IsAdmin && tweak.RequiresAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            if (_rows.TryGetValue(tweak.Id, out TweakRow? rejected))
            {
                rejected.RefreshState();
            }
            return;
        }
        if (!_rows.TryGetValue(tweak.Id, out TweakRow? row))
        {
            return;
        }

        row.SetApplying(true);
        Host.SetStatus($"Применение: {tweak.Title}…", StatusKind.Info);
        Ui.RunAsync(this, () => (object?)_manager.SetEnabled(tweak.Id, enabled), result => ApplyDone(tweak, result));
    }

    private void ApplyDone(Tweak tweak, UiResult result)
    {
        if (_rows.TryGetValue(tweak.Id, out TweakRow? row))
        {
            row.SetApplying(false);
        }

        if (!result.Ok)
        {
            Dialogs.Error(this, "Не удалось применить твик", result.Error);
            Host.SetStatus("Ошибка применения твика", StatusKind.Error);
            _resetButton.Enabled = _manager.HasChanges();
            return;
        }

        var warnings = result.Payload as List<string> ?? new List<string>();
        RefreshRows();
        if (warnings.Count > 0)
        {
            Dialogs.Warning(this, "Твик применён с замечаниями", string.Join("\n\n", warnings));
        }
        Host.SetStatus($"Готово: {tweak.Title}", StatusKind.Success);

        if (tweak.NeedsExplorerRestart)
        {
            if (Dialogs.Confirm(
                this,
                "Перезапустить проводник?",
                "Изменение контекстного меню вступит в силу после перезапуска проводника. " +
                "Открытые окна папок будут закрыты.\n\nПерезапустить проводник сейчас?"))
            {
                RestartExplorer();
            }
        }
    }

    private void RestartExplorer()
    {
        Host.SetStatus("Перезапуск проводника…", StatusKind.Info);
        Ui.RunAsync(this, () =>
        {
            ToolsManager.RestartExplorer();
            return null;
        }, result =>
        {
            if (result.Ok)
            {
                Host.SetStatus("Проводник перезапущен", StatusKind.Success);
                Dialogs.Info(this, "Проводник перезапущен", "Изменения контекстного меню должны быть видны сразу.");
            }
            else
            {
                Host.SetStatus("Не удалось перезапустить проводник", StatusKind.Error);
                Dialogs.Error(this, "Ошибка проводника", result.Error);
            }
        });
    }

    private void ResetAll()
    {
        if (!_manager.HasChanges())
        {
            Dialogs.Info(this, "Нечего сбрасывать", "WinTweaker ещё не изменял настройки на этом компьютере.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Вернуть исходные значения?",
            "Все значения, изменённые WinTweaker, будут восстановлены из резервной копии. Продолжить?"))
        {
            return;
        }

        bool includesClassicMenu = _manager.Backup.Has("registry_key:classic_menu");
        _resetButton.Enabled = false;
        Host.SetStatus("Восстановление исходных значений…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)_manager.ResetAll(), result =>
        {
            _resetButton.Enabled = _manager.HasChanges();
            if (!result.Ok)
            {
                Dialogs.Error(this, "Ошибка сброса", result.Error);
                Host.SetStatus("Ошибка сброса настроек", StatusKind.Error);
                return;
            }

            var warnings = result.Payload as List<string> ?? new List<string>();
            RefreshRows();
            if (warnings.Count > 0)
            {
                Dialogs.Warning(this, "Сброс завершён с замечаниями", string.Join("\n\n", warnings));
            }
            else
            {
                Dialogs.Info(this, "Готово", "Исходные значения восстановлены.");
            }
            Host.SetStatus("Исходные значения восстановлены", StatusKind.Success);

            if (includesClassicMenu && Dialogs.Confirm(
                this,
                "Перезапустить проводник?",
                "Чтобы изменения контекстного меню вступили в силу, перезапустить проводник сейчас?"))
            {
                RestartExplorer();
            }
        });
    }
}

/// <summary>One tweak: title, description, status and a switch.</summary>
internal sealed class TweakRow : TableLayoutPanel
{
    private readonly Tweak _tweak;
    private readonly MainForm _host;
    private readonly Action<Tweak, bool> _onToggle;
    private readonly TableLayoutPanel _textPanel;
    private readonly Label _statusLabel;
    private readonly Label _changeLabel;
    private readonly StatusBadge _badge;
    private readonly ToggleSwitch _toggle;
    private bool _busy;
    private bool _available = true;
    private bool _suppress;

    public TweakRow(Tweak tweak, MainForm host, Action<Tweak, bool> onToggle)
    {
        _tweak = tweak;
        _host = host;
        _onToggle = onToggle;

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Card;
        ColumnCount = 2;
        RowCount = 1;
        Margin = new Padding(18, 13, 18, 13);
        Padding = Padding.Empty;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _textPanel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 16, 0),
            Padding = Padding.Empty
        };
        _textPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        AddText(Theme.MakeLabel(tweak.Title, Theme.MediumBold, Theme.Text, Theme.Card, wrap: true));
        AddText(Pad(Theme.MakeLabel(tweak.Description, Theme.Body, Theme.Muted, Theme.Card, wrap: true), 3));
        if (!string.IsNullOrEmpty(tweak.Warning))
        {
            AddText(Pad(Theme.MakeLabel(tweak.Warning, Theme.Small, Theme.Warning, Theme.Card, wrap: true), 4));
        }

        _statusLabel = Pad(Theme.MakeLabel(string.Empty, Theme.Small, Theme.Muted, Theme.Card, wrap: true), 5);
        AddText(_statusLabel);

        _changeLabel = Pad(Theme.MakeLabel(string.Empty, Theme.SmallBold, Theme.Warning, Theme.Card, wrap: true), 4);
        _changeLabel.Visible = false;
        AddText(_changeLabel);

        Controls.Add(_textPanel, 0, 0);

        var controls = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Theme.Card,
            Margin = new Padding(0, 2, 0, 0),
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        _badge = new StatusBadge
        {
            BackColor = Theme.Card,
            Margin = new Padding(0, 0, 10, 0)
        };
        controls.Controls.Add(_badge);

        _toggle = new ToggleSwitch
        {
            BackColor = Theme.Card,
            Margin = Padding.Empty
        };
        _toggle.CheckedChanged += OnToggleChanged;
        controls.Controls.Add(_toggle);
        Controls.Add(controls, 1, 0);

        RefreshState();
    }

    private void AddText(Label label)
    {
        int row = _textPanel.RowCount;
        _textPanel.RowCount = row + 1;
        _textPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _textPanel.Controls.Add(label, 0, row);
    }

    private static Label Pad(Label label, int top)
    {
        label.Margin = new Padding(0, top, 0, 0);
        return label;
    }

    private void OnToggleChanged(object? sender, EventArgs e)
    {
        if (_suppress)
        {
            return;
        }
        if (_busy || !_available)
        {
            RefreshState();
            return;
        }
        _onToggle(_tweak, _toggle.Checked);
    }

    public void RefreshState()
    {
        (bool available, string reason) = _tweak.Availability();
        if (!_host.IsAdmin && _tweak.RequiresAdmin)
        {
            available = false;
            reason = "Нужны права администратора. Перезапустите WinTweaker.";
        }
        _available = available;

        TweakState state;
        try
        {
            state = _tweak.ReadState();
        }
        catch (Exception ex)
        {
            state = new TweakState(null, $"Не удалось прочитать состояние: {ErrorFormatter.Format(ex)}");
        }

        _suppress = true;
        _toggle.SetCheckedSilently(state.Value == true);
        _suppress = false;
        _toggle.Enabled = available && !_busy;

        if (!available)
        {
            _badge.Set("Недоступно", BadgeKind.Warning);
            SetStatusText(reason, Theme.Warning);
        }
        else if (state.Value == true)
        {
            _badge.Set("Включено", BadgeKind.Success);
            SetStatusText(state.Detail, Theme.Muted);
        }
        else if (state.Value == false)
        {
            _badge.Set("Выключено", BadgeKind.Off);
            SetStatusText(state.Detail, Theme.Muted);
        }
        else
        {
            _badge.Set("Не определено", BadgeKind.Warning);
            SetStatusText(state.Detail.Length > 0 ? state.Detail : "Состояние не определено.", Theme.Warning);
        }

        bool? original = null;
        try
        {
            original = _tweak.OriginalState(_host.Tweaks.Backup);
        }
        catch
        {
            original = null;
        }

        if (original is not null && state.Value != original)
        {
            _changeLabel.Text = $"Изменено • было: {(original.Value ? "Вкл" : "Выкл")}";
            _changeLabel.Visible = true;
        }
        else
        {
            _changeLabel.Visible = false;
        }
    }

    private void SetStatusText(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }

    public void SetApplying(bool busy, string message = "Применение…")
    {
        _busy = busy;
        if (busy)
        {
            _toggle.Enabled = false;
            _badge.Set(message, BadgeKind.Info);
            SetStatusText(message, Theme.Accent);
        }
        else
        {
            RefreshState();
        }
    }
}
