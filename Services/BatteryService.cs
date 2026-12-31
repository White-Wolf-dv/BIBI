using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BIBIPlayer.Services;

public sealed record BatteryStatus(
    int Percentage,
    bool IsCharging,
    bool HasBattery,
    string SourceName,
    bool IsBluetooth = false);

public sealed partial class BatteryService
{
    [GeneratedRegex(@"\s+(Hands-Free AG Audio|Hands-Free AG|Hands-Free|AG Audio|Stereo|Avrcp Transport|Wireless Game|Wireless|Audio Device)$", RegexOptions.IgnoreCase)]
    private static partial Regex BtSuffixRegex();

    private const uint DIGCF_PRESENT = 0x02;
    private const uint DIGCF_ALLCLASSES = 0x04;
    private const uint SPDRP_FRIENDLYNAME = 0x0000000C;
    private const uint SPDRP_DEVICEDESC = 0x00000000;
    private const uint DEVPROP_TYPE_BYTE = 0x00000003;
    private const uint DEVPROP_TYPE_UINT32 = 0x00000007;
    private const uint DEVPROP_TYPE_GUID = 0x0000000D;

    // DEVPKEY_Bluetooth_Battery = {104EA319-6EE2-4701-BD47-8DDBF425BBE5}, pid 2
    private static readonly DevPropKey BluetoothBatteryKey = new()
    {
        fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
        pid = 2
    };

    // DEVPKEY_Device_ContainerId = {8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C}, pid 2
    private static readonly DevPropKey DeviceContainerIdKey = new()
    {
        fmtid = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),
        pid = 2
    };

    public (BatteryStatus Primary, List<BatteryStatus> BluetoothDevices, BatteryStatus? SystemBattery) ReadAllBatteries(
        IEnumerable<string>? preferredDeviceNames = null)
    {
        var preferredList = preferredDeviceNames?
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(CleanDeviceName)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList() ?? [];

        var btDevices = ReadConnectedBluetoothBatteries(preferredList);
        var sysBattery = ReadSystemBattery();

        if (btDevices.Count > 0)
            return (btDevices[0], btDevices, sysBattery);

        // Dedicated Bluetooth mode: when no BT device reports battery, keep primary marked unavailable
        // while preserving system battery (if laptop) inside the popup.
        return (new BatteryStatus(0, false, false, "No Bluetooth battery", IsBluetooth: false), btDevices, sysBattery);
    }

    public BatteryStatus ReadBestBattery(IEnumerable<string>? preferredDeviceNames = null)
    {
        var (primary, _, sys) = ReadAllBatteries(preferredDeviceNames);
        if (primary.HasBattery) return primary;
        if (sys is { HasBattery: true }) return sys;
        return primary;
    }

    // Fast targeted Bluetooth enumerators covering Classic HFP/A2DP and BLE GATT devices.
    private static readonly string[] BluetoothEnumerators = ["BTHENUM", "BTHHFENUM", "BTHLEDEVICE"];

    private static List<BatteryStatus> ReadConnectedBluetoothBatteries(List<string> preferredNames)
    {
        var results = new List<BatteryStatus>();
        var seenContainers = new HashSet<Guid>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var batKey = BluetoothBatteryKey;
        var containerKey = DeviceContainerIdKey;
        var propBuf = new byte[32];
        var nameBuf = new StringBuilder(512);

        foreach (var enumerator in BluetoothEnumerators)
        {
            IntPtr devInfo = IntPtr.Zero;
            try
            {
                devInfo = SetupDiGetClassDevs(IntPtr.Zero, enumerator, IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
                if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1))
                    continue;

                var data = new SpDevInfoData { cbSize = (uint)Marshal.SizeOf<SpDevInfoData>() };
                for (uint index = 0; SetupDiEnumDeviceInfo(devInfo, index, ref data); index++)
                {
                    if (!SetupDiGetDevicePropertyW(devInfo, ref data, ref batKey, out var propType, propBuf, (uint)propBuf.Length, out var reqSize, 0))
                        continue;

                    int rawPct;
                    if (propType == DEVPROP_TYPE_BYTE && reqSize >= 1)
                        rawPct = propBuf[0];
                    else if (propType == DEVPROP_TYPE_UINT32 && reqSize >= 4)
                        rawPct = (int)BitConverter.ToUInt32(propBuf, 0);
                    else
                        continue;

                    if (rawPct < 0 || rawPct > 100)
                        continue;

                    // Deduplicate multi-profile headsets by container ID (Hands-Free AG + LE node).
                    Guid? containerId = null;
                    if (SetupDiGetDevicePropertyW(devInfo, ref data, ref containerKey, out var cidType, propBuf, (uint)propBuf.Length, out var cidSize, 0) &&
                        cidType == DEVPROP_TYPE_GUID && cidSize >= 16)
                    {
                        containerId = new Guid(propBuf.AsSpan(0, 16));
                    }

                    nameBuf.Clear();
                    var rawName = "Bluetooth Device";
                    if (SetupDiGetDeviceRegistryPropertyW(devInfo, ref data, SPDRP_FRIENDLYNAME, out _, nameBuf, (uint)(nameBuf.Capacity * 2), out _) && nameBuf.Length > 0)
                    {
                        rawName = nameBuf.ToString();
                    }
                    else
                    {
                        nameBuf.Clear();
                        if (SetupDiGetDeviceRegistryPropertyW(devInfo, ref data, SPDRP_DEVICEDESC, out _, nameBuf, (uint)(nameBuf.Capacity * 2), out _) && nameBuf.Length > 0)
                            rawName = nameBuf.ToString();
                    }

                    var cleanName = CleanDeviceName(rawName);
                    if (containerId.HasValue && !seenContainers.Add(containerId.Value))
                        continue;
                    if (!containerId.HasValue && !seenNames.Add(cleanName))
                        continue;

                    results.Add(new BatteryStatus(rawPct, false, true, cleanName, IsBluetooth: true));
                }
            }
            catch
            {
                // Ignore transient SetupAPI enumeration errors.
            }
            finally
            {
                if (devInfo != IntPtr.Zero && devInfo != new IntPtr(-1))
                    SetupDiDestroyDeviceInfoList(devInfo);
            }
        }

        // Prioritize currently selected audio output Bluetooth device(s).
        return results
            .OrderByDescending(b => preferredNames.Any(p =>
                b.SourceName.Contains(p, StringComparison.OrdinalIgnoreCase) ||
                p.Contains(b.SourceName, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(b => b.SourceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string CleanDeviceName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Bluetooth Device";
        var cleaned = BtSuffixRegex().Replace(name.Trim(), "").Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? name.Trim() : cleaned;
    }

    private static BatteryStatus? ReadSystemBattery()
    {
        try
        {
            if (GetSystemPowerStatus(out var status))
            {
                var noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryLifePercent == 255;
                if (noBattery)
                    return null;

                var charging = status.ACLineStatus == 1 || (status.BatteryFlag & 8) != 0;
                var pct = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
                return new BatteryStatus(pct, charging, true, "PC Battery", IsBluetooth: false);
            }
        }
        catch
        {
            // Ignore P/Invoke issues.
        }

        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevInfoData deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDevicePropertyW(
        IntPtr deviceInfoSet,
        ref SpDevInfoData deviceInfoData,
        ref DevPropKey propertyKey,
        out uint propertyType,
        byte[] propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize,
        uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet,
        ref SpDevInfoData deviceInfoData,
        uint property,
        out uint propertyRegDataType,
        StringBuilder propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize);
}
