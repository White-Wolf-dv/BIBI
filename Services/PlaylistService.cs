using System.Text.Json;

namespace BIBIPlayer.Services;

public sealed class PlaylistService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _playlistPath;

    public PlaylistService()
    {
        var appDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BIBI-player");
        Directory.CreateDirectory(appDir);
        _playlistPath = Path.Combine(appDir, "playlist.json");
    }

    public List<string> LoadPaths()
    {
        try
        {
            if (File.Exists(_playlistPath))
            {
                var json = File.ReadAllText(_playlistPath);
                var list = JsonSerializer.Deserialize<List<string>>(json, JsonOptions);
                if (list is not null)
                    return list.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
            }
        }
        catch
        {
            // Ignore corrupted playlist file.
        }

        return [];
    }

    public void SavePaths(IEnumerable<string> paths)
    {
        try
        {
            var tmp = _playlistPath + ".tmp";
            var json = JsonSerializer.Serialize(paths.ToList(), JsonOptions);
            File.WriteAllText(tmp, json);
            File.Move(tmp, _playlistPath, overwrite: true);
        }
        catch
        {
            // Ignore IO errors during shutdown.
        }
    }

    public static List<string> ExpandAudioPaths(IEnumerable<string> inputs)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in inputs)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;

            if (File.Exists(raw))
            {
                var ext = Path.GetExtension(raw);
                if (MetadataService.SupportedExtensions.Contains(ext) && seen.Add(raw))
                    results.Add(raw);
            }
            else if (Directory.Exists(raw))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(raw, "*.*", SearchOption.AllDirectories))
                    {
                        var ext = Path.GetExtension(file);
                        if (MetadataService.SupportedExtensions.Contains(ext) && seen.Add(file))
                            results.Add(file);
                    }
                }
                catch
                {
                    // Skip unreadable directories.
                }
            }
        }

        return results;
    }
}
