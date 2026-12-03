using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static partial class AnnotationGraphics
{
    internal static Rect BubbleTextArea(Annotation bubble)
    {
        var bounds = BubbleBounds(bubble);
        var inset = Math.Min(8, Math.Min(bounds.Width, bounds.Height) / 4);
        bounds.Inflate(-inset, -inset);
        return bounds;
    }

    internal static Rect BubbleBody(Annotation bubble)
    {
        var bounds = BubbleBounds(bubble);
        var area = BubbleTextArea(bubble);
        var text = FormatText(bubble, Brushes.Black, area.Width);
        bounds.Height += Math.Max(0, text.Height - area.Height);
        return bounds;
    }

    private static Rect BubbleBounds(Annotation bubble) => new(ToPoint(bubble.Points[0]), ToPoint(bubble.Points[1]));

    private static void DrawSpeechBubble(DrawingContext context, Annotation bubble, SolidColorBrush fill)
    {
        var paper = new SolidColorBrush(Brand.ColorFor(IsLight(fill.Color) ? "Background" : "Foreground"));
        var area = BubbleTextArea(bubble);
        var text = FormatText(bubble, paper, area.Width);
        var body = BubbleBounds(bubble);
        body.Height += Math.Max(0, text.Height - area.Height);
        var radius = Math.Min(10, Math.Min(body.Width, body.Height) / 4);
        Geometry shape = new RectangleGeometry(body, radius, radius);
        var target = ToPoint(bubble.Points[2]);
        if (!body.Contains(target))
        {
            var center = body.TopLeft + new Vector(body.Width / 2, body.Height / 2);
            var direction = target - center;
            var edge = Math.Max(Math.Abs(direction.X) / (body.Width / 2), Math.Abs(direction.Y) / (body.Height / 2));
            var root = center + direction * (0.65 / edge);
            direction.Normalize();
            var wing = new Vector(-direction.Y, direction.X) * Math.Min(12, Math.Min(body.Width, body.Height) / 8);
            shape = Geometry.Combine(shape, Path(target, [root + wing, root - wing], true), GeometryCombineMode.Union, null);
        }

        context.DrawGeometry(fill, new Pen(paper, 1.5) { LineJoin = PenLineJoin.Round }, shape);
        DrawText(context, bubble, paper, area.TopLeft, text);
    }
}
