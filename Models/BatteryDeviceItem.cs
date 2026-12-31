using System.Windows.Media;

namespace BIBIPlayer.Models;

public sealed record BatteryDeviceItem(
    string Name,
    int Percentage,
    bool IsCharging,
    bool IsBluetooth)
{
    private static readonly SolidColorBrush GoodBrush = CreateFrozenBrush(34, 197, 94);
    private static readonly SolidColorBrush LowBrush = CreateFrozenBrush(245, 158, 11);
    private static readonly SolidColorBrush CriticalBrush = CreateFrozenBrush(239, 68, 68);

    public string PercentText => $"{Percentage}%";
    public string Subtitle => IsBluetooth ? "Bluetooth" : (IsCharging ? "Charging" : "System");
    public double BarWidth => Math.Max(2.0, 12.7 * (Math.Clamp(Percentage, 0, 100) / 100.0));

    public Brush AccentBrush => Percentage <= 15
        ? CriticalBrush
        : (Percentage <= 30 ? LowBrush : GoodBrush);

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
