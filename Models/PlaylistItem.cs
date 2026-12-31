using CommunityToolkit.Mvvm.ComponentModel;

namespace BIBIPlayer.Models;

public partial class PlaylistItem : ObservableObject
{
    public required string FilePath { get; init; }

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _artist = string.Empty;

    [ObservableProperty]
    private TimeSpan _duration;

    [ObservableProperty]
    private string? _coverCachePath;

    [ObservableProperty]
    private bool _isPlaying;

    public string DisplayTitle =>
        string.IsNullOrWhiteSpace(Artist)
            ? Title
            : $"{Artist} - {Title}";
}
