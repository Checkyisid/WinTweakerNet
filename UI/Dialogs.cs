namespace WinTweakerNet.UI;

/// <summary>Native message dialogs with the owning control as parent.</summary>
public static class Dialogs
{
    public static void Info(Control owner, string title, string message)
        => Show(owner, title, message, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Warning(Control owner, string title, string message)
        => Show(owner, title, message, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Error(Control owner, string title, string message)
        => Show(owner, title, string.IsNullOrWhiteSpace(message) ? "Неизвестная ошибка." : message, MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(Control owner, string title, string message)
        => Show(owner, title, message, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    private static DialogResult Show(Control owner, string title, string message, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        IWin32Window? parent = owner.FindForm() ?? (owner.IsHandleCreated ? owner : null);
        string caption = $"WinTweaker — {title}";
        return parent is null
            ? MessageBox.Show(message, caption, buttons, icon)
            : MessageBox.Show(parent, message, caption, buttons, icon, buttons == MessageBoxButtons.YesNo ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1);
    }
}
