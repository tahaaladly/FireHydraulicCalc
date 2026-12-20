using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FireHydraulicCalc.Revit2026.Resources;

/// <summary>
/// Generates crisp runtime WPF icons for Revit Ribbon buttons without external PNG assets.
/// </summary>
public static class IconGenerator
{
    public static BitmapSource CreateRibbonIcon(string glyph, string hexColor, int size = 32)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bg = (Color)ColorConverter.ConvertFromString(hexColor)!;
            var brush = new SolidColorBrush(bg);
            dc.DrawRoundedRectangle(brush, null, new Rect(1, 1, size - 2, size - 2), 6, 6);

            var pen = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1.5);
            dc.DrawRoundedRectangle(null, pen, new Rect(2, 2, size - 4, size - 4), 5, 5);

            var text = new FormattedText(
                glyph,
                System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                size * 0.44,
                Brushes.White,
                1.0);

            var origin = new Point((size - text.Width) / 2.0, (size - text.Height) / 2.0);
            dc.DrawText(text, origin);
        }

        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
