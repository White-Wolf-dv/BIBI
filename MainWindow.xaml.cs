using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using BIBIPlayer.Models;
using BIBIPlayer.Services;
using BIBIPlayer.ViewModels;
using Microsoft.Win32;

namespace BIBIPlayer;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush BatteryGoodBrush = CreateFrozenBrush(34, 197, 94);
    private static readonly SolidColorBrush BatteryLowBrush = CreateFrozenBrush(245, 158, 11);
    private static readonly SolidColorBrush BatteryCriticalBrush = CreateFrozenBrush(239, 68, 68);
    private static readonly TimeSpan MinEqFrameInterval = TimeSpan.FromMilliseconds(15); // cap ~60fps on 120/240Hz displays

    private readonly MainViewModel _vm;
    private readonly Rectangle[] _eqBars = new Rectangle[AudioEngineService.SpectrumBandCount];
    private readonly ScaleTransform[] _eqScales = new ScaleTransform[AudioEngineService.SpectrumBandCount];
    private readonly float[] _rawBands = new float[AudioEngineService.SpectrumBandCount];
    private readonly float[] _smoothBands = new float[AudioEngineService.SpectrumBandCount];
    private readonly float[] _idleProfile = new float[AudioEngineService.SpectrumBandCount];

    private Brush _cachedPlayedBrush = Brushes.White;
    private Brush _cachedUnplayedBrush = Brushes.Gray;
    private Brush _cachedMutedBrush = Brushes.Gray;
    private int _lastPlayedBarCount = -1;
    private TimeSpan _lastEqRenderTime = TimeSpan.MinValue;

    private bool _isDraggingSeek;
    private bool _isDraggingVolume;
    private bool _isEqAnimating;
    private DateTime _devicesPopupClosedAt = DateTime.MinValue;
    private DateTime _volumePopupClosedAt = DateTime.MinValue;
    private DateTime _batteryPopupClosedAt = DateTime.MinValue;

    public bool AllowClose { get; set; }

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;

        NoiseOverlay.Fill = WindowGlassService.GetGlassNoiseBrush();
        RefreshCachedThemeBrushes();
        BuildEqualizerBars();

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.ThemeChanged += OnThemeChanged;
        _vm.AddFilesDialogRequested += OpenAddFilesDialog;
        _vm.AddFolderDialogRequested += OpenAddFolderDialog;

        Loaded += (_, _) =>
        {
            RefreshCachedThemeBrushes();
            UpdateEqualizerColors(force: true);
            UpdateVolumeBarVisual();
            UpdateBatteryVisual();
            UpdateRepeatTooltip();
            UpdateWindowVisibilityState();
        };

        IsVisibleChanged += (_, _) => UpdateWindowVisibilityState();
        StateChanged += (_, _) => UpdateWindowVisibilityState();
        Closing += OnWindowClosing;
    }

    private void RefreshCachedThemeBrushes()
    {
        _cachedPlayedBrush = (TryFindResource("ProgressFillBrush") as Brush) ?? Brushes.White;
        _cachedUnplayedBrush = (TryFindResource("ProgressTrackBrush") as Brush) ?? Brushes.Gray;
        _cachedMutedBrush = (TryFindResource("IconMutedBrush") as Brush) ?? Brushes.Gray;
    }

    private void UpdateWindowVisibilityState()
    {
        var visible = IsVisible && WindowState != WindowState.Minimized;
        _vm.SetUiVisible(visible);
        UpdateEqualizerAnimationState();
    }

    private void BuildEqualizerBars()
    {
        var count = _eqBars.Length;
        EqualizerBarsGrid.Columns = count;
        EqualizerBarsGrid.Children.Clear();

        for (var i = 0; i < count; i++)
        {
            // Calm musical waveform profile for paused/stopped state so timeline remains legible.
            var norm = i / (double)(count - 1);
            var envelope = Math.Sin(norm * Math.PI);
            var ridge = 0.22 + 0.34 * envelope * (0.62 + 0.38 * Math.Abs(Math.Sin(norm * 13.5 + 0.6)));
            _idleProfile[i] = (float)ridge;
            _smoothBands[i] = _idleProfile[i];

            var scale = new ScaleTransform(1.0, _idleProfile[i]);
            var bar = new Rectangle
            {
                Width = 3.2,
                Height = 24,
                RadiusX = 1.6,
                RadiusY = 1.6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale
            };

            _eqScales[i] = scale;
            _eqBars[i] = bar;
            EqualizerBarsGrid.Children.Add(bar);
        }
    }

    private void OnThemeChanged(bool _)
    {
        Dispatcher.BeginInvoke(() =>
        {
            RefreshCachedThemeBrushes();
            UpdateEqualizerColors(force: true);
            UpdateBatteryVisual();
        });
    }

    private void UpdateEqualizerAnimationState()
    {
        var shouldAnimate = IsVisible &&
                            WindowState != WindowState.Minimized &&
                            _vm.IsPlayerView &&
                            _vm.IsPlaying &&
                            WindowGlassService.AnimationsEnabled;

        _vm.SetSpectrumEnabled(shouldAnimate);

        if (shouldAnimate && !_isEqAnimating)
        {
            _lastEqRenderTime = TimeSpan.MinValue;
            _isEqAnimating = true;
            CompositionTarget.Rendering += OnEqualizerRendering;
        }
    }

    private void StopEqualizerAnimation()
    {
        if (!_isEqAnimating) return;
        _isEqAnimating = false;
        CompositionTarget.Rendering -= OnEqualizerRendering;
    }

    private void OnEqualizerRendering(object? sender, EventArgs e)
    {
        if (e is RenderingEventArgs re)
        {
            if (_lastEqRenderTime != TimeSpan.MinValue &&
                re.RenderingTime - _lastEqRenderTime < MinEqFrameInterval)
            {
                return;
            }
            _lastEqRenderTime = re.RenderingTime;
        }

        var playing = _vm.IsPlaying && IsVisible && WindowState != WindowState.Minimized && _vm.IsPlayerView;
        var allSettled = true;

        if (playing)
        {
            _vm.CopySpectrumBands(_rawBands);
        }

        for (var i = 0; i < _eqBars.Length; i++)
        {
            float next;
            if (playing)
            {
                // Blend subtle waveform ridge floor with live FFT energy so quiet passages still read as a timeline.
                var energy = _rawBands[i];
                var target = Math.Clamp(Math.Max(0.14f, _idleProfile[i] * 0.28f + energy * 0.92f), 0.14f, 1.0f);
                var coeff = target > _smoothBands[i] ? 0.48f : 0.17f;
                next = _smoothBands[i] + (target - _smoothBands[i]) * coeff;
                allSettled = false;

                if (MathF.Abs(next - _smoothBands[i]) >= 0.002f)
                {
                    _smoothBands[i] = next;
                    _eqScales[i].ScaleY = next;
                }
            }
            else
            {
                var target = _idleProfile[i];
                var diff = target - _smoothBands[i];
                if (MathF.Abs(diff) > 0.012f)
                {
                    next = _smoothBands[i] + diff * 0.22f;
                    _smoothBands[i] = next;
                    _eqScales[i].ScaleY = next;
                    allSettled = false;
                }
                else if (MathF.Abs(diff) > 0f)
                {
                    _smoothBands[i] = target;
                    _eqScales[i].ScaleY = target;
                }
            }
        }

        if (!playing && allSettled)
        {
            StopEqualizerAnimation();
        }
    }

    private void UpdateEqualizerColors(bool force = false)
    {
        var ratio = Math.Clamp(_vm.ProgressRatio, 0.0, 1.0);
        var count = _eqBars.Length;
        var playedCount = (int)Math.Floor(ratio * count + 0.5);
        if (!force && playedCount == _lastPlayedBarCount)
            return;

        _lastPlayedBarCount = playedCount;
        for (var i = 0; i < count; i++)
        {
            _eqBars[i].Fill = i < playedCount ? _cachedPlayedBrush : _cachedUnplayedBrush;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.ProgressRatio):
                UpdateEqualizerColors();
                break;
            case nameof(MainViewModel.IsPlaying):
                UpdateEqualizerAnimationState();
                break;
            case nameof(MainViewModel.Volume):
            case nameof(MainViewModel.IsMuted):
                UpdateVolumeBarVisual();
                break;
            case nameof(MainViewModel.BatteryPercent):
            case nameof(MainViewModel.BatteryIsCharging):
            case nameof(MainViewModel.BatteryHasBattery):
                UpdateBatteryVisual();
                break;
            case nameof(MainViewModel.RepeatMode):
                UpdateRepeatTooltip();
                break;
            case nameof(MainViewModel.ActiveView):
                AnimateActiveView();
                UpdateEqualizerAnimationState();
                break;
        }
    }

    private void AnimateActiveView()
    {
        if (!WindowGlassService.AnimationsEnabled) return;

        FrameworkElement target = _vm.ActiveView switch
        {
            ActiveView.Playlist => PlaylistView,
            ActiveView.Settings => SettingsView,
            _ => PlayerView
        };

        if (target.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            target.RenderTransform = tt;
        }

        target.Opacity = 0.0;
        tt.Y = 10.0;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        target.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void UpdateVolumeBarVisual()
    {
        var maxHeight = VolumeTrackHost.ActualHeight > 0 ? VolumeTrackHost.ActualHeight : VolumeTrackHost.Height;
        var level = _vm.IsMuted ? 0.0 : Math.Clamp(_vm.Volume, 0.0, 1.0);
        VolumeFillBar.Height = Math.Max(0, maxHeight * level);
    }

    private void UpdateBatteryVisual()
    {
        if (!_vm.BatteryHasBattery)
        {
            BatteryOutline.BorderBrush = _cachedMutedBrush;
            BatteryTip.Background = _cachedMutedBrush;
            BatteryFill.Width = 0;
            BatteryBolt.Visibility = Visibility.Collapsed;
            return;
        }

        var pct = Math.Clamp(_vm.BatteryPercent, 0, 100);
        var brush = pct <= 15
            ? BatteryCriticalBrush
            : (pct <= 30 ? BatteryLowBrush : BatteryGoodBrush);

        BatteryOutline.BorderBrush = brush;
        BatteryFill.Background = brush;
        BatteryTip.Background = brush;
        BatteryFill.Width = Math.Max(1.5, 11.0 * (pct / 100.0));
        BatteryBolt.Visibility = _vm.BatteryIsCharging
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateRepeatTooltip()
    {
        RepeatTooltipText.Text = _vm.RepeatMode switch
        {
            RepeatMode.All => "Repeat: All",
            RepeatMode.One => "Repeat: One",
            _ => "Repeat: Off"
        };
    }

    // Draggable frameless widget (ignore interactive controls)
    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (IsInteractiveSource(e.OriginalSource as DependencyObject)) return;

        try
        {
            DragMove();
            _vm.SaveWindowPosition(Left, Top);
        }
        catch
        {
            // Ignore DragMove race conditions.
        }
    }

    private static bool IsInteractiveSource(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button or System.Windows.Controls.Primitives.ToggleButton or TextBox or CheckBox)
                return true;
            if (source is FrameworkElement { DataContext: PlaylistItem })
                return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    // Top BIBI-player pill context menu (Always on top / Minimize / Exit)
    private void HeaderContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        AlwaysOnTopMenuItem.IsChecked = _vm.AlwaysOnTop;
    }

    private void AlwaysOnTopMenuItem_Click(object sender, RoutedEventArgs e)
    {
        _vm.AlwaysOnTop = !_vm.AlwaysOnTop;
        AlwaysOnTopMenuItem.IsChecked = _vm.AlwaysOnTop;
    }

    private void MinimizeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        _vm.MinimizeWindowCommand.Execute(null);
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        _vm.QuitCommand.Execute(null);
    }

    // Seek Bar Scrubbing on Equalizer Timeline
    private void SeekBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSeek = true;
        _vm.BeginSeek();
        SeekBarHost.CaptureMouse();
        _vm.PreviewSeek(GetSeekRatio(e.GetPosition(SeekBarHost).X));
        e.Handled = true;
    }

    private void SeekBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingSeek) return;
        _vm.PreviewSeek(GetSeekRatio(e.GetPosition(SeekBarHost).X));
    }

    private void SeekBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingSeek) return;
        _isDraggingSeek = false;
        SeekBarHost.ReleaseMouseCapture();
        _vm.CommitSeek(GetSeekRatio(e.GetPosition(SeekBarHost).X));
        e.Handled = true;
    }

    private void SeekBar_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isDraggingSeek)
        {
            _isDraggingSeek = false;
            _vm.CommitSeek(_vm.ProgressRatio);
        }
    }

    private double GetSeekRatio(double x)
    {
        var w = Math.Max(1, SeekBarHost.ActualWidth);
        return Math.Clamp(x / w, 0.0, 1.0);
    }

    // Audio Output Popup toggle (prevents instant close-then-reopen flicker)
    private bool _suppressDevicesReopen;
    private void DevicesButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _suppressDevicesReopen = _vm.IsDevicesPopupOpen ||
                                 (DateTime.UtcNow - _devicesPopupClosedAt).TotalMilliseconds < 220;
    }

    private void DevicesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressDevicesReopen)
        {
            _suppressDevicesReopen = false;
            _vm.IsDevicesPopupOpen = false;
            return;
        }
        _vm.ToggleDevicesPopupCommand.Execute(null);
    }

    private void DevicesPopup_Closed(object? sender, EventArgs e)
    {
        _devicesPopupClosedAt = DateTime.UtcNow;
    }

    // Volume Popup toggle & vertical dragging
    private bool _suppressVolumeReopen;
    private void VolumeButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _suppressVolumeReopen = _vm.IsVolumePopupOpen ||
                                (DateTime.UtcNow - _volumePopupClosedAt).TotalMilliseconds < 220;
    }

    private void VolumeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressVolumeReopen)
        {
            _suppressVolumeReopen = false;
            _vm.IsVolumePopupOpen = false;
            return;
        }
        _vm.ToggleVolumePopupCommand.Execute(null);
    }

    private void VolumePopup_Closed(object? sender, EventArgs e)
    {
        _volumePopupClosedAt = DateTime.UtcNow;
    }

    private void VolumeTrack_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingVolume = true;
        VolumeTrackHost.CaptureMouse();
        _vm.Volume = GetVolumeRatio(e.GetPosition(VolumeTrackHost).Y);
        e.Handled = true;
    }

    private void VolumeTrack_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingVolume) return;
        _vm.Volume = GetVolumeRatio(e.GetPosition(VolumeTrackHost).Y);
    }

    private void VolumeTrack_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingVolume) return;
        _isDraggingVolume = false;
        VolumeTrackHost.ReleaseMouseCapture();
        _vm.Volume = GetVolumeRatio(e.GetPosition(VolumeTrackHost).Y);
        e.Handled = true;
    }

    private void VolumeTrack_LostMouseCapture(object sender, MouseEventArgs e)
    {
        _isDraggingVolume = false;
    }

    private void Volume_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _vm.AdjustVolume(e.Delta > 0 ? 0.05 : -0.05);
        e.Handled = true;
    }

    private double GetVolumeRatio(double y)
    {
        var h = Math.Max(1, VolumeTrackHost.ActualHeight > 0 ? VolumeTrackHost.ActualHeight : VolumeTrackHost.Height);
        return Math.Clamp(1.0 - (y / h), 0.0, 1.0);
    }

    private bool _suppressBatteryReopen;
    private void BatteryButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _suppressBatteryReopen = _vm.IsBatteryPopupOpen ||
                                 (DateTime.UtcNow - _batteryPopupClosedAt).TotalMilliseconds < 220;
    }

    private void BatteryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressBatteryReopen)
        {
            _suppressBatteryReopen = false;
            _vm.IsBatteryPopupOpen = false;
            return;
        }
        _vm.ToggleBatteryPopupCommand.Execute(null);
    }

    private void BatteryPopup_Closed(object? sender, EventArgs e)
    {
        _batteryPopupClosedAt = DateTime.UtcNow;
    }

    // Playlist single-click playback
    private void PlaylistItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PlaylistItem item })
        {
            _vm.PlayTrackCommand.Execute(item);
        }
    }

    // Hotkey capture inside Settings
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_vm.IsRecordingHotkey) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _vm.IsRecordingHotkey = false;
            e.Handled = true;
            return;
        }

        if (GlobalHotkeyService.IsModifierOnlyKey(key))
        {
            e.Handled = true;
            return;
        }

        var (mods, vk) = GlobalHotkeyService.FromWpfKey(Keyboard.Modifiers, key);
        _vm.TryApplyNewHotkey(mods, vk);
        e.Handled = true;
    }

    // Drag & Drop audio files or folders anywhere onto BIBI-player
    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            await _vm.AddAudioPathsAsync(paths, autoPlayFirstAdded: _vm.Playlist.Count == 0);
        }
    }

    private async void OpenAddFilesDialog()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add music files to BIBI-player",
            Multiselect = true,
            Filter = "Audio Files|*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|All Files|*.*"
        };

        if (dialog.ShowDialog(this) == true && dialog.FileNames.Length > 0)
        {
            await _vm.AddAudioPathsAsync(dialog.FileNames, autoPlayFirstAdded: _vm.Playlist.Count == 0);
        }
    }

    private async void OpenAddFolderDialog()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Add music folder to BIBI-player"
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            await _vm.AddAudioPathsAsync([dialog.FolderName], autoPlayFirstAdded: _vm.Playlist.Count == 0);
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        // Prevent Alt+F4 from permanently destroying MainWindow while app lives in System Tray.
        if (!AllowClose)
        {
            e.Cancel = true;
            _vm.SaveWindowPosition(Left, Top);
            Hide();
            return;
        }

        StopEqualizerAnimation();
        _vm.PropertyChanged -= OnViewModelPropertyChanged;
        _vm.ThemeChanged -= OnThemeChanged;
        _vm.AddFilesDialogRequested -= OpenAddFilesDialog;
        _vm.AddFolderDialogRequested -= OpenAddFolderDialog;
    }
}
