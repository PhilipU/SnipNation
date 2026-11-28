using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static partial class AnnotationGraphics
{
    internal static Rect ImageBounds(Annotation annotation)
    {
        var center = annotation.Points[0];
        var image = annotation.Image!;
        return new Rect(center.X - image.Width / 2, center.Y - image.Height / 2, image.Width, image.Height);
    }

    internal static Matrix ImageRotation(Annotation annotation)
    {
        var rotation = Matrix.Identity;
        var center = annotation.Points[0];
        rotation.RotateAt(annotation.Image!.Rotation, center.X, center.Y);
        return rotation;
    }

    private static void DrawPastedImage(DrawingContext context, Annotation annotation, PastedImage image)
    {
        if (Images.ReadPastedImage(image) is not { } bitmap)
            return;

        var bounds = ImageBounds(annotation);
        context.PushTransform(new MatrixTransform(ImageRotation(annotation)));
        if (image.Shadow)
        {
            var color = Brand.ColorFor("Background");
            color.A = 18;
            var brush = new SolidColorBrush(color);
            var shadow = bounds;
            shadow.Offset(4, 6);
            for (var radius = 7; radius > 0; radius--)
            {
                var edge = shadow;
                edge.Inflate(radius, radius);
                context.DrawRoundedRectangle(brush, null, edge, radius, radius);
            }
        }
        context.DrawImage(bitmap, bounds);
        if (image.Border)
            context.DrawRectangle(null, new Pen(new SolidColorBrush(ToColor(annotation.Argb)), annotation.Size), bounds);
        context.Pop();
    }
}
