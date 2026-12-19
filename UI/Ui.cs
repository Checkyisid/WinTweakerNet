using WinTweakerNet.Core;

namespace WinTweakerNet.UI;

public enum StatusKind
{
    Info,
    Success,
    Warning,
    Error
}

public sealed record UiResult(bool Ok, object? Payload, string Error);

/// <summary>Small helpers shared by the pages.</summary>
public static class Ui
{
    /// <summary>Run blocking work on a thread pool thread and deliver the result on the UI thread.</summary>
    public static async void RunAsync(Control owner, Func<object?> work, Action<UiResult> done)
    {
        UiResult result;
        try
        {
            object? payload = await Task.Run(work).ConfigureAwait(true);
            result = new UiResult(true, payload, string.Empty);
        }
        catch (Exception ex)
        {
            AppLog.Error("Background operation failed", ex);
            result = new UiResult(false, null, ErrorFormatter.Format(ex));
        }

        void Deliver()
        {
            if (owner.IsDisposed)
            {
                return;
            }
            try
            {
                done(result);
            }
            catch (Exception ex)
            {
                AppLog.Error("UI callback failed", ex);
            }
        }

        try
        {
            if (owner.IsDisposed)
            {
                return;
            }
            if (owner.InvokeRequired)
            {
                owner.BeginInvoke(Deliver);
            }
            else
            {
                Deliver();
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to dispatch UI callback", ex);
        }
    }

    /// <summary>Invoke a callback on the UI thread after a delay.</summary>
    public static async void Delay(Control owner, int milliseconds, Action callback)
    {
        try
        {
            await Task.Delay(milliseconds).ConfigureAwait(true);
            if (owner.IsDisposed)
            {
                return;
            }
            if (owner.InvokeRequired)
            {
                owner.BeginInvoke(callback);
            }
            else
            {
                callback();
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Delayed UI callback failed", ex);
        }
    }

    public static string PluralEntries(int count)
    {
        int lastTwo = count % 100;
        int last = count % 10;
        if (lastTwo is >= 11 and <= 14)
        {
            return "нестандартных записей";
        }
        if (last == 1)
        {
            return "нестандартная запись";
        }
        if (last is 2 or 3 or 4)
        {
            return "нестандартные записи";
        }
        return "нестандартных записей";
    }
}
