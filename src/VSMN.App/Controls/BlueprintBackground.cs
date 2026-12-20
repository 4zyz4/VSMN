using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace VSMN.App.Controls;

/// <summary>Engineering grid background drawn behind the whole window. Kept
/// deliberately faint so text and cards stay in front.</summary>
public sealed class BlueprintBackground : Control
{
    private static readonly IPen MinorPen = new Pen(new SolidColorBrush(Color.FromArgb(13, 255, 255, 255)), 1);
    private static readonly IPen MajorPen = new Pen(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), 1);
    private static readonly IPen MarkPen = new Pen(new SolidColorBrush(Color.FromArgb(90, 244, 237, 23)), 2);

    static BlueprintBackground()
    {
        AffectsRender<BlueprintBackground>(BoundsProperty);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1 || height <= 1) return;

        const double step = 40;
        var columnIndex = 0;
        for (double x = 24; x < width; x += step, columnIndex++)
            context.DrawLine(columnIndex % 5 == 0 ? MajorPen : MinorPen, new Point(x, 0), new Point(x, height));

        var rowIndex = 0;
        for (double y = 20; y < height; y += step, rowIndex++)
            context.DrawLine(rowIndex % 5 == 0 ? MajorPen : MinorPen, new Point(0, y), new Point(width, y));

        // Corner registration ticks.
        context.DrawLine(MarkPen, new Point(24, 20), new Point(40, 20));
        context.DrawLine(MarkPen, new Point(24, 20), new Point(24, 36));
        context.DrawLine(MarkPen, new Point(width - 24, height - 20), new Point(width - 40, height - 20));
        context.DrawLine(MarkPen, new Point(width - 24, height - 20), new Point(width - 24, height - 36));
    }
}
