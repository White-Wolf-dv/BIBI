namespace BIBIPlayer.Models;

public sealed class UpdateInfo
{
    public required string Version { get; init; }
    public string ReleaseNotes { get; init; } = string.Empty;
    public required string DownloadUrl { get; init; }
    public required string AssetName { get; init; }
    public long TotalBytes { get; init; }
    public string? ExpectedSha256 { get; init; }
    public bool IsPreview { get; init; }
}
