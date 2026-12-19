using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>The «Очистка» page.</summary>
public sealed class CleanupPage : PageBase
{
    private readonly ScrollHost _scroll = new();
    private readonly ModernButton _refreshButton;
    private readonly Label _totalLabel;
    private CleanupCard _userTempCard = null!;
    private CleanupCard _windowsTempCard = null!;
    private CleanupCard _recycleCard = null!;
    private CleanupCard _dnsCard = null!;
    private bool _scanning;

    public override string PageTitle => "Очистка";

    public override string PageSubtitle =>
        "Удаляются только временные файлы, корзина и DNS-кэш. Документы и загрузки не затрагиваются.";

    public CleanupPage(MainForm host) : base(host)
    {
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
        _refreshButton = new ModernButton("Обновить размер", ModernButton.ButtonVariant.Secondary, 160)
        {
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        _refreshButton.Click += (_, _) => RefreshSizes();
        toolbar.Controls.Add(_refreshButton, 0, 0);
        root.Controls.Add(toolbar, 0, 0);

        // Summary card.
        var summary = new CardPanel(Theme.Bg, new Padding(0, 2, 0, 2))
        {
            Margin = new Padding(0, 0, 0, 10)
        };
        summary.ColumnCount = 2;
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        summary.RowCount = 1;
        summary.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var summaryTitle = new Label
        {
            Text = "Всего можно освободить",
            Font = Theme.MediumBold,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(18, 12, 12, 12),
            UseMnemonic = false
        };
        summary.Controls.Add(summaryTitle, 0, 0);
        _totalLabel = new Label
        {
            Text = "…",
            Font = Theme.Metric,
            ForeColor = Theme.Text,
            BackColor = Theme.Card,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(12, 12, 18, 12),
            UseMnemonic = false
        };
        summary.Controls.Add(_totalLabel, 1, 0);
        _scroll.AddRow(summary);

        // Cards grid.
        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _userTempCard = new CleanupCard(
            "Temp пользователя",
            "Содержимое %TEMP%. Занятые файлы пропускаются.",
            "Очистить Temp",
            CleanUserTemp)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 7, 7, 7)
        };
        grid.Controls.Add(_userTempCard, 0, 0);

        _windowsTempCard = new CleanupCard(
            "Temp Windows",
            @"Содержимое C:\Windows\Temp. Нужны права администратора.",
            "Очистить Windows Temp",
            CleanWindowsTemp)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(7, 7, 0, 7)
        };
        grid.Controls.Add(_windowsTempCard, 1, 0);

        _recycleCard = new CleanupCard(
            "Корзина",
            "Удаляет содержимое корзины без возможности восстановления.",
            "Очистить корзину",
            EmptyRecycleBin)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 7, 7, 7)
        };
        grid.Controls.Add(_recycleCard, 0, 1);

        _dnsCard = new CleanupCard(
            "DNS-кэш",
            "Сбрасывает кэш DNS-разрешения.",
            "Сбросить DNS",
            FlushDns,
            showSize: false)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(7, 7, 0, 7)
        };
        grid.Controls.Add(_dnsCard, 1, 1);

        _scroll.AddRow(grid);
        root.Controls.Add(_scroll, 0, 1);
        Controls.Add(root);
    }

    public override void OnActivated() => RefreshSizes();

    public void RefreshSizes()
    {
        if (_scanning)
        {
            return;
        }
        _scanning = true;
        _refreshButton.Enabled = false;
        _totalLabel.Text = "…";
        _userTempCard.SetSize("…");
        _windowsTempCard.SetSize("…");
        _recycleCard.SetSize("…");
        Host.SetStatus("Подсчёт временных файлов…", StatusKind.Info);

        Ui.RunAsync(this, () => (object?)CleanupManager.ScanSizes(), result =>
        {
            _scanning = false;
            _refreshButton.Enabled = true;
            if (!result.Ok)
            {
                Host.SetStatus("Не удалось подсчитать размер", StatusKind.Error);
                _totalLabel.Text = "—";
                Dialogs.Error(this, "Ошибка сканирования", result.Error);
                return;
            }

            var sizes = (CleanupSizes)result.Payload!;
            _userTempCard.SetSize(CleanupManager.FormatSize(sizes.UserTemp));
            _windowsTempCard.SetSize(CleanupManager.FormatSize(sizes.WindowsTemp));
            _recycleCard.SetSize(CleanupManager.FormatSize(sizes.RecycleBin));
            long total = sizes.UserTemp + sizes.WindowsTemp + sizes.RecycleBin;
            _totalLabel.Text = CleanupManager.FormatSize(total);
            Host.SetStatus("Размер временных файлов обновлён", StatusKind.Success);
        });
    }

    private bool Prepare(CleanupCard card, string label, string? confirm, bool requiresAdmin = false)
    {
        if (requiresAdmin && !Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return false;
        }
        if (confirm is not null && !Dialogs.Confirm(this, $"{label}: подтверждение", confirm))
        {
            return false;
        }
        card.SetBusy(true);
        Host.SetStatus($"{label}: очистка…", StatusKind.Info);
        return true;
    }

    private void Finish(CleanupCard card, UiResult result)
    {
        card.SetBusy(false);
        if (!result.Ok)
        {
            Host.SetStatus("Ошибка очистки", StatusKind.Error);
            Dialogs.Error(this, "Ошибка очистки", result.Error);
            return;
        }

        var report = (CleanupReport)result.Payload!;
        string message =
            $"Освобождено: {CleanupManager.FormatSize(report.FreedBytes)}\n" +
            $"Удалено объектов: {report.Removed}";
        if (report.Skipped > 0)
        {
            message += $"\nПропущено (заняты или нет доступа): {report.Skipped}";
        }
        if (report.Errors > 0)
        {
            message += $"\nОшибок: {report.Errors}";
        }
        Dialogs.Info(this, report.Label, message);
        Host.SetStatus($"Готово: {report.Label}", StatusKind.Success);
        RefreshSizes();
    }

    private void CleanUserTemp()
    {
        if (!Prepare(
            _userTempCard,
            "Временные файлы пользователя",
            "Очистить содержимое папки %TEMP%?\n\nЗанятые файлы будут пропущены, папка Temp останется на месте."))
        {
            return;
        }
        Ui.RunAsync(this, () => (object?)CleanupManager.CleanupUserTemp(), result => Finish(_userTempCard, result));
    }

    private void CleanWindowsTemp()
    {
        if (!Prepare(
            _windowsTempCard,
            "Временные файлы Windows",
            @"Очистить содержимое C:\Windows\Temp?" + "\n\nНекоторые файлы могут быть заняты системой и будут пропущены.",
            requiresAdmin: true))
        {
            return;
        }
        Ui.RunAsync(this, () => (object?)CleanupManager.CleanupWindowsTemp(), result => Finish(_windowsTempCard, result));
    }

    private void EmptyRecycleBin()
    {
        if (!Prepare(
            _recycleCard,
            "Корзина",
            "Очистить корзину без возможности восстановления файлов?\n\nЭто действие необратимо.",
            requiresAdmin: true))
        {
            return;
        }
        Ui.RunAsync(this, () => (object?)CleanupManager.EmptyRecycleBin(), result => Finish(_recycleCard, result));
    }

    private void FlushDns()
    {
        if (!Prepare(_dnsCard, "DNS-кэш", confirm: null))
        {
            return;
        }
        Ui.RunAsync(this, () =>
        {
            CleanupManager.FlushDns();
            return null;
        }, result =>
        {
            _dnsCard.SetBusy(false);
            if (!result.Ok)
            {
                Host.SetStatus("Не удалось сбросить DNS-кэш", StatusKind.Error);
                Dialogs.Error(this, "Ошибка DNS", result.Error);
                return;
            }
            Host.SetStatus("DNS-кэш сброшен", StatusKind.Success);
            Dialogs.Info(this, "DNS-кэш сброшен", "Кэш DNS-разрешения успешно очищен.");
        });
    }
}

/// <summary>Cleanup target card with a size, description and an action button.</summary>
internal sealed class CleanupCard : CardPanel
{
    private readonly Label _sizeLabel;
    private readonly ModernButton _button;

    public CleanupCard(string title, string description, string buttonText, Action onClick, bool showSize = true, bool accent = false)
        : base(Theme.Bg, new Padding(0, 2, 0, 2))
    {
        ColumnCount = 2;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowCount = 3;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var titleLabel = new Label
        {
            Text = title,
            Font = Theme.MediumBold,
            ForeColor = Theme.Text,
            BackColor = Theme.Card,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(18, 12, 12, 0),
            UseMnemonic = false
        };
        Controls.Add(titleLabel, 0, 0);

        _sizeLabel = new Label
        {
            Text = showSize ? "…" : "—",
            Font = Theme.MetricLarge,
            ForeColor = Theme.Accent,
            BackColor = Theme.Card,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(18, 4, 12, 0),
            UseMnemonic = false
        };
        Controls.Add(_sizeLabel, 0, 1);

        var descriptionLabel = new Label
        {
            Text = description,
            Font = Theme.Body,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(18, 4, 12, 12),
            UseMnemonic = false
        };
        Controls.Add(descriptionLabel, 0, 2);

        _button = new ModernButton(buttonText, accent ? ModernButton.ButtonVariant.Primary : ModernButton.ButtonVariant.Secondary, 150)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(10, 12, 18, 12)
        };
        _button.Click += (_, _) => onClick();
        Controls.Add(_button, 1, 0);
        SetRowSpan(_button, 3);
    }

    public void SetSize(string text) => _sizeLabel.Text = text;

    public void SetBusy(bool busy) => _button.Enabled = !busy;
}
