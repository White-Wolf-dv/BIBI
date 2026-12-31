using System.Windows;
using BIBIPlayer.Services;
using BIBIPlayer.ViewModels;
using BIBIPlayer.Views;

namespace BIBIPlayer;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private PlaylistService? _playlistService;
    private MetadataService? _metadataService;
    private AudioDeviceService? _deviceService;
    private AudioEngineService? _audioEngine;
    private BatteryService? _batteryService;
    private UpdateService? _updateService;
    private GlobalHotkeyService? _hotkeyService;
    private TrayIconService? _trayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private UpdateWindow? _updateWindow;
    private bool _isExiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Local\BIBI-player-SingleInstance", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _playlistService = new PlaylistService();
        _metadataService = new MetadataService();
        _deviceService = new AudioDeviceService();
        _audioEngine = new AudioEngineService(_deviceService);
        _batteryService = new BatteryService();
        _updateService = new UpdateService();
        _hotkeyService = new GlobalHotkeyService();

        _mainViewModel = new MainViewModel(
            _settingsService,
            _playlistService,
            _metadataService,
            _deviceService,
            _audioEngine,
            _batteryService,
            _updateService);

        ApplyTheme(_mainViewModel.IsLightTheme);

        _mainWindow = new MainWindow(_mainViewModel);
        MainWindow = _mainWindow;

        _mainViewModel.ThemeChanged += ApplyTheme;
        _mainViewModel.AlwaysOnTopChanged += onTop =>
        {
            if (_mainWindow is not null)
                _mainWindow.Topmost = onTop;
        };
        _mainViewModel.HotkeyChangeRequested += (mods, vk) =>
            _hotkeyService.Register(mods, vk);
        _mainViewModel.UpdateAvailable += ShowUpdateWindow;
        _mainViewModel.MinimizeRequested += MinimizeMainWindow;
        _mainViewModel.QuitRequested += ExitApplication;

        _mainWindow.Topmost = _mainViewModel.AlwaysOnTop;
        WindowGlassService.PositionOrClampToWorkArea(
            _mainWindow,
            _mainViewModel.Settings.WindowLeft,
            _mainViewModel.Settings.WindowTop);

        _mainWindow.Show();

        // Register global hotkey after HWND is created.
        _hotkeyService.Attach(_mainWindow);
        if (!_hotkeyService.Register(
                _mainViewModel.Settings.HotkeyModifiers,
                _mainViewModel.Settings.HotkeyVirtualKey))
        {
            _mainViewModel.NotifyHotkeyConflictOnStartup();
        }
        _hotkeyService.HotkeyPressed += () => Dispatcher.BeginInvoke(ToggleMainWindow);

        // Set up system tray companion.
        _trayService = new TrayIconService();
        _trayService.ToggleWindowRequested += () => Dispatcher.BeginInvoke(ToggleMainWindow);
        _trayService.PlayPauseRequested += () => Dispatcher.BeginInvoke(() => _mainViewModel.TogglePlayPause());
        _trayService.NextRequested += () => Dispatcher.BeginInvoke(() => _mainViewModel.NextTrack());
        _trayService.PreviousRequested += () => Dispatcher.BeginInvoke(() => _mainViewModel.PreviousTrack());
        _trayService.OpenSettingsRequested += () => Dispatcher.BeginInvoke(() =>
        {
            ShowMainWindow();
            _mainViewModel.ActiveView = Models.ActiveView.Settings;
        });
        _trayService.CheckUpdatesRequested += () => Dispatcher.BeginInvoke(async () =>
        {
            ShowMainWindow();
            _mainViewModel.ActiveView = Models.ActiveView.Settings;
            await _mainViewModel.CheckUpdatesNowAsync();
        });
        _trayService.ExitRequested += () => Dispatcher.BeginInvoke(ExitApplication);

        _mainViewModel.PlaybackStateChanged += (playing, title) =>
            _trayService?.UpdatePlaybackState(playing, title);

        await _mainViewModel.InitializeAsync();
    }

    public void ApplyTheme(bool isLight)
    {
        var source = new Uri(isLight ? "Themes/LightTheme.xaml" : "Themes/DarkTheme.xaml", UriKind.Relative);
        var dicts = Resources.MergedDictionaries;
        if (dicts.Count > 0)
            dicts[0] = new ResourceDictionary { Source = source };
        else
            dicts.Add(new ResourceDictionary { Source = source });
    }

    private void MinimizeMainWindow()
    {
        if (_mainWindow is null) return;
        _mainViewModel?.SaveWindowPosition(_mainWindow.Left, _mainWindow.Top);
        _mainWindow.WindowState = WindowState.Minimized;
    }

    private void ToggleMainWindow()
    {
        if (_mainWindow is null) return;
        if (_mainWindow.IsVisible && _mainWindow.WindowState != WindowState.Minimized)
        {
            _mainViewModel?.SaveWindowPosition(_mainWindow.Left, _mainWindow.Top);
            _mainWindow.Hide();
        }
        else
        {
            ShowMainWindow();
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ShowUpdateWindow(Models.UpdateInfo info)
    {
        if (_updateWindow is not null)
        {
            _updateWindow.Activate();
            return;
        }

        if (_updateService is null) return;

        var vm = new UpdateViewModel(_updateService, info);
        _updateWindow = new UpdateWindow(vm);
        if (_mainWindow is not null && _mainWindow.IsVisible)
        {
            _updateWindow.Owner = _mainWindow;
            var workArea = SystemParameters.WorkArea;
            var desiredLeft = _mainWindow.Left + _mainWindow.Width + 24;
            _updateWindow.Left = desiredLeft + _updateWindow.Width <= workArea.Right - 16
                ? desiredLeft
                : workArea.Left + (workArea.Width - _updateWindow.Width) / 2;
            _updateWindow.Top = Math.Clamp(
                _mainWindow.Top + (_mainWindow.Height - _updateWindow.Height) / 2,
                workArea.Top + 16,
                workArea.Bottom - _updateWindow.Height - 16);
        }

        vm.CloseRequested += () => _updateWindow?.Close();
        vm.RestartAndQuitRequested += ExitApplication;
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
    }

    private void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        if (_mainWindow is not null)
            _mainViewModel?.SaveWindowPosition(_mainWindow.Left, _mainWindow.Top);

        _updateWindow?.Close();
        _hotkeyService?.Dispose();
        _trayService?.Dispose();
        _mainViewModel?.Dispose();
        _audioEngine?.Dispose();
        _deviceService?.Dispose();
        _updateService?.Dispose();
        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }

        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
