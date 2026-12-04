using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Unison;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Resources["Grain"] = CreateGrain();
        base.OnStartup(e);
    }

    /// <summary>
    /// A tiled, very faint noise texture laid over the panels so they read as matte
    /// bead-blasted metal rather than flat colour.
    /// </summary>
    static Brush CreateGrain()
    {
        const int size = 160;
        var random = new Random(7);
        var pixels = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            bool light = random.Next(2) == 0;
            byte v = light ? (byte)255 : (byte)0;
            pixels[i * 4 + 0] = v;
            pixels[i * 4 + 1] = v;
            pixels[i * 4 + 2] = v;
            pixels[i * 4 + 3] = (byte)random.Next(light ? 7 : 12); // alpha: barely visible
        }

        // Premultiply alpha for Pbgra32.
        for (int i = 0; i < size * size; i++)
        {
            byte a = pixels[i * 4 + 3];
            for (int c = 0; c < 3; c++) pixels[i * 4 + c] = (byte)(pixels[i * 4 + c] * a / 255);
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
        };
        brush.Freeze();
        return brush;
    }
}
