namespace BIBIPlayer.Models;

public sealed class AppSettings
{
    public bool IsLightTheme { get; set; } = false;
    public bool AutoUpdateEnabled { get; set; } = true;
    public string UpdateRepository { get; set; } = Services.UpdateService.DefaultRepository;
    public uint HotkeyModifiers { get; set; } = 0x0001; // MOD_ALT
    public uint HotkeyVirtualKey { get; set; } = 0x4D;  // VK_M
    public double Volume { get; set; } = 0.75;
    public bool IsMuted { get; set; } = false;
    public RepeatMode RepeatMode { get; set; } = RepeatMode.Off;
    public List<string> SelectedOutputDeviceIds { get; set; } = [];
    public string? LastTrackPath { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
}
