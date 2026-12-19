using System.Drawing.Text;

namespace WinTweakerNet.UI;

/// <summary>Visual constants matching the original WinTweaker palette.</summary>
public static class Theme
{
    public static readonly Color Bg = Hex("#0E1116");
    public static readonly Color Header = Hex("#10141B");
    public static readonly Color Surface = Hex("#151A22");
    public static readonly Color Card = Hex("#1B202A");
    public static readonly Color CardHover = Hex("#202632");
    public static readonly Color Border = Hex("#2B323F");
    public static readonly Color Text = Hex("#F3F5F9");
    public static readonly Color Muted = Hex("#9AA4B2");
    public static readonly Color Accent = Hex("#4F8CFF");
    public static readonly Color AccentHover = Hex("#6B9EFF");
    public static readonly Color Success = Hex("#3DDC97");
    public static readonly Color Warning = Hex("#F5B942");
    public static readonly Color Danger = Hex("#FF6B6B");
    public static readonly Color SwitchOff = Hex("#2B3442");
    public static readonly Color SwitchBorder = Hex("#3E4A5C");
    public static readonly Color SwitchKnob = Hex("#F8FAFC");
    public static readonly Color Segmented = Hex("#11151C");
    public static readonly Color Input = Hex("#11151C");
    public static readonly Color BadgeAdminBg = Hex("#123326");
    public static readonly Color BadgeUserBg = Hex("#3A1C1F");
    public static readonly Color BadgeWarningBg = Hex("#3A2E16");
    public static readonly Color SecondaryHover = Hex("#2A3140");
    public static readonly Color DangerHover = Hex("#FF8A8A");
    public static readonly Color NavHover = Hex("#171C25");
    public static readonly Color NavSelected = Hex("#1B2740");
    public static readonly Color AccentPressed = Hex("#3D77E0");
    public static readonly Color DangerPressed = Hex("#E85C5C");
    public static readonly Color SecondaryPressed = Hex("#333C4D");

    private static readonly string Family = PickFamily(
        "Segoe UI Variable Text", "Segoe UI", "Tahoma");

    public static readonly string IconFamily = PickFamily(
        "Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe UI Symbol");

    public static readonly Font Small = new(Family, 8.25f);
    public static readonly Font SmallBold = new(Family, 8.25f, FontStyle.Bold);
    public static readonly Font Body = new(Family, 9.5f);
    public static readonly Font BodyBold = new(Family, 9.5f, FontStyle.Bold);
    public static readonly Font MediumBold = new(Family, 10f, FontStyle.Bold);
    public static readonly Font LargeBold = new(Family, 12.5f, FontStyle.Bold);
    public static readonly Font TitleBold = new(Family, 15f, FontStyle.Bold);
    public static readonly Font Metric = new(Family, 15f, FontStyle.Bold);
    public static readonly Font MetricLarge = new(Family, 17f, FontStyle.Bold);
    public static readonly Font Brand = new(Family, 13f, FontStyle.Bold);
    public static readonly Font Icon = new(IconFamily, 12f);
    public static readonly Font IconSmall = new(IconFamily, 9f);

    public static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        int value = int.Parse(hex, System.Globalization.NumberStyles.HexNumber);
        return Color.FromArgb(255, (value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
    }

    /// <summary>Create a themed label; wrapped labels fill their table cell.</summary>
    public static Label MakeLabel(string text, Font font, Color fore, Color back, bool wrap = false)
    {
        var label = new Label
        {
            Text = text,
            Font = font,
            ForeColor = fore,
            BackColor = back,
            AutoSize = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        };
        if (wrap)
        {
            label.Dock = DockStyle.Fill;
        }
        return label;
    }

    public static Color Blend(Color color, Color target, double amount)
    {
        amount = Math.Clamp(amount, 0d, 1d);
        return Color.FromArgb(
            color.A,
            (int)Math.Round(color.R + (target.R - color.R) * amount),
            (int)Math.Round(color.G + (target.G - color.G) * amount),
            (int)Math.Round(color.B + (target.B - color.B) * amount));
    }

    private static string PickFamily(params string[] candidates)
    {
        HashSet<string> installed = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using InstalledFontCollection collection = new();
            foreach (FontFamily family in collection.Families)
            {
                installed.Add(family.Name);
            }
        }
        catch
        {
            // Fall back to the first candidate when the font list is unavailable.
        }

        foreach (string candidate in candidates)
        {
            if (installed.Count == 0 || installed.Contains(candidate))
            {
                return candidate;
            }
        }
        return candidates[^1];
    }
}
