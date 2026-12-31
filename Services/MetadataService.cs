using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using BIBIPlayer.Models;
using NAudio.Wave;

namespace BIBIPlayer.Services;

public sealed class MetadataService
{
    private readonly string _coverCacheDir;

    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".aiff", ".aif"
    };

    public MetadataService()
    {
        _coverCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BIBI-player",
            "covers");
        Directory.CreateDirectory(_coverCacheDir);
    }

    public PlaylistItem ReadTrack(string filePath)
    {
        var item = new PlaylistItem
        {
            FilePath = filePath,
            Title = Path.GetFileNameWithoutExtension(filePath)
        };

        // Fallback split "Artist - Title" from filename
        var fileBase = Path.GetFileNameWithoutExtension(filePath);
        var sepIdx = fileBase.IndexOf(" - ", StringComparison.Ordinal);
        if (sepIdx > 0 && sepIdx + 3 < fileBase.Length)
        {
            item.Artist = fileBase[..sepIdx].Trim();
            item.Title = fileBase[(sepIdx + 3)..].Trim();
        }

        try
        {
            using var tagFile = TagLib.File.Create(filePath);
            if (!string.IsNullOrWhiteSpace(tagFile.Tag.Title))
                item.Title = tagFile.Tag.Title.Trim();

            var firstArtist = tagFile.Tag.Performers?.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
            if (!string.IsNullOrWhiteSpace(firstArtist))
                item.Artist = firstArtist.Trim();

            if (tagFile.Properties?.Duration > TimeSpan.Zero)
                item.Duration = tagFile.Properties.Duration;

            var pic = tagFile.Tag.Pictures?.FirstOrDefault(p => p.Data is { Count: > 0 });
            if (pic is not null)
            {
                item.CoverCachePath = CacheCoverImage(filePath, pic.MimeType, pic.Data.Data);
            }
        }
        catch
        {
            // Fall back to NAudio duration reading if TagLib fails.
            try
            {
                using var reader = new AudioFileReader(filePath);
                item.Duration = reader.TotalTime;
            }
            catch
            {
                // Ignore corrupt file; error will surface on playback.
            }
        }

        return item;
    }

    private string? CacheCoverImage(string audioPath, string? mimeType, byte[] data)
    {
        try
        {
            var info = new FileInfo(audioPath);
            var key = $"{audioPath.ToLowerInvariant()}|{info.LastWriteTimeUtc.Ticks}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
            var ext = mimeType?.Contains("png", StringComparison.OrdinalIgnoreCase) == true ? ".png" : ".jpg";
            var cachePath = Path.Combine(_coverCacheDir, $"{hash}{ext}");

            if (!File.Exists(cachePath))
            {
                var tmp = cachePath + ".tmp";
                File.WriteAllBytes(tmp, data);
                File.Move(tmp, cachePath, overwrite: true);
            }
            return cachePath;
        }
        catch
        {
            return null;
        }
    }

    public static BitmapImage? LoadBitmap(string? path, int decodePixelWidth = 384)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path!, UriKind.Absolute);
            image.DecodePixelWidth = decodePixelWidth;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
