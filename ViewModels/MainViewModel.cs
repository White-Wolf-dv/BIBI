using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BIBIPlayer.Models;
using BIBIPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BIBIPlayer.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly PlaylistService _playlistService;
    private readonly MetadataService _metadataService;
    private readonly AudioDeviceService _deviceService;
    private readonly AudioEngineService _audioEngine;
    private readonly BatteryService _batteryService;
    private readonly UpdateService _updateService;
    private readonly AppSettings _settings;

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _batteryTimer;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _settingsSaveTimer;

    private bool _isSeeking;
    private bool _suppressDeviceSync;
    private bool _isUiVisible = true;
    private int _currentIndex = -1;
    private int _isRefreshingBattery;
    private bool _disposed;

    public AppSettings Settings => _settings;

    public ObservableCollection<PlaylistItem> Playlist { get; } = [];
    public ObservableCollection<AudioDeviceItem> AudioDevices { get; } = [];
    public ObservableCollection<string> HotkeyParts { get; } = [];
    public ObservableCollection<BatteryDeviceItem> BatteryDevices { get; } = [];

    [ObservableProperty] private ActiveView _activeView = ActiveView.Player;
    [ObservableProperty] private bool _isDevicesPopupOpen;
    [ObservableProperty] private bool _isVolumePopupOpen;
    [ObservableProperty] private bool _isBatteryPopupOpen;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private PlaylistItem? _currentTrack;
    [ObservableProperty] private string _currentTitle = "No track loaded";
    [ObservableProperty] private string _currentTimeText = "00:00";
    [ObservableProperty] private string _totalTimeText = "00:00";
    [ObservableProperty] private double _progressRatio;
    [ObservableProperty] private BitmapImage? _coverArt;
    [ObservableProperty] private RepeatMode _repeatMode;

    [ObservableProperty] private double _volume = 0.75;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private string _volumePercentText = "75%";

    [ObservableProperty] private int _batteryPercent;
    [ObservableProperty] private bool _batteryIsCharging;
    [ObservableProperty] private bool _batteryHasBattery;
    [ObservableProperty] private string _batteryPercentText = string.Empty;
    [ObservableProperty] private string _batteryTooltip = "No Bluetooth device battery";
    [ObservableProperty] private bool _hasNoBatteryDevices = true;

    [ObservableProperty] private bool _isLightTheme;
    [ObservableProperty] private bool _autoUpdateEnabled = true;
    [ObservableProperty] private string _updateRepository = string.Empty;
    [ObservableProperty] private bool _isRecordingHotkey;
    [ObservableProperty] private bool _alwaysOnTop = true;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _currentVersionText = "v1.0.0";
    [ObservableProperty] private bool _isCheckingUpdate;

    public int ActiveOutputCount => AudioDevices.Count(d => d.IsSelected);
    public bool IsPlaylistEmpty => Playlist.Count == 0;
    public bool IsPlayerView => ActiveView == ActiveView.Player;
    public bool IsPlaylistView => ActiveView == ActiveView.Playlist;
    public bool IsSettingsView => ActiveView == ActiveView.Settings;

    public event Action<bool>? ThemeChanged;
    public event Action<bool>? AlwaysOnTopChanged;
    public event Func<uint, uint, bool>? HotkeyChangeRequested;
    public event Action<UpdateInfo>? UpdateAvailable;
    public event Action<bool, string?>? PlaybackStateChanged;
    public event Action? AddFilesDialogRequested;
    public event Action? AddFolderDialogRequested;
    public event Action? MinimizeRequested;
    public event Action? QuitRequested;

    public MainViewModel(
        SettingsService settingsService,
        PlaylistService playlistService,
        MetadataService metadataService,
        AudioDeviceService deviceService,
        AudioEngineService audioEngine,
        BatteryService batteryService,
        UpdateService updateService)
    {
        _settingsService = settingsService;
        _playlistService = playlistService;
        _metadataService = metadataService;
        _deviceService = deviceService;
        _audioEngine = audioEngine;
        _batteryService = batteryService;
        _updateService = updateService;
        _dispatcher = System.Windows.Application.Current.Dispatcher;

        _settings = _settingsService.Load();
        _isLightTheme = _settings.IsLightTheme;
        _autoUpdateEnabled = _settings.AutoUpdateEnabled;
        _updateRepository = _settings.UpdateRepository ?? string.Empty;
        _volume = Math.Clamp(_settings.Volume, 0.0, 1.0);
        _isMuted = _settings.IsMuted;
        _repeatMode = _settings.RepeatMode;
        _alwaysOnTop = _settings.AlwaysOnTop;
        _currentVersionText = $"v{_updateService.CurrentVersion}";
        _volumePercentText = _isMuted ? "0%" : $"{(int)Math.Round(_volume * 100)}%";

        _audioEngine.Volume = (float)_volume;
        _audioEngine.IsMuted = _isMuted;
        _audioEngine.TrackEnded += OnTrackEnded;
        _audioEngine.OutputDeviceFaulted += OnOutputDeviceFaulted;
        _deviceService.DevicesChanged += OnDevicesChanged;

        RefreshHotkeyParts();

        _progressTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        _progressTimer.Tick += (_, _) => UpdateProgressTick();

        _batteryTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _batteryTimer.Tick += (_, _) => RefreshBattery();
        _batteryTimer.Start();

        _statusTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusMessage = string.Empty;
        };

        _settingsSaveTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _settingsSaveTimer.Tick += (_, _) =>
        {
            _settingsSaveTimer.Stop();
            _settingsService.Save(_settings);
        };

        Playlist.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsPlaylistEmpty));
    }

    public async Task InitializeAsync()
    {
        RefreshAudioDevices(ensureFallback: true);
        RefreshBattery();

        var savedPaths = _playlistService.LoadPaths();
        if (savedPaths.Count > 0)
        {
            var items = await Task.Run(() =>
                savedPaths.Count > 10
                    ? savedPaths.AsParallel().AsOrdered().WithDegreeOfParallelism(4)
                        .Select(p => _metadataService.ReadTrack(p)).ToList()
                    : savedPaths.Select(p => _metadataService.ReadTrack(p)).ToList());
            var existing = new HashSet<string>(Playlist.Select(p => p.FilePath), StringComparer.OrdinalIgnoreCase);
            var hadTracksBeforeLoad = Playlist.Count > 0;
            foreach (var item in items)
            {
                if (existing.Add(item.FilePath))
                    Playlist.Add(item);
            }

            if (!hadTracksBeforeLoad && Playlist.Count > 0)
            {
                var targetIndex = 0;
                if (!string.IsNullOrWhiteSpace(_settings.LastTrackPath))
                {
                    var found = Playlist.ToList().FindIndex(i =>
                        string.Equals(i.FilePath, _settings.LastTrackPath, StringComparison.OrdinalIgnoreCase));
                    if (found >= 0) targetIndex = found;
                }

                LoadTrackAt(targetIndex, autoPlay: false);
            }
        }

        if (AutoUpdateEnabled && UpdateService.NormalizeRepository(UpdateRepository) is not null)
        {
            // Defer network/TLS check so cold startup remains instant and lightweight.
            _ = Task.Run(async () =>
            {
                await Task.Delay(5000);
                if (!_disposed && AutoUpdateEnabled)
                    await _dispatcher.InvokeAsync(() => CheckForUpdatesAsync(silentWhenUpToDate: true));
            });
        }
    }

    partial void OnActiveViewChanged(ActiveView value)
    {
        OnPropertyChanged(nameof(IsPlayerView));
        OnPropertyChanged(nameof(IsPlaylistView));
        OnPropertyChanged(nameof(IsSettingsView));
        IsDevicesPopupOpen = false;
        IsVolumePopupOpen = false;
        IsBatteryPopupOpen = false;
        if (value != ActiveView.Settings)
            IsRecordingHotkey = false;
    }

    partial void OnIsPlayingChanged(bool value)
    {
        UpdateProgressTimerState();
    }

    public void SetUiVisible(bool isVisible)
    {
        if (_isUiVisible == isVisible) return;
        _isUiVisible = isVisible;
        UpdateProgressTimerState();

        if (isVisible)
        {
            if (!_batteryTimer.IsEnabled)
                _batteryTimer.Start();
            UpdateProgressTick();
            RefreshBattery();
        }
        else
        {
            _batteryTimer.Stop();
        }
    }

    public void SetSpectrumEnabled(bool enabled) => _audioEngine.SpectrumEnabled = enabled;

    private void UpdateProgressTimerState()
    {
        var shouldRun = IsPlaying && _isUiVisible;
        if (shouldRun && !_progressTimer.IsEnabled)
        {
            _progressTimer.Start();
            UpdateProgressTick();
        }
        else if (!shouldRun && _progressTimer.IsEnabled)
        {
            _progressTimer.Stop();
        }
    }

    partial void OnVolumeChanged(double value)
    {
        var clamped = Math.Clamp(value, 0.0, 1.0);
        if (Math.Abs(clamped - value) > 0.0001)
        {
            Volume = clamped;
            return;
        }

        if (clamped > 0 && IsMuted)
            IsMuted = false;

        _audioEngine.Volume = (float)clamped;
        _settings.Volume = clamped;
        _volumePercentText = IsMuted ? "0%" : $"{(int)Math.Round(clamped * 100)}%";
        OnPropertyChanged(nameof(VolumePercentText));
        // Debounce disk writes while dragging the vertical volume slider.
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    partial void OnIsMutedChanged(bool value)
    {
        _audioEngine.IsMuted = value;
        _settings.IsMuted = value;
        VolumePercentText = value ? "0%" : $"{(int)Math.Round(Volume * 100)}%";
        _settingsService.Save(_settings);
    }

    partial void OnIsLightThemeChanged(bool value)
    {
        _settings.IsLightTheme = value;
        _settingsService.Save(_settings);
        ThemeChanged?.Invoke(value);
    }

    partial void OnAutoUpdateEnabledChanged(bool value)
    {
        _settings.AutoUpdateEnabled = value;
        _settingsService.Save(_settings);
    }

    partial void OnUpdateRepositoryChanged(string value)
    {
        _settings.UpdateRepository = value?.Trim() ?? string.Empty;
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    public void NotifyHotkeyConflictOnStartup()
    {
        var combo = string.Join(" + ", HotkeyParts);
        ShowTransientStatus($"Shortcut {combo} is in use by another app.");
    }

    partial void OnAlwaysOnTopChanged(bool value)
    {
        _settings.AlwaysOnTop = value;
        _settingsService.Save(_settings);
        AlwaysOnTopChanged?.Invoke(value);
    }

    partial void OnRepeatModeChanged(RepeatMode value)
    {
        _settings.RepeatMode = value;
        _settingsService.Save(_settings);
    }

    [RelayCommand]
    private void ShowPlayer() => ActiveView = ActiveView.Player;

    [RelayCommand]
    private void ShowPlaylist() => ActiveView = ActiveView == ActiveView.Playlist ? ActiveView.Player : ActiveView.Playlist;

    [RelayCommand]
    private void ShowSettings() => ActiveView = ActiveView == ActiveView.Settings ? ActiveView.Player : ActiveView.Settings;

    [RelayCommand]
    private void ToggleDevicesPopup()
    {
        var open = !IsDevicesPopupOpen;
        IsVolumePopupOpen = false;
        IsBatteryPopupOpen = false;
        if (open)
            RefreshAudioDevices(ensureFallback: false, syncOutputs: false);
        IsDevicesPopupOpen = open;
    }

    [RelayCommand]
    private void ToggleVolumePopup()
    {
        var open = !IsVolumePopupOpen;
        IsDevicesPopupOpen = false;
        IsBatteryPopupOpen = false;
        IsVolumePopupOpen = open;
    }

    [RelayCommand]
    private void ToggleBatteryPopup()
    {
        var open = !IsBatteryPopupOpen;
        IsDevicesPopupOpen = false;
        IsVolumePopupOpen = false;
        if (open)
            RefreshBattery();
        IsBatteryPopupOpen = open;
    }

    [RelayCommand]
    private void ToggleMute() => IsMuted = !IsMuted;

    public void AdjustVolume(double delta)
    {
        Volume = Math.Clamp(Volume + delta, 0.0, 1.0);
    }

    [RelayCommand]
    private void CycleRepeatMode()
    {
        RepeatMode = RepeatMode switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
    }

    [RelayCommand]
    public void TogglePlayPause()
    {
        if (Playlist.Count == 0)
        {
            AddFilesDialogRequested?.Invoke();
            return;
        }

        if (!_audioEngine.HasLoadedTrack)
        {
            LoadTrackAt(_currentIndex >= 0 ? _currentIndex : 0, autoPlay: true);
            return;
        }

        if (IsPlaying)
        {
            _audioEngine.Pause();
            IsPlaying = false;
        }
        else
        {
            if (ActiveOutputCount == 0)
                RefreshAudioDevices(ensureFallback: true);
            _audioEngine.Play();
            IsPlaying = true;
        }

        PlaybackStateChanged?.Invoke(IsPlaying, CurrentTrack?.DisplayTitle);
    }

    [RelayCommand]
    public void NextTrack()
    {
        if (Playlist.Count == 0) return;
        var next = (_currentIndex + 1) % Playlist.Count;
        LoadTrackAt(next, autoPlay: IsPlaying || !_audioEngine.HasLoadedTrack);
    }

    [RelayCommand]
    public void PreviousTrack()
    {
        if (Playlist.Count == 0) return;
        if (_audioEngine.CurrentTime > TimeSpan.FromSeconds(3))
        {
            _audioEngine.Seek(TimeSpan.Zero);
            CurrentTimeText = "00:00";
            ProgressRatio = 0;
            return;
        }

        var prev = _currentIndex <= 0 ? Playlist.Count - 1 : _currentIndex - 1;
        LoadTrackAt(prev, autoPlay: IsPlaying || !_audioEngine.HasLoadedTrack);
    }

    [RelayCommand]
    private void PlayTrack(PlaylistItem? item)
    {
        if (item is null) return;
        var idx = Playlist.IndexOf(item);
        if (idx < 0) return;
        LoadTrackAt(idx, autoPlay: true);
    }

    [RelayCommand]
    private void RemoveTrack(PlaylistItem? item)
    {
        if (item is null) return;
        var idx = Playlist.IndexOf(item);
        if (idx < 0) return;

        var wasCurrent = idx == _currentIndex;
        Playlist.RemoveAt(idx);

        if (wasCurrent)
        {
            _audioEngine.Stop();
            IsPlaying = false;
            if (Playlist.Count == 0)
            {
                _currentIndex = -1;
                CurrentTrack = null;
                CurrentTitle = "No track loaded";
                CurrentTimeText = "00:00";
                TotalTimeText = "00:00";
                ProgressRatio = 0;
                CoverArt = null;
                _settings.LastTrackPath = null;
                _settingsService.Save(_settings);
            }
            else
            {
                LoadTrackAt(Math.Min(idx, Playlist.Count - 1), autoPlay: false);
            }
        }
        else if (idx < _currentIndex)
        {
            _currentIndex--;
        }

        SavePlaylist();
        PlaybackStateChanged?.Invoke(IsPlaying, CurrentTrack?.DisplayTitle);
    }

    [RelayCommand]
    private void ClearPlaylist()
    {
        _audioEngine.Stop();
        IsPlaying = false;
        Playlist.Clear();
        _currentIndex = -1;
        CurrentTrack = null;
        CurrentTitle = "No track loaded";
        CurrentTimeText = "00:00";
        TotalTimeText = "00:00";
        ProgressRatio = 0;
        CoverArt = null;
        _settings.LastTrackPath = null;
        _settingsService.Save(_settings);
        SavePlaylist();
        PlaybackStateChanged?.Invoke(false, null);
    }

    [RelayCommand]
    private void RequestAddFiles() => AddFilesDialogRequested?.Invoke();

    [RelayCommand]
    private void RequestAddFolder() => AddFolderDialogRequested?.Invoke();

    [RelayCommand]
    private void StartHotkeyRecording() => IsRecordingHotkey = !IsRecordingHotkey;

    [RelayCommand]
    private void PreviewUpdateDialog()
    {
        UpdateAvailable?.Invoke(_updateService.CreatePreviewUpdate());
    }

    [RelayCommand]
    public async Task CheckUpdatesNowAsync() => await CheckForUpdatesAsync(silentWhenUpToDate: false);

    [RelayCommand]
    private void MinimizeWindow() => MinimizeRequested?.Invoke();

    [RelayCommand]
    private void Quit() => QuitRequested?.Invoke();

    public void CopySpectrumBands(float[] destination) => _audioEngine.CopySpectrumBands(destination);

    public async Task AddAudioPathsAsync(IEnumerable<string> rawPaths, bool autoPlayFirstAdded = false)
    {
        var existing = new HashSet<string>(Playlist.Select(p => p.FilePath), StringComparer.OrdinalIgnoreCase);
        var expanded = await Task.Run(() => PlaylistService.ExpandAudioPaths(rawPaths)
            .Where(p => !existing.Contains(p))
            .ToList());

        if (expanded.Count == 0)
        {
            ShowTransientStatus("No new supported audio files found.");
            return;
        }

        var loadedItems = await Task.Run(() => expanded.Select(p => _metadataService.ReadTrack(p)).ToList());
        var currentPaths = new HashSet<string>(Playlist.Select(p => p.FilePath), StringComparer.OrdinalIgnoreCase);
        var firstAddedIndex = -1;
        foreach (var item in loadedItems)
        {
            if (!currentPaths.Add(item.FilePath)) continue;
            if (firstAddedIndex < 0) firstAddedIndex = Playlist.Count;
            Playlist.Add(item);
        }

        if (firstAddedIndex < 0) return;

        SavePlaylist();

        if (autoPlayFirstAdded || _currentIndex < 0)
        {
            LoadTrackAt(firstAddedIndex, autoPlay: autoPlayFirstAdded);
        }
    }

    public bool TryApplyNewHotkey(uint modifiers, uint virtualKey)
    {
        IsRecordingHotkey = false;
        if (modifiers == 0 || virtualKey == 0)
        {
            ShowTransientStatus("Use a modifier key (Alt/Ctrl/Shift) + key.");
            return false;
        }

        var ok = HotkeyChangeRequested?.Invoke(modifiers, virtualKey) ?? false;
        if (!ok)
        {
            ShowTransientStatus("Shortcut is already used by another app.");
            return false;
        }

        _settings.HotkeyModifiers = modifiers;
        _settings.HotkeyVirtualKey = virtualKey;
        _settingsService.Save(_settings);
        RefreshHotkeyParts();
        ShowTransientStatus($"Shortcut updated to {string.Join(" + ", HotkeyParts)}.");
        return true;
    }

    public void BeginSeek() => _isSeeking = true;

    public void PreviewSeek(double ratio)
    {
        var total = _audioEngine.TotalTime;
        if (total <= TimeSpan.Zero) return;
        ratio = Math.Clamp(ratio, 0.0, 1.0);
        ProgressRatio = ratio;
        CurrentTimeText = FormatTime(TimeSpan.FromSeconds(total.TotalSeconds * ratio));
    }

    public void CommitSeek(double ratio)
    {
        var total = _audioEngine.TotalTime;
        if (total > TimeSpan.Zero)
        {
            ratio = Math.Clamp(ratio, 0.0, 1.0);
            var target = TimeSpan.FromSeconds(total.TotalSeconds * ratio);
            _audioEngine.Seek(target);
            ProgressRatio = ratio;
            CurrentTimeText = FormatTime(target);
        }
        _isSeeking = false;
    }

    public void SaveWindowPosition(double left, double top)
    {
        _settings.WindowLeft = left;
        _settings.WindowTop = top;
        _settingsService.Save(_settings);
    }

    public async Task CheckForUpdatesAsync(bool silentWhenUpToDate)
    {
        if (IsCheckingUpdate) return;
        var targetRepo = string.IsNullOrWhiteSpace(UpdateRepository)
            ? UpdateService.DefaultRepository
            : UpdateRepository;
        if (UpdateService.NormalizeRepository(targetRepo) is null)
        {
            if (!silentWhenUpToDate)
                ShowTransientStatus("Enter a valid GitHub repo (owner/repo).");
            return;
        }

        IsCheckingUpdate = true;
        try
        {
            var (info, err) = await _updateService.CheckForUpdatesAsync(targetRepo);
            if (info is not null)
            {
                UpdateAvailable?.Invoke(info);
            }
            else if (!silentWhenUpToDate)
            {
                ShowTransientStatus(string.IsNullOrWhiteSpace(err) ? "You are on the latest version." : err);
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    public void RefreshBattery()
    {
        if (Interlocked.CompareExchange(ref _isRefreshingBattery, 1, 0) != 0)
            return;

        var preferredNames = AudioDevices.Where(d => d.IsSelected).Select(d => d.Name).ToList();
        Task.Run(() => _batteryService.ReadAllBatteries(preferredNames)).ContinueWith(t =>
        {
            Interlocked.Exchange(ref _isRefreshingBattery, 0);
            if (_disposed || t.IsFaulted) return;
            var (primary, btDevices, sysBattery) = t.Result;
            _dispatcher.BeginInvoke(() =>
            {
                // Skip rebuilding BatteryDevices collection when readings are unchanged to avoid UI churn.
                var expectedCount = btDevices.Count + (sysBattery is { HasBattery: true } ? 1 : 0);
                var unchanged = BatteryDevices.Count == expectedCount;
                if (unchanged)
                {
                    var idx = 0;
                    foreach (var bt in btDevices)
                    {
                        var cur = BatteryDevices[idx++];
                        if (cur.Name != bt.SourceName || cur.Percentage != bt.Percentage || cur.IsCharging != bt.IsCharging || !cur.IsBluetooth)
                        {
                            unchanged = false;
                            break;
                        }
                    }
                    if (unchanged && sysBattery is { HasBattery: true })
                    {
                        var cur = BatteryDevices[idx];
                        if (cur.Name != sysBattery.SourceName || cur.Percentage != sysBattery.Percentage || cur.IsCharging != sysBattery.IsCharging || cur.IsBluetooth)
                            unchanged = false;
                    }
                }

                if (!unchanged)
                {
                    BatteryDevices.Clear();
                    foreach (var bt in btDevices)
                        BatteryDevices.Add(new BatteryDeviceItem(bt.SourceName, bt.Percentage, bt.IsCharging, IsBluetooth: true));
                    if (sysBattery is { HasBattery: true })
                        BatteryDevices.Add(new BatteryDeviceItem(sysBattery.SourceName, sysBattery.Percentage, sysBattery.IsCharging, IsBluetooth: false));
                }

                HasNoBatteryDevices = expectedCount == 0;
                BatteryPercent = primary.Percentage;
                BatteryIsCharging = primary.IsCharging;
                BatteryHasBattery = primary.HasBattery;
                BatteryPercentText = primary.HasBattery ? $"{primary.Percentage}%" : string.Empty;

                if (btDevices.Count > 0)
                {
                    BatteryTooltip = string.Join("\n", btDevices.Select(d => $"{d.SourceName}: {d.Percentage}%"));
                }
                else
                {
                    BatteryTooltip = "No Bluetooth battery detected\nClick to refresh";
                }
            });
        });
    }

    private void LoadTrackAt(int index, bool autoPlay)
    {
        if (index < 0 || index >= Playlist.Count) return;

        var item = Playlist[index];
        if (!_audioEngine.LoadTrack(item.FilePath, out var duration, out var error))
        {
            foreach (var p in Playlist)
                p.IsPlaying = false;
            IsPlaying = false;
            CurrentTrack = item;
            CurrentTitle = item.DisplayTitle;
            CoverArt = MetadataService.LoadBitmap(item.CoverCachePath);
            ShowTransientStatus($"Cannot play: {error}");
            PlaybackStateChanged?.Invoke(false, item.DisplayTitle);
            return;
        }

        foreach (var p in Playlist)
            p.IsPlaying = false;

        _currentIndex = index;
        CurrentTrack = item;
        CurrentTitle = item.DisplayTitle;
        item.IsPlaying = true;
        CoverArt = MetadataService.LoadBitmap(item.CoverCachePath);

        if (duration > TimeSpan.Zero)
            item.Duration = duration;

        CurrentTimeText = "00:00";
        TotalTimeText = FormatTime(duration);
        ProgressRatio = 0;

        _settings.LastTrackPath = item.FilePath;
        _settingsService.Save(_settings);

        if (autoPlay)
        {
            if (ActiveOutputCount == 0)
                RefreshAudioDevices(ensureFallback: true);
            _audioEngine.Play();
            IsPlaying = true;
        }
        else
        {
            IsPlaying = false;
        }

        PlaybackStateChanged?.Invoke(IsPlaying, item.DisplayTitle);
    }

    private void RefreshAudioDevices(bool ensureFallback, bool syncOutputs = true)
    {
        _suppressDeviceSync = true;
        try
        {
            foreach (var old in AudioDevices)
                old.PropertyChanged -= OnAudioDevicePropertyChanged;

            var devices = _deviceService.GetActiveRenderDevices(_settings.SelectedOutputDeviceIds);
            if (ensureFallback && devices.Count > 0 && !devices.Any(d => d.IsSelected))
            {
                var def = devices.FirstOrDefault(d => d.IsDefault) ?? devices[0];
                def.IsSelected = true;
                _settings.SelectedOutputDeviceIds = [def.Id];
                _settingsService.Save(_settings);
                syncOutputs = true;
            }

            AudioDevices.Clear();
            foreach (var dev in devices)
            {
                dev.PropertyChanged += OnAudioDevicePropertyChanged;
                AudioDevices.Add(dev);
            }
        }
        finally
        {
            _suppressDeviceSync = false;
        }

        OnPropertyChanged(nameof(ActiveOutputCount));
        if (syncOutputs)
            SyncSelectedOutputs();
    }

    private void OnAudioDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressDeviceSync || e.PropertyName != nameof(AudioDeviceItem.IsSelected)) return;
        _settings.SelectedOutputDeviceIds = AudioDevices.Where(d => d.IsSelected).Select(d => d.Id).ToList();
        _settingsService.Save(_settings);
        OnPropertyChanged(nameof(ActiveOutputCount));
        SyncSelectedOutputs();
        RefreshBattery();
    }

    private void SyncSelectedOutputs()
    {
        var ids = AudioDevices.Where(d => d.IsSelected).Select(d => d.Id).ToList();
        Task.Run(() =>
        {
            _audioEngine.SyncOutputDevices(ids, out var err);
            if (!string.IsNullOrWhiteSpace(err))
            {
                _dispatcher.BeginInvoke(() => ShowTransientStatus($"Output warning: {err}"));
            }
        });
    }

    private void OnDevicesChanged()
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            RefreshAudioDevices(ensureFallback: true);
            RefreshBattery();
        });
    }

    private void OnOutputDeviceFaulted(string deviceId, string reason)
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            // Remove the faulted device ID first so Windows transition delays don't cause reopen loops.
            _settings.SelectedOutputDeviceIds.RemoveAll(id =>
                string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase));
            _settingsService.Save(_settings);
            ShowTransientStatus("An audio output disconnected.");
            RefreshAudioDevices(ensureFallback: true);
        });
    }

    private void OnTrackEnded()
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (Playlist.Count == 0)
            {
                IsPlaying = false;
                return;
            }

            if (RepeatMode == RepeatMode.One && _currentIndex >= 0)
            {
                _audioEngine.Seek(TimeSpan.Zero);
                _audioEngine.Play();
                IsPlaying = true;
                return;
            }

            if (_currentIndex + 1 < Playlist.Count)
            {
                LoadTrackAt(_currentIndex + 1, autoPlay: true);
                return;
            }

            if (RepeatMode == RepeatMode.All)
            {
                LoadTrackAt(0, autoPlay: true);
                return;
            }

            IsPlaying = false;
            CurrentTimeText = TotalTimeText;
            ProgressRatio = 1.0;
            PlaybackStateChanged?.Invoke(false, CurrentTrack?.DisplayTitle);
        });
    }

    private void UpdateProgressTick()
    {
        if (!IsPlaying || _isSeeking || !_audioEngine.HasLoadedTrack) return;

        var total = _audioEngine.TotalTime;
        var current = _audioEngine.CurrentTime;
        if (total <= TimeSpan.Zero) return;

        ProgressRatio = Math.Clamp(current.TotalSeconds / total.TotalSeconds, 0.0, 1.0);
        CurrentTimeText = FormatTime(current);
        TotalTimeText = FormatTime(total);
    }

    private void RefreshHotkeyParts()
    {
        HotkeyParts.Clear();
        foreach (var part in GlobalHotkeyService.FormatKeyParts(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey))
            HotkeyParts.Add(part);
    }

    private void ShowTransientStatus(string message)
    {
        StatusMessage = message;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void SavePlaylist() => _playlistService.SavePaths(Playlist.Select(p => p.FilePath));

    private static string FormatTime(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _progressTimer.Stop();
        _batteryTimer.Stop();
        _statusTimer.Stop();
        if (_settingsSaveTimer.IsEnabled)
        {
            _settingsSaveTimer.Stop();
            _settingsService.Save(_settings);
        }
        _audioEngine.TrackEnded -= OnTrackEnded;
        _audioEngine.OutputDeviceFaulted -= OnOutputDeviceFaulted;
        _deviceService.DevicesChanged -= OnDevicesChanged;
        foreach (var dev in AudioDevices)
            dev.PropertyChanged -= OnAudioDevicePropertyChanged;
    }
}
