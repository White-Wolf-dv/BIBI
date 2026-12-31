using System.Text.RegularExpressions;
using BIBIPlayer.Models;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace BIBIPlayer.Services;

public sealed partial class AudioDeviceService : IMMNotificationClient, IDisposable
{
    [GeneratedRegex(@"^(?<prefix>[^()]+?)\s*\((?<inner>.+?)\)\s*$")]
    private static partial Regex EndpointNameRegex();

    [GeneratedRegex(@"\s+(High Definition Audio|Audio Device|Stereo|Hands-Free AG Audio|Hands-Free|Wireless Game|Wireless|Sound Device)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingNoiseRegex();

    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly object _debounceLock = new();
    private Timer? _debounceTimer;
    private bool _disposed;

    public event Action? DevicesChanged;

    public AudioDeviceService()
    {
        try
        {
            _enumerator.RegisterEndpointNotificationCallback(this);
        }
        catch
        {
            // Device hot-plug notifications may fail in restricted environments.
        }
    }

    public List<AudioDeviceItem> GetActiveRenderDevices(IEnumerable<string>? selectedIds = null)
    {
        var selectedSet = selectedIds is not null
            ? new HashSet<string>(selectedIds, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string? defaultId = GetDefaultRenderDeviceId();
        var results = new List<AudioDeviceItem>();

        try
        {
            foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    var fullName = device.FriendlyName ?? device.ID;
                    var isDefault = defaultId is not null &&
                                    string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase);

                    results.Add(new AudioDeviceItem
                    {
                        Id = device.ID,
                        Name = FormatShortName(fullName),
                        FullName = fullName,
                        IsDefault = isDefault,
                        IsSelected = selectedSet.Contains(device.ID)
                    });
                }
            }
        }
        catch
        {
            // Ignore enumeration glitches during device transitions.
        }

        // Disambiguate any devices that collapsed to the same short display name
        foreach (var group in results.GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            foreach (var item in group)
            {
                var match = EndpointNameRegex().Match(item.FullName);
                if (match.Success)
                {
                    var prefix = match.Groups["prefix"].Value.Trim();
                    item.Name = Shorten(prefix, 24);
                }
            }
        }

        return results
            .OrderByDescending(d => d.IsSelected)
            .ThenByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string? GetDefaultRenderDeviceId()
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device?.ID;
        }
        catch
        {
            return null;
        }
    }

    public MMDevice? TryGetDevice(string id)
    {
        try
        {
            var device = _enumerator.GetDevice(id);
            if (device.State != DeviceState.Active)
            {
                device.Dispose();
                return null;
            }
            return device;
        }
        catch
        {
            return null;
        }
    }

    public static string FormatShortName(string friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
            return "Audio Device";

        // Match "Role (Device Name)" e.g., "Headphones (QCY-T13 ANC Stereo)"
        var match = EndpointNameRegex().Match(friendlyName);
        if (match.Success)
        {
            var prefix = match.Groups["prefix"].Value.Trim();
            var inner = match.Groups["inner"].Value.Trim();

            // Clean trailing generic words to keep popup labels crisp.
            inner = TrailingNoiseRegex().Replace(inner, "").Trim();

            var isDisplayOutput =
                prefix.Contains("HDMI", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("Display", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("Monitor", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("TV", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("LG ", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("Samsung", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("ASUS", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("DELL", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("ACER", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("BENQ", StringComparison.OrdinalIgnoreCase) ||
                prefix.Contains("SONY", StringComparison.OrdinalIgnoreCase);

            if (isDisplayOutput)
            {
                return Shorten(prefix.Contains("HDMI", StringComparison.OrdinalIgnoreCase)
                    ? prefix
                    : (prefix.Length <= 16 ? $"{prefix} - HDMI" : prefix), 22);
            }

            if (inner.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                inner.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                inner.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
                inner.Equals("Realtek(R) Audio", StringComparison.OrdinalIgnoreCase) ||
                inner.Equals("Realtek Audio", StringComparison.OrdinalIgnoreCase))
            {
                return Shorten(prefix, 22);
            }

            return Shorten(string.IsNullOrWhiteSpace(inner) ? prefix : inner, 22);
        }

        return Shorten(friendlyName, 22);
    }

    private static string Shorten(string text, int maxLength)
    {
        text = text.Trim();
        return text.Length <= maxLength ? text : text[..(maxLength - 1)].TrimEnd() + "…";
    }

    private void RaiseDevicesChangedDebounced()
    {
        lock (_debounceLock)
        {
            if (_disposed) return;
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ => DevicesChanged?.Invoke(), null, 350, Timeout.Infinite);
        }
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => RaiseDevicesChangedDebounced();
    public void OnDeviceAdded(string pwstrDeviceId) => RaiseDevicesChangedDebounced();
    public void OnDeviceRemoved(string deviceId) => RaiseDevicesChangedDebounced();
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia)
            RaiseDevicesChangedDebounced();
    }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        lock (_debounceLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }

        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch
        {
            // Ignore shutdown errors.
        }

        _enumerator.Dispose();
    }
}
