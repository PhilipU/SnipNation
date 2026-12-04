using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

internal static class AnnotationPreview
{
    private static readonly Lazy<BitmapSource> FilterSample = new(CreateFilterSample);

    internal static DrawingImage Render(AnnotationKind kind, AnnotationStyle style, int number = 1)
    {
        const double width = 88;
        const double height = 48;
        var (_, text, controlSize) = style.Control is { } control
            ? AnnotationGraphics.ControlDefaults(control.Shape)
            : ("", "Aa", default(Size));
        ImagePoint[] points = kind switch
        {
            AnnotationKind.Text => [new(0, 0)],
            AnnotationKind.SpeechBubble => [new(0, 0), new(74, 40), new(15, 56)],
            AnnotationKind.Highlight or AnnotationKind.Obscure => [new(0, 0), new(width, height)],
            AnnotationKind.Freehand => [new(0, 4), new(9, 9), new(18, 7), new(29, -5), new(41, -8), new(53, -4), new(64, -8)],
            AnnotationKind.Eraser => [new(0, 0), new(48, 0)],
            AnnotationKind.Frame or AnnotationKind.Shape => [new(0, 0), new(64, 31)],
            AnnotationKind.Number => [new(0, 0), new(49, 13)],
            AnnotationKind.Control => [new(0, 0), new(controlSize.Width, controlSize.Height)],
            _ => [new(0, 14), new(64, 0)]
        };
        if (kind == AnnotationKind.SpeechBubble)
            style = style with { Size = Math.Min(style.Size, 18) };
        var annotation = style.CreateAnnotation(kind, points, text: text, number: kind == AnnotationKind.Number ? number : 0);
        var mark = AnnotationGraphics.Create(annotation);
        var bounds = mark.Bounds;
        var outlinedText = kind == AnnotationKind.Text && style.Outline;
        var useDarkPaper = AnnotationGraphics.IsLight(AnnotationGraphics.ToColor(style.Argb)) != outlinedText;
        var paper = new SolidColorBrush(Brand.ColorFor(useDarkPaper ? "Background" : "LightBackground"));
        var sample = new DrawingGroup();
        using (var context = sample.Open())
        {
            context.DrawRectangle(paper, null, new Rect(0, 0, width, height));
            if (kind == AnnotationKind.Obscure && style.Filter != ObscureFilter.Cover)
                Images.Draw(context, FilterSample.Value, new Size(width, height), [annotation]);
            else if (kind == AnnotationKind.Highlight)
            {
                var color = new SolidColorBrush(AnnotationGraphics.ToColor(style.Argb | 0xFF000000));
                context.PushTransform(new MatrixTransform(1.7, 0, 0, 1.7, 23.6, 3.6));
                context.DrawGeometry(null, new Pen(color, 2) { LineJoin = PenLineJoin.Round },
                    SvgIconExtension.GetIcon("highlight"));
                context.Pop();
            }
            else if (kind == AnnotationKind.Obscure)
            {
                context.DrawDrawing(mark);
            }
            else if (!bounds.IsEmpty)
            {
                var scale = Math.Min(1, Math.Min((width - 16) / bounds.Width, (height - 10) / bounds.Height));
                var x = (width - bounds.Width * scale) / 2 - bounds.X * scale;
                var y = (height - bounds.Height * scale) / 2 - bounds.Y * scale;
                context.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
                context.DrawDrawing(mark);
                context.Pop();
            }
        }
        var image = new DrawingImage(sample);
        image.Freeze();
        return image;
    }

    private static BitmapSource CreateFilterSample()
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(Brand.ColorFor("Foreground")), null, new Rect(0, 0, 88, 48));
            var text = new FormattedText("Sample\nimage", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Brand.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 17,
                new SolidColorBrush(Brand.ColorFor("Background")), 1);
            drawing.DrawText(text, new Point(10, 3));
        }
        var bitmap = new RenderTargetBitmap(88, 48, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
