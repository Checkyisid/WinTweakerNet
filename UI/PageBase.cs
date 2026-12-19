namespace WinTweakerNet.UI;

/// <summary>Base class for the pages hosted by <see cref="MainForm"/>.</summary>
public abstract class PageBase : UserControl
{
    protected MainForm Host { get; }

    public abstract string PageTitle { get; }
    public abstract string PageSubtitle { get; }

    protected PageBase(MainForm host)
    {
        Host = host;
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        Margin = Padding.Empty;
        Padding = Padding.Empty;
        Visible = false;
        DoubleBuffered = true;
    }

    /// <summary>Called when the page becomes the selected tab.</summary>
    public virtual void OnActivated()
    {
    }

    /// <summary>Called when another page is selected or the window closes.</summary>
    public virtual void OnDeactivated()
    {
    }
}
