using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BIBIPlayer.Models;

namespace BIBIPlayer.Services;

public sealed partial class UpdateService : IDisposable
{
    [GeneratedRegex(@"github\.com[:/](?<owner>[^/\s]+)/(?<repo>[^/\s]+?)(?:\.git)?$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubUrlRegex();

    [GeneratedRegex(@"^(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)$")]
    private static partial Regex GitHubSlugRegex();

    [GeneratedRegex(@"^\d+(\.\d+){1,3}")]
    private static partial Regex VersionPrefixRegex();

    public const string DefaultRepository = "White-Wolf-dv/BIBI";

    private readonly HttpClient _http;
    private readonly string _updateDir;

    public string CurrentVersion { get; }

    public UpdateService()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        CurrentVersion = ver is not null ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "1.0.0";

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"BIBI-player/{CurrentVersion}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

        _updateDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BIBI-player",
            "updates");
        Directory.CreateDirectory(_updateDir);
    }

    public static string? NormalizeRepository(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().TrimEnd('/');

        var urlMatch = GitHubUrlRegex().Match(trimmed);
        if (urlMatch.Success)
            return $"{urlMatch.Groups["owner"].Value}/{urlMatch.Groups["repo"].Value}";

        var slugMatch = GitHubSlugRegex().Match(trimmed);
        if (slugMatch.Success)
            return $"{slugMatch.Groups["owner"].Value}/{slugMatch.Groups["repo"].Value}";

        return null;
    }

    public async Task<(UpdateInfo? Update, string? Error)> CheckForUpdatesAsync(
        string? repoInput,
        CancellationToken ct = default)
    {
        var repo = NormalizeRepository(string.IsNullOrWhiteSpace(repoInput) ? DefaultRepository : repoInput);
        if (repo is null)
            return (null, "No valid GitHub repository configured (use owner/repo).");

        try
        {
            var apiUrl = $"https://api.github.com/repos/{repo}/releases/latest";
            using var response = await _http.GetAsync(apiUrl, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return (null, "No published release found yet.");
            if (!response.IsSuccessStatusCode)
                return (null, $"GitHub returned {(int)response.StatusCode} ({response.ReasonPhrase}).");

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            var latestVersionText = CleanVersion(tagName);

            if (!IsNewerVersion(latestVersionText, CurrentVersion))
                return (null, null);

            var releaseNotes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
            if (!root.TryGetProperty("assets", out var assetsEl) || assetsEl.ValueKind != JsonValueKind.Array)
                return (null, $"Release {latestVersionText} has no downloadable assets.");

            JsonElement? chosenAsset = null;
            var bestScore = -1;
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                var lower = name.ToLowerInvariant();
                var score = 0;
                if (lower.EndsWith(".zip")) score += 4;
                else if (lower.EndsWith(".exe") || lower.EndsWith(".msi")) score += 3;
                else continue;

                if (lower.Contains("win")) score += 3;
                if (lower.Contains("x64")) score += 2;
                if (lower.Contains("bibi")) score += 1;

                if (score > bestScore)
                {
                    bestScore = score;
                    chosenAsset = asset;
                }
            }

            if (chosenAsset is null)
                return (null, $"Release {latestVersionText} has no Windows installer or archive.");

            var selected = chosenAsset.Value;
            var assetName = selected.GetProperty("name").GetString() ?? "update.zip";
            var downloadUrl = selected.GetProperty("browser_download_url").GetString() ?? "";
            var size = selected.TryGetProperty("size", out var sEl) ? sEl.GetInt64() : 0;

            string? sha256 = null;
            if (selected.TryGetProperty("digest", out var digestEl))
            {
                var digest = digestEl.GetString();
                if (!string.IsNullOrWhiteSpace(digest) &&
                    digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                {
                    sha256 = digest["sha256:".Length..].Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
                return (null, "Release asset download URL is missing.");

            return (new UpdateInfo
            {
                Version = latestVersionText,
                ReleaseNotes = releaseNotes,
                DownloadUrl = downloadUrl,
                AssetName = assetName,
                TotalBytes = size,
                ExpectedSha256 = sha256,
                IsPreview = false
            }, null);
        }
        catch (OperationCanceledException)
        {
            return (null, "Update check canceled.");
        }
        catch (Exception ex)
        {
            return (null, $"Update check failed: {ex.Message}");
        }
    }

    public async Task<(string? FilePath, string? Error)> DownloadUpdateAsync(
        UpdateInfo info,
        IProgress<(long ReceivedBytes, long TotalBytes)> progress,
        CancellationToken ct = default)
    {
        if (info.IsPreview)
        {
            // Simulated smooth progress strictly for UI preview mode.
            var total = info.TotalBytes > 0 ? info.TotalBytes : 100L * 1024 * 1024;
            const int steps = 40;
            for (var i = 1; i <= steps; i++)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(55, ct);
                progress.Report((total * i / steps, total));
            }
            return (null, null);
        }

        var safeFileName = Path.GetFileName(info.AssetName);
        if (string.IsNullOrWhiteSpace(safeFileName))
            safeFileName = "update.zip";
        var destPath = Path.Combine(_updateDir, safeFileName);
        var tmpPath = destPath + ".part";

        try
        {
            using var response = await _http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? info.TotalBytes;
            long received = 0;

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var src = await response.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tmpPath))
            {
                var buffer = new byte[64 * 1024];
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    hasher.AppendData(buffer, 0, read);
                    received += read;
                    progress.Report((received, Math.Max(0L, totalBytes)));
                }
            }

            if (!string.IsNullOrWhiteSpace(info.ExpectedSha256))
            {
                var actualHex = Convert.ToHexString(hasher.GetHashAndReset());
                if (!string.Equals(actualHex, info.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(tmpPath);
                    return (null, "SHA-256 verification failed. Download discarded.");
                }
            }

            File.Move(tmpPath, destPath, overwrite: true);
            return (destPath, null);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tmpPath);
            return (null, "Download canceled.");
        }
        catch (Exception ex)
        {
            TryDeleteFile(tmpPath);
            return (null, $"Download failed: {ex.Message}");
        }
    }

    public static bool LaunchInstallerAndPrepareRestart(string downloadedFilePath)
    {
        try
        {
            var currentExe = Environment.ProcessPath;
            var currentDir = Path.GetDirectoryName(currentExe);
            var pid = Environment.ProcessId;
            var ext = Path.GetExtension(downloadedFilePath).ToLowerInvariant();

            if (ext is ".exe" or ".msi")
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = downloadedFilePath,
                    UseShellExecute = true
                });
                return true;
            }

            if (ext == ".zip" && !string.IsNullOrWhiteSpace(currentDir) && !string.IsNullOrWhiteSpace(currentExe))
            {
                var scriptPath = Path.Combine(Path.GetDirectoryName(downloadedFilePath)!, "apply-update.ps1");
                var escapedZip = downloadedFilePath.Replace("'", "''");
                var escapedDir = currentDir.Replace("'", "''");
                var escapedExe = currentExe.Replace("'", "''");
                var script = $$"""
                    Wait-Process -Id {{pid}} -ErrorAction SilentlyContinue
                    Start-Sleep -Milliseconds 500
                    $tmp = Join-Path $env:TEMP ('bibi-update-' + [guid]::NewGuid().ToString('N'))
                    try {
                        Expand-Archive -LiteralPath '{{escapedZip}}' -DestinationPath $tmp -Force
                        $entries = Get-ChildItem -LiteralPath $tmp
                        $srcRoot = $tmp
                        if ($entries.Count -eq 1 -and $entries[0].PSIsContainer) {
                            $srcRoot = $entries[0].FullName
                        }
                        for ($i = 0; $i -lt 5; $i++) {
                            try {
                                Copy-Item -Path (Join-Path $srcRoot '*') -Destination '{{escapedDir}}' -Recurse -Force -ErrorAction Stop
                                break
                            } catch {
                                Start-Sleep -Milliseconds 400
                            }
                        }
                    } finally {
                        Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
                        Remove-Item -LiteralPath '{{escapedZip}}' -Force -ErrorAction SilentlyContinue
                    }
                    Start-Process -FilePath '{{escapedExe}}'
                    Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
                    """;
                File.WriteAllText(scriptPath, script);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                    UseShellExecute = true,
                    CreateNoWindow = true
                });
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    public UpdateInfo CreatePreviewUpdate() => new()
    {
        Version = "1.0.2",
        ReleaseNotes = "Preview of the in-app update dialog.",
        DownloadUrl = string.Empty,
        AssetName = "BIBI-player-1.0.2-win-x64.zip",
        TotalBytes = 100L * 1024 * 1024,
        IsPreview = true
    };

    private static string CleanVersion(string raw)
    {
        var trimmed = raw.Trim().TrimStart('v', 'V');
        var match = VersionPrefixRegex().Match(trimmed);
        return match.Success ? match.Value : trimmed;
    }

    private static bool IsNewerVersion(string candidate, string current)
    {
        if (Version.TryParse(NormalizeToSystemVersion(candidate), out var candVer) &&
            Version.TryParse(NormalizeToSystemVersion(current), out var currVer))
        {
            return candVer > currVer;
        }
        return !string.Equals(candidate, current, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeToSystemVersion(string v)
    {
        var parts = v.Split('.');
        return parts.Length switch
        {
            1 => $"{v}.0.0.0",
            2 => $"{v}.0.0",
            3 => $"{v}.0",
            _ => v
        };
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public void Dispose() => _http.Dispose();
}
