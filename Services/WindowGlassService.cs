using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BIBIPlayer.Services;

public static class WindowGlassService
{
    private static ImageBrush? _cachedNoiseBrush;

    public static bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;

    public static ImageBrush GetGlassNoiseBrush()
    {
        if (_cachedNoiseBrush is not null)
            return _cachedNoiseBrush;

        const int size = 128;
        var pixels = new byte[size * size * 4];
        var rng = new Random(0xB1B1);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var shade = rng.Next(180, 255);
            pixels[i] = (byte)shade;
            pixels[i + 1] = (byte)shade;
            pixels[i + 2] = (byte)shade;
            pixels[i + 3] = (byte)rng.Next(0, 11); // ultra-subtle tactile grain (~3% max)
        }

        var bitmap = BitmapSource.Create(
            size,
            size,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            size * 4);
        bitmap.Freeze();

        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        _cachedNoiseBrush = brush;
        return brush;
    }

    public static void PositionOrClampToWorkArea(Window window, double? savedLeft, double? savedTop)
    {
        if (savedLeft.HasValue && savedTop.HasValue)
        {
            var left = savedLeft.Value;
            var top = savedTop.Value;
            var vLeft = SystemParameters.VirtualScreenLeft;
            var vTop = SystemParameters.VirtualScreenTop;
            var vRight = vLeft + SystemParameters.VirtualScreenWidth;
            var vBottom = vTop + SystemParameters.VirtualScreenHeight;

            if (left + window.Width >= vLeft + 40 &&
                left <= vRight - 40 &&
                top + window.Height >= vTop + 40 &&
                top <= vBottom - 40)
            {
                window.Left = left;
                window.Top = top;
                return;
            }
        }

        // Default position mirrors the Figma mockup: upper-left desktop area.
        var workArea = SystemParameters.WorkArea;
        window.Left = workArea.Left + 32;
        window.Top = workArea.Top + 32;
    }
}
