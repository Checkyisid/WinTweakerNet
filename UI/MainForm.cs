using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WinTweakerNet.Core;
using WinTweakerNet.UI.Controls;
using WinTweakerNet.UI.Pages;

namespace WinTweakerNet.UI;

/// <summary>Main window: sidebar, page header, content host and status bar.</summary>
public sealed class MainForm : Form
{
    private static readonly string[] PageTitles =
    [
        "Твики системы",
        "Разблокировка",
        "Быстрые утилиты",
        "Очистка",
        "Диспетчер задач",
        "Автозагрузка",
        "Службы"
    ];

    private static readonly string[] PageGlyphs =
    [
        "\uE713", // Settings
        "\uE785", // Unlock
        "\uE945", // LightningBolt
        "\uE74D", // Delete
        "\uE9D9", // Diagnostic
        "\uE7E8", // PowerButton
        "\uE912"  // Manage
    ];

    private readonly List<SidebarNavItem> _navItems = new();
    private readonly List<PageBase> _pages = new();
    private readonly Panel _contentPanel = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly Label _statusLabel = new();
    private readonly bool _smoke;
    private readonly string? _smokePath;
    private readonly int _smokePage;
    private readonly bool _smokeBottom;
    private int _activeIndex = -1;

    public bool IsAdmin { get; }
    public BackupStore Backup { get; }
    public TweakManager Tweaks { get; }
    public RestrictionManager Restrictions { get; }
    public StartupManager StartupManager { get; }
    public ServicesManager Services { get; }

    public MainForm(bool smoke = false, string? smokePath = null, int smokePage = 0, int smokeHeight = 0, bool smokeBottom = false)
    {
        _smoke = smoke;
        _smokePath = smokePath;
        _smokePage = smokePage;
        _smokeBottom = smokeBottom;

        IsAdmin = Admin.IsAdmin();
        Backup = new BackupStore();
        Tweaks = new TweakManager(Backup);
        Restrictions = new RestrictionManager(Backup);
        StartupManager = new StartupManager(Backup);
        Services = new ServicesManager(Backup);

        Text = "WinTweaker";
        ClientSize = smoke && smokeHeight > 0 ? new Size(1120, smokeHeight) : new Size(1120, 760);
        MinimumSize = new Size(980, 660);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        DoubleBuffered = true;
        Icon = LoadAppIcon();

        BuildLayout();
        SelectPage(0, activate: false);
        SetStatus("Готово к работе", StatusKind.Info);
    }

    public void SetStatus(string text, StatusKind kind = StatusKind.Info)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = kind switch
        {
            StatusKind.Success => Theme.Success,
            StatusKind.Warning => Theme.Warning,
            StatusKind.Error => Theme.Danger,
            _ => Theme.Muted
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int enabled = 1;
            _ = DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
        catch (Exception ex)
        {
            AppLog.Warning($"Cannot enable dark title bar: {ex.Message}");
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_smokePage > 0 && _smokePage < _pages.Count && _smokePage != _activeIndex)
        {
            SelectPage(_smokePage);
        }
        _pages[_activeIndex].OnActivated();
        if (_smoke)
        {
            StartSmokeTest();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_activeIndex >= 0 && _activeIndex < _pages.Count)
        {
            _pages[_activeIndex].OnDeactivated();
        }
        base.OnFormClosed(e);
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            using Stream? stream = typeof(MainForm).Assembly.GetManifestResourceStream("WinTweakerNet.app.ico");
            if (stream is not null)
            {
                return new Icon(stream);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warning($"Cannot load embedded icon: {ex.Message}");
        }
        return null;
    }

    private static Bitmap? LoadBrandBitmap()
    {
        try
        {
            using Stream? stream = typeof(MainForm).Assembly.GetManifestResourceStream("WinTweakerNet.app.ico");
            if (stream is not null)
            {
                using var icon = new Icon(stream, 32, 32);
                return icon.ToBitmap();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warning($"Cannot load brand icon: {ex.Message}");
        }
        return null;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        root.Controls.Add(BuildSidebar(), 0, 0);
        root.Controls.Add(BuildRightSide(), 1, 0);
        Controls.Add(root);
    }

    private Control BuildSidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Header,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 82f));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 50f));
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        // Brand block.
        var brand = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Header, Margin = Padding.Empty };
        Bitmap? brandBitmap = LoadBrandBitmap();
        if (brandBitmap is not null)
        {
            brand.Controls.Add(new PictureBox
            {
                Image = brandBitmap,
                Size = new Size(32, 32),
                Location = new Point(22, 24),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Theme.Header,
                TabStop = false
            });
        }
        brand.Controls.Add(new Label
        {
            Text = "WinTweaker",
            Font = Theme.Brand,
            ForeColor = Theme.Text,
            BackColor = Theme.Header,
            AutoSize = true,
            Location = new Point(64, 21),
            UseMnemonic = false
        });
        brand.Controls.Add(new Label
        {
            Text = $"v{AppPaths.AppVersion}",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Header,
            AutoSize = true,
            Location = new Point(65, 45),
            UseMnemonic = false
        });
        sidebar.Controls.Add(brand, 0, 0);

        // Navigation.
        var nav = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Header,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 12, 0, 0)
        };
        nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < PageTitles.Length; i++)
        {
            int index = i;
            var item = new SidebarNavItem(PageTitles[i], PageGlyphs[i])
            {
                Margin = new Padding(0, 2, 0, 2)
            };
            item.Activated += (_, _) => SelectPage(index);
            nav.RowCount = i + 1;
            nav.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            nav.Controls.Add(item, 0, i);
            _navItems.Add(item);
        }
        sidebar.Controls.Add(nav, 0, 1);

        // Footer block with Windows build.
        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Header, Margin = Padding.Empty };
        footer.Controls.Add(new Label
        {
            Text = $"Windows build {Environment.OSVersion.Version.Build}",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Header,
            AutoSize = true,
            Location = new Point(24, 16),
            UseMnemonic = false
        });
        sidebar.Controls.Add(footer, 0, 2);

        return sidebar;
    }

    private Control BuildRightSide()
    {
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));

        right.Controls.Add(BuildHeader(), 0, 0);

        _contentPanel.Dock = DockStyle.Fill;
        _contentPanel.BackColor = Theme.Bg;
        _contentPanel.Margin = Padding.Empty;
        _pages.Add(new TweaksPage(this));
        _pages.Add(new UnlockPage(this));
        _pages.Add(new UtilitiesPage(this));
        _pages.Add(new CleanupPage(this));
        _pages.Add(new ProcessesPage(this));
        _pages.Add(new StartupPage(this));
        _pages.Add(new ServicesPage(this));
        foreach (PageBase page in _pages)
        {
            _contentPanel.Controls.Add(page);
        }
        right.Controls.Add(_contentPanel, 0, 1);

        right.Controls.Add(BuildStatusBar(), 0, 2);
        return right;
    }

    private Control BuildHeader()
    {
        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 1f));

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(28, 17, 28, 10)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _titleLabel.Text = PageTitles[0];
        _titleLabel.Font = Theme.TitleBold;
        _titleLabel.ForeColor = Theme.Text;
        _titleLabel.BackColor = Theme.Bg;
        _titleLabel.AutoSize = true;
        _titleLabel.UseMnemonic = false;
        _titleLabel.Margin = Padding.Empty;
        left.Controls.Add(_titleLabel, 0, 0);

        _subtitleLabel.Text = string.Empty;
        _subtitleLabel.Font = Theme.Body;
        _subtitleLabel.ForeColor = Theme.Muted;
        _subtitleLabel.BackColor = Theme.Bg;
        _subtitleLabel.AutoSize = false;
        _subtitleLabel.AutoEllipsis = true;
        _subtitleLabel.Dock = DockStyle.Fill;
        _subtitleLabel.Height = 22;
        _subtitleLabel.UseMnemonic = false;
        _subtitleLabel.Margin = new Padding(0, 4, 12, 0);
        left.Controls.Add(_subtitleLabel, 0, 1);
        content.Controls.Add(left, 0, 0);

        var rightBlock = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Right
        };
        rightBlock.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rightBlock.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightBlock.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var badge = new StatusBadge
        {
            BackColor = Theme.Bg,
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty
        };
        badge.Set(IsAdmin ? "●  АДМИНИСТРАТОР" : "●  БЕЗ ПРАВ", IsAdmin ? BadgeKind.Success : BadgeKind.Danger);
        rightBlock.Controls.Add(badge, 0, 0);

        var build = new Label
        {
            Text = $"Windows build {Environment.OSVersion.Version.Build}",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 7, 0, 0),
            UseMnemonic = false
        };
        rightBlock.Controls.Add(build, 0, 1);
        content.Controls.Add(rightBlock, 1, 0);

        outer.Controls.Add(content, 0, 0);
        outer.Controls.Add(new Panel { BackColor = Theme.Border, Margin = Padding.Empty, Dock = DockStyle.Fill }, 0, 1);
        return outer;
    }

    private Control BuildStatusBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Header,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.Font = Theme.Small;
        _statusLabel.ForeColor = Theme.Muted;
        _statusLabel.BackColor = Theme.Header;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Padding = new Padding(24, 0, 0, 0);
        _statusLabel.AutoEllipsis = true;
        _statusLabel.UseMnemonic = false;
        _statusLabel.Text = "Готово к работе";
        bar.Controls.Add(_statusLabel, 0, 0);

        var version = new Label
        {
            Text = $"v{AppPaths.AppVersion}",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Header,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 24, 0),
            UseMnemonic = false
        };
        bar.Controls.Add(version, 1, 0);
        return bar;
    }

    private void SelectPage(int index, bool activate = true)
    {
        if (index < 0 || index >= _pages.Count || index == _activeIndex)
        {
            return;
        }

        if (_activeIndex >= 0)
        {
            _pages[_activeIndex].OnDeactivated();
            _pages[_activeIndex].Visible = false;
        }

        _activeIndex = index;
        for (int i = 0; i < _navItems.Count; i++)
        {
            _navItems[i].Selected = i == index;
        }

        PageBase page = _pages[index];
        page.Visible = true;
        page.BringToFront();
        _titleLabel.Text = page.PageTitle;
        _subtitleLabel.Text = page.PageSubtitle;

        if (activate)
        {
            page.OnActivated();
        }
    }

    private void StartSmokeTest()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 2200 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            try
            {
                if (_smokeBottom)
                {
                    ScrollHost? host = FindScrollHost(_pages[_activeIndex]);
                    if (host is not null && host.Controls.Count > 0)
                    {
                        host.AutoScrollPosition = new Point(0, host.Controls[0].Bottom);
                        host.PerformLayout();
                        Application.DoEvents();
                    }
                }
                string path = _smokePath ?? Path.Combine(AppContext.BaseDirectory, "smoke.png");
                using var bitmap = new Bitmap(Width, Height);
                DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                bitmap.Save(path, ImageFormat.Png);
                AppLog.Info($"Smoke screenshot saved: {path}");
            }
            catch (Exception ex)
            {
                AppLog.Error("Smoke screenshot failed", ex);
            }
            Close();
        };
        timer.Start();
    }

    private static ScrollHost? FindScrollHost(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is ScrollHost host)
            {
                return host;
            }
            ScrollHost? nested = FindScrollHost(child);
            if (nested is not null)
            {
                return nested;
            }
        }
        return null;
    }
}
