using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace BIBIPlayer.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon? _appIcon;
    private readonly Font _menuFont;
    private readonly ToolStripMenuItem _playPauseItem;
    private bool _disposed;

    public event Action? ToggleWindowRequested;
    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action? OpenSettingsRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _appIcon = LoadEmbeddedIcon();

        _menuFont = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Regular);
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ShowImageMargin = false,
            Font = _menuFont
        };

        var toggleItem = new ToolStripMenuItem("Show / Hide BIBI-player");
        toggleItem.Click += (_, _) => ToggleWindowRequested?.Invoke();

        _playPauseItem = new ToolStripMenuItem("Play");
        _playPauseItem.Click += (_, _) => PlayPauseRequested?.Invoke();

        var nextItem = new ToolStripMenuItem("Next Track");
        nextItem.Click += (_, _) => NextRequested?.Invoke();

        var prevItem = new ToolStripMenuItem("Previous Track");
        prevItem.Click += (_, _) => PreviousRequested?.Invoke();

        var settingsItem = new ToolStripMenuItem("Settings");
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();

        var updateItem = new ToolStripMenuItem("Check for Updates");
        updateItem.Click += (_, _) => CheckUpdatesRequested?.Invoke();

        var exitItem = new ToolStripMenuItem("Quit BIBI-player");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(toggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_playPauseItem);
        menu.Items.Add(prevItem);
        menu.Items.Add(nextItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(updateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Text = "BIBI-player",
            Icon = _appIcon ?? SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleWindowRequested?.Invoke();
        };
    }

    public void UpdatePlaybackState(bool isPlaying, string? trackTitle)
    {
        _playPauseItem.Text = isPlaying ? "Pause" : "Play";
        var text = string.IsNullOrWhiteSpace(trackTitle)
            ? "BIBI-player"
            : $"BIBI-player — {trackTitle}";
        // NotifyIcon.Text limit is 63 characters on older Windows shells.
        _notifyIcon.Text = text.Length <= 62 ? text : text[..61] + "…";
    }

    private static Icon? LoadEmbeddedIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/bibi-player.ico"));
            if (streamInfo?.Stream is not null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream);
            }
        }
        catch
        {
            // Fallback to system icon if resource fails.
        }
        return null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _menuFont.Dispose();
        _appIcon?.Dispose();
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected
                ? Color.FromArgb(255, 255, 255)
                : Color.FromArgb(226, 232, 240);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Pen(Color.FromArgb(50, 255, 255, 255));
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(245, 27, 32, 46);
        private static readonly Color Hover = Color.FromArgb(255, 59, 82, 168);
        private static readonly Color Border = Color.FromArgb(120, 124, 106, 230);

        public override Color ToolStripDropDownBackground => Bg;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
    }
}
