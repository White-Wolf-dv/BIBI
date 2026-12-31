using CommunityToolkit.Mvvm.ComponentModel;

namespace BIBIPlayer.Models;

public partial class AudioDeviceItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public required string FullName { get; init; }
    public bool IsDefault { get; init; }

    [ObservableProperty]
    private bool _isSelected;
}
