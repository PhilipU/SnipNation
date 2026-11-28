using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

internal enum ImageHandle
{
    TopLeft,
    TopRight,
    BottomRight,
    BottomLeft,
    Rotate
}

internal static class ImageTransform
{
    internal static void DrawHandles(DrawingContext context, Annotation annotation, double zoom)
    {
        var bounds = AnnotationGraphics.ImageBounds(annotation);
        var accent = Brand.BrushFor("AccentBrush");
        var outline = new Pen(Brand.BrushFor("PaneBrush"), 1.5 / zoom);
        var line = new Pen(accent, 1.5 / zoom);
        var radius = 5.5 / zoom;
        var middle = TopMiddle(bounds);
        var rotate = RotationHandle(bounds, zoom);
        context.PushTransform(new MatrixTransform(AnnotationGraphics.ImageRotation(annotation)));
        context.DrawRectangle(null, new Pen(outline.Brush, 3 / zoom), bounds);
        context.DrawRectangle(null, line, bounds);
        context.DrawLine(line, middle, rotate);
        foreach (var corner in Corners(bounds))
            context.DrawRectangle(accent, outline, new Rect(corner.X - radius, corner.Y - radius, 2 * radius, 2 * radius));
        context.DrawEllipse(accent, outline, rotate, radius, radius);
        context.Pop();
    }

    internal static ImageHandle? HitHandle(Annotation annotation, Point cursor, double zoom)
    {
        var bounds = AnnotationGraphics.ImageBounds(annotation);
        var inverse = AnnotationGraphics.ImageRotation(annotation);
        inverse.Invert();
        var point = inverse.Transform(cursor);
        var tolerance = 8 / zoom;
        if ((point - RotationHandle(bounds, zoom)).Length <= tolerance)
            return ImageHandle.Rotate;

        ImageHandle? nearest = null;
        var corners = Corners(bounds);
        for (var index = 0; index < corners.Length; index++)
        {
            var distance = (point - corners[index]).Length;
            if (distance <= tolerance)
            {
                nearest = (ImageHandle)index;
                tolerance = distance;
            }
        }
        return nearest;
    }

    internal static Annotation Drag(Annotation annotation, ImageHandle handle, Point start, Point cursor, bool keepAspect)
    {
        var image = annotation.Image!;
        if (handle == ImageHandle.Rotate)
        {
            var origin = annotation.Points[0];
            var first = Math.Atan2(start.Y - origin.Y, start.X - origin.X);
            var next = Math.Atan2(cursor.Y - origin.Y, cursor.X - origin.X);
            var angle = Math.IEEERemainder(image.Rotation + (next - first) * 180 / Math.PI, 360);
            return annotation with { Image = image with { Rotation = angle } };
        }

        // Resize in the image's axes while keeping the diagonally opposite corner fixed.
        var rotation = AnnotationGraphics.ImageRotation(annotation);
        var inverse = rotation;
        inverse.Invert();
        var corners = Corners(AnnotationGraphics.ImageBounds(annotation));
        var fixedCorner = corners[((int)handle + 2) % 4];
        var diagonal = corners[(int)handle] - fixedCorner;
        var extent = diagonal + (inverse.Transform(cursor) - inverse.Transform(start));
        if (keepAspect)
            extent = diagonal * Math.Max(Math.Max(1 / image.Width, 1 / image.Height),
                Vector.Multiply(diagonal, extent) / diagonal.LengthSquared);

        var signX = Math.Sign(diagonal.X);
        var signY = Math.Sign(diagonal.Y);
        var width = Math.Max(1, extent.X * signX);
        var height = Math.Max(1, extent.Y * signY);
        var center = rotation.Transform(fixedCorner + new Vector(width * signX / 2, height * signY / 2));
        return annotation with { Points = [new(center.X, center.Y)], Image = image with { Width = width, Height = height } };
    }

    private static Point[] Corners(Rect bounds) => [bounds.TopLeft, bounds.TopRight, bounds.BottomRight, bounds.BottomLeft];

    private static Point TopMiddle(Rect bounds) => new(bounds.X + bounds.Width / 2, bounds.Top);

    private static Point RotationHandle(Rect bounds, double zoom) => TopMiddle(bounds) - new Vector(0, 17 / zoom);
}
