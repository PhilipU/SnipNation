using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static partial class AnnotationGraphics
{
    internal static Rect BubbleTextArea(Annotation bubble) => LayoutBubble(bubble, Brushes.Black).TextArea;

    internal static Rect BubbleBody(Annotation bubble) => LayoutBubble(bubble, Brushes.Black).Body;

    private static (Rect Body, Rect TextArea, FormattedText Text) LayoutBubble(Annotation bubble, Brush ink)
    {
        var body = new Rect(ToPoint(bubble.Points[0]), ToPoint(bubble.Points[1]));
        var inset = Math.Min(8, Math.Min(body.Width, body.Height) / 4);
        var margin = bubble.Bubble switch
        {
            SpeechBubbleShape.Oval => 0.16,
            SpeechBubbleShape.Cloud => 0.23,
            SpeechBubbleShape.Burst => 0.28,
            SpeechBubbleShape.Star => 0.34,
            _ => 0
        };
        var paddingX = Math.Max(inset, margin * body.Width);
        var text = FormatText(bubble, ink, body.Width - 2 * paddingX);
        body.Height = Math.Max(body.Height, Math.Max(text.Height + 2 * inset, text.Height / (1 - 2 * margin)));
        var area = body;
        area.Inflate(-paddingX, -Math.Max(inset, margin * body.Height));
        return (body, area, text);
    }

    private static void DrawSpeechBubble(DrawingContext context, Annotation bubble, SolidColorBrush fill)
    {
        var paper = new SolidColorBrush(Brand.ColorFor(IsLight(fill.Color) ? "Background" : "Foreground"));
        var (body, area, text) = LayoutBubble(bubble, paper);
        var radius = Math.Min(10, Math.Min(body.Width, body.Height) / 4);
        Geometry shape = bubble.Bubble switch
        {
            SpeechBubbleShape.Oval => new EllipseGeometry(body),
            SpeechBubbleShape.Cloud => CloudOutline(body, isFilled: true),
            SpeechBubbleShape.Burst => SpikedBubble(body, 12, 0.68),
            SpeechBubbleShape.Star => SpikedBubble(body, 5, 0.50),
            _ => new RectangleGeometry(body, radius, radius)
        };
        var target = ToPoint(bubble.Points[2]);
        var rounded = bubble.Bubble == SpeechBubbleShape.RoundedRectangle;
        if (!(rounded ? body.Contains(target) : shape.FillContains(target)))
        {
            var center = body.TopLeft + new Vector(body.Width / 2, body.Height / 2);
            var direction = target - center;
            var edge = Math.Max(Math.Abs(direction.X) / (body.Width / 2), Math.Abs(direction.Y) / (body.Height / 2));
            var root = center + direction * ((rounded ? 0.65 : 0.25) / edge);
            direction.Normalize();
            var wing = new Vector(-direction.Y, direction.X) * Math.Min(12, Math.Min(body.Width, body.Height) / 8);
            shape = Geometry.Combine(shape, Path(target, [root + wing, root - wing], true), GeometryCombineMode.Union, null);
        }

        context.DrawGeometry(fill, new Pen(paper, 1.5) { LineJoin = PenLineJoin.Round }, shape);
        DrawText(context, bubble, paper, area.TopLeft, text);
    }

    private static Geometry SpikedBubble(Rect body, int tips, double innerRadius)
    {
        var center = body.TopLeft + new Vector(body.Width / 2, body.Height / 2);
        var points = new Point[tips * 2];
        for (var index = 0; index < points.Length; index++)
        {
            var angle = -Math.PI / 2 + index * Math.PI / tips;
            var radius = index % 2 == 0 ? 1 : innerRadius;
            points[index] = center + new Vector(Math.Cos(angle) * body.Width / 2, Math.Sin(angle) * body.Height / 2) * radius;
        }
        return Path(points[0], points[1..], true);
    }
}
