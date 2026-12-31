using BIBIPlayer.Models;
using BIBIPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BIBIPlayer.ViewModels;

public partial class UpdateViewModel : ObservableObject
{
    private readonly UpdateService _updateService;
    private readonly UpdateInfo _info;
    private CancellationTokenSource? _cts;
    private string? _downloadedPath;

    [ObservableProperty] private string _version;
    [ObservableProperty] private double _progressRatio;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private string _primaryButtonText = "Update";
    [ObservableProperty] private string _secondaryButtonText = "Cancel";
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private bool _isCompleted;
    [ObservableProperty] private string _statusText = string.Empty;

    public bool IsPreview => _info.IsPreview;

    public event Action? CloseRequested;
    public event Action? RestartAndQuitRequested;

    public UpdateViewModel(UpdateService updateService, UpdateInfo info)
    {
        _updateService = updateService;
        _info = info;
        _version = info.Version;

        var totalMb = FormatMb(info.TotalBytes > 0 ? info.TotalBytes : 100L * 1024 * 1024);
        if (info.IsPreview)
        {
            _progressRatio = 0.5;
            _progressText = $"50MB/{totalMb}";
        }
        else
        {
            _progressRatio = 0.0;
            _progressText = $"0MB/{totalMb}";
        }
    }

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (IsDownloading) return;

        if (IsCompleted)
        {
            if (_info.IsPreview)
            {
                CloseRequested?.Invoke();
                return;
            }

            if (!string.IsNullOrWhiteSpace(_downloadedPath) &&
                UpdateService.LaunchInstallerAndPrepareRestart(_downloadedPath))
            {
                RestartAndQuitRequested?.Invoke();
                return;
            }

            StatusText = "Unable to launch installer automatically.";
            return;
        }

        IsDownloading = true;
        PrimaryButtonText = "Downloading...";
        StatusText = _info.IsPreview ? "Preview mode — simulating download" : string.Empty;
        _cts = new CancellationTokenSource();

        var progress = new Progress<(long Received, long Total)>(p =>
        {
            if (p.Total > 0)
            {
                ProgressRatio = Math.Clamp((double)p.Received / p.Total, 0.0, 1.0);
                ProgressText = $"{FormatMb(p.Received)}/{FormatMb(p.Total)}";
            }
            else
            {
                ProgressRatio = 0.0;
                ProgressText = FormatMb(p.Received);
            }
        });

        var (path, err) = await _updateService.DownloadUpdateAsync(_info, progress, _cts.Token);
        IsDownloading = false;

        if (!string.IsNullOrWhiteSpace(err))
        {
            PrimaryButtonText = "Retry";
            StatusText = err;
            return;
        }

        _downloadedPath = path;
        ProgressRatio = 1.0;
        IsCompleted = true;
        PrimaryButtonText = _info.IsPreview ? "Done" : "Install & Restart";
        SecondaryButtonText = "Close";
        StatusText = _info.IsPreview ? "Preview finished." : "Ready to install.";
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsDownloading)
        {
            _cts?.Cancel();
            return;
        }
        CloseRequested?.Invoke();
    }

    private static string FormatMb(long bytes)
    {
        var mb = bytes / (1024.0 * 1024.0);
        return mb >= 10 ? $"{mb:0}MB" : $"{mb:0.0}MB";
    }
}
