using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;

namespace WinTweakerNet.UI.Pages;

/// <summary>The «Быстрые утилиты» page.</summary>
public sealed class UtilitiesPage : PageBase
{
    private readonly ScrollHost _scroll = new();
    private UtilityCard _explorerCard = null!;

    public override string PageTitle => "Быстрые утилиты";

    public override string PageSubtitle =>
        "Инструменты запускаются от имени администратора. Windows покажет отдельный запрос UAC.";

    public UtilitiesPage(MainForm host) : base(host)
    {
        Controls.Add(_scroll);
        _scroll.Dock = DockStyle.Fill;

        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 4),
            Padding = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var utilities = new (string Title, string Description, string Button, Action Command)[]
        {
            ("Редактор реестра", "Просмотр и редактирование системного реестра Windows.", "Открыть regedit", ToolsManager.OpenRegedit),
            ("Диспетчер задач", "Процессы, автозагрузка и производительность системы.", "Открыть taskmgr", ToolsManager.OpenTaskManager),
            ("Конфигурация системы", "Управление автозагрузкой, службами и режимом загрузки.", "Открыть msconfig", ToolsManager.OpenMsconfig),
            ("Командная строка", "CMD с повышенными правами в домашней папке пользователя.", "Открыть cmd", ToolsManager.OpenCommandPrompt)
        };

        for (int index = 0; index < utilities.Length; index++)
        {
            var item = utilities[index];
            string name = item.Title;
            Action command = item.Command;
            var card = new UtilityCard(item.Title, item.Description, item.Button, () => Launch(name, command))
            {
                Dock = DockStyle.Fill,
                Margin = index % 2 == 0 ? new Padding(0, 6, 7, 6) : new Padding(7, 6, 0, 6)
            };
            grid.Controls.Add(card, index % 2, index / 2);
        }
        _scroll.AddRow(grid);

        _explorerCard = new UtilityCard(
            "Перезапустить проводник",
            "Перезапускает explorer.exe. Закроет открытые окна папок; панель задач и рабочий стол появятся снова автоматически.",
            "Перезапустить Explorer",
            RestartExplorer,
            accent: true,
            buttonWidth: 200)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 8)
        };
        _scroll.AddRow(_explorerCard);
    }

    private void Launch(string name, Action command)
    {
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        try
        {
            command();
        }
        catch (Exception ex)
        {
            Host.SetStatus($"Ошибка запуска: {name}", StatusKind.Error);
            Dialogs.Error(this, $"Не удалось открыть {name}", ErrorFormatter.Format(ex));
            return;
        }
        Host.SetStatus($"Запущено: {name}", StatusKind.Success);
    }

    private void RestartExplorer()
    {
        if (!Host.IsAdmin)
        {
            Dialogs.Error(this, "Нужны права администратора", "Перезапустите WinTweaker от имени администратора.");
            return;
        }
        if (!Dialogs.Confirm(
            this,
            "Перезапустить проводник?",
            "Открытые окна папок будут закрыты. Панель задач и рабочий стол запустятся заново.\n\nПродолжить?"))
        {
            return;
        }

        _explorerCard.SetBusy(true);
        Host.SetStatus("Перезапуск проводника…", StatusKind.Info);
        Ui.RunAsync(this, () =>
        {
            ToolsManager.RestartExplorer();
            return null;
        }, result =>
        {
            _explorerCard.SetBusy(false);
            if (result.Ok)
            {
                Host.SetStatus("Проводник перезапущен", StatusKind.Success);
                Dialogs.Info(this, "Проводник перезапущен", "explorer.exe запущен заново.");
            }
            else
            {
                Host.SetStatus("Не удалось перезапустить проводник", StatusKind.Error);
                Dialogs.Error(this, "Ошибка проводника", result.Error);
            }
        });
    }
}

/// <summary>Utility card with a title, description and an action button.</summary>
internal sealed class UtilityCard : CardPanel
{
    private readonly ModernButton _button;

    public UtilityCard(string title, string description, string buttonText, Action onClick, bool accent = false, int buttonWidth = 150)
        : base(Theme.Bg, new Padding(0, 2, 0, 2))
    {
        ColumnCount = 2;
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowCount = 2;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var titleLabel = new Label
        {
            Text = title,
            Font = Theme.MediumBold,
            ForeColor = Theme.Text,
            BackColor = Theme.Card,
            AutoSize = true,
            Margin = new Padding(18, 12, 12, 0),
            UseMnemonic = false
        };
        Controls.Add(titleLabel, 0, 0);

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
        Controls.Add(descriptionLabel, 0, 1);

        _button = new ModernButton(buttonText, accent ? ModernButton.ButtonVariant.Primary : ModernButton.ButtonVariant.Secondary, buttonWidth)
        {
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(10, 12, 18, 12)
        };
        _button.Click += (_, _) => onClick();
        Controls.Add(_button, 1, 0);
        SetRowSpan(_button, 2);
    }

    public void SetBusy(bool busy) => _button.Enabled = !busy;
}
