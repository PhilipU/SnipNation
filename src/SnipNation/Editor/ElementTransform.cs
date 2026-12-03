using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

internal enum ElementHandle
{
    TopLeft,
    TopRight,
    BottomRight,
    BottomLeft,
    Rotate,
    Start,
    End,
    Connector
}

internal static class ElementTransform
{
    internal static void DrawHandles(DrawingContext context, Annotation annotation, double zoom, bool allowRotation = true)
    {
        var accent = Brand.BrushFor("AccentBrush");
        var outline = new Pen(Brand.BrushFor("PaneBrush"), 1.5 / zoom);
        var radius = 5.5 / zoom;
        if (ConnectorHandle(annotation, zoom) is { } connector)
        {
            var fill = annotation is { Kind: AnnotationKind.Number, Points.Length: 1 }
                ? new SolidColorBrush(Brand.ColorFor(AnnotationGraphics.IsLight(AnnotationGraphics.ToColor(annotation.Argb))
                    ? "Background" : "Foreground"))
                : accent;
            var dark = new Pen(new SolidColorBrush(Brand.ColorFor("Background")), 1.5 / zoom);
            var light = new Pen(new SolidColorBrush(Brand.ColorFor("Foreground")), 1 / zoom);
            context.DrawEllipse(fill, dark, connector, 5 / zoom, 5 / zoom);
            context.DrawEllipse(null, light, connector, 3.5 / zoom, 3.5 / zoom);
        }
        if (annotation.Kind is AnnotationKind.Arrow or AnnotationKind.Line)
        {
            var ends = Endpoints(annotation);
            DrawGrip(context, ends.Start, radius, accent, outline);
            DrawGrip(context, ends.End, radius, accent, outline);
            return;
        }

        var (bounds, placement) = Frame(annotation);
        if (bounds.IsEmpty)
            return;

        var line = new Pen(accent, 1.5 / zoom);
        var corners = Corners(bounds);
        placement.Transform(corners);
        var frame = new StreamGeometry();
        using (var geometry = frame.Open())
        {
            geometry.BeginFigure(corners[0], isFilled: false, isClosed: true);
            geometry.PolyLineTo(corners[1..], isStroked: true, isSmoothJoin: false);
        }
        context.DrawGeometry(null, new Pen(outline.Brush, 3 / zoom), frame);
        context.DrawGeometry(null, line, frame);
        foreach (var corner in corners)
            DrawGrip(context, corner, radius, accent, outline);
        if (allowRotation)
        {
            var middle = corners[0] + (corners[1] - corners[0]) / 2;
            var rotate = RotationHandle(corners, zoom);
            context.DrawLine(line, middle, rotate);
            context.DrawEllipse(accent, outline, rotate, radius, radius);
        }
    }

    internal static void DrawGrip(DrawingContext context, Point center, double radius, Brush fill, Pen outline) =>
        context.DrawRectangle(fill, outline, new Rect(center.X - radius, center.Y - radius, 2 * radius, 2 * radius));

    internal static ElementHandle? HitHandle(Annotation annotation, Point cursor, double zoom, bool allowRotation = true)
    {
        var tolerance = 8 / zoom;
        if (ConnectorHandle(annotation, zoom) is { } connector && (cursor - connector).Length <= tolerance)
            return ElementHandle.Connector;
        if (annotation.Kind is AnnotationKind.Arrow or AnnotationKind.Line)
        {
            var ends = Endpoints(annotation);
            var fromStart = (cursor - ends.Start).Length;
            var fromEnd = (cursor - ends.End).Length;
            if (Math.Min(fromStart, fromEnd) > tolerance)
                return null;
            return fromStart <= fromEnd ? ElementHandle.Start : ElementHandle.End;
        }

        var (bounds, placement) = Frame(annotation);
        if (bounds.IsEmpty)
            return null;

        var corners = Corners(bounds);
        placement.Transform(corners);
        if (allowRotation && (cursor - RotationHandle(corners, zoom)).Length <= tolerance)
            return ElementHandle.Rotate;

        ElementHandle? nearest = null;
        for (var index = 0; index < corners.Length; index++)
        {
            var distance = (cursor - corners[index]).Length;
            if (distance <= tolerance)
            {
                nearest = (ElementHandle)index;
                tolerance = distance;
            }
        }
        return nearest;
    }

    internal static Annotation Drag(Annotation annotation, ElementHandle handle, Point start, Point cursor, bool keepAspect)
    {
        if (handle == ElementHandle.Connector)
        {
            var local = AnnotationGraphics.Placement(annotation);
            local.Invert();
            if (annotation.Points is [var marker])
            {
                var target = local.Transform(cursor);
                return annotation with { Points = [marker, new(target.X, target.Y)] };
            }

            var points = (ImagePoint[])annotation.Points.Clone();
            var delta = local.Transform(cursor - start);
            points[^1] = new ImagePoint(points[^1].X + delta.X, points[^1].Y + delta.Y);
            return annotation with { Points = points };
        }

        if (handle is ElementHandle.Start or ElementHandle.End)
        {
            var local = AnnotationGraphics.Placement(annotation);
            local.Invert();
            var delta = local.Transform(cursor - start);
            var index = handle == ElementHandle.Start ? 0 : 1;
            var points = (ImagePoint[])annotation.Points.Clone();
            points[index] = new ImagePoint(points[index].X + delta.X, points[index].Y + delta.Y);
            var changed = annotation with { Points = points };
            return points[0] != points[1] && CaptureStore.IsValidAnnotation(changed) ? changed : annotation;
        }

        var (bounds, placement) = Frame(annotation);
        if (bounds.IsEmpty)
            return annotation;

        var image = annotation.Transform is null ? annotation.Image : null;
        if (handle == ElementHandle.Rotate)
        {
            var origin = placement.Transform(bounds.TopLeft + new Vector(bounds.Width / 2, bounds.Height / 2));
            var first = Math.Atan2(start.Y - origin.Y, start.X - origin.X);
            var next = Math.Atan2(cursor.Y - origin.Y, cursor.X - origin.X);
            var angle = (next - first) * 180 / Math.PI;
            if (image is not null)
                return annotation with { Image = image with { Rotation = Math.IEEERemainder(image.Rotation + angle, 360) } };

            placement.RotateAt(angle, origin.X, origin.Y);
            return AnnotationGraphics.WithPlacement(annotation, placement);
        }

        // Resize in the element's axes while keeping the opposite corner fixed.
        var inverse = placement;
        inverse.Invert();
        var corners = Corners(bounds);
        var fixedCorner = corners[((int)handle + 2) % 4];
        var diagonal = corners[(int)handle] - fixedCorner;
        var extent = diagonal + (inverse.Transform(cursor) - inverse.Transform(start));
        var minimumX = Math.Min(bounds.Width, inverse.Transform(new Vector(1, 0)).Length);
        var minimumY = Math.Min(bounds.Height, inverse.Transform(new Vector(0, 1)).Length);
        if (keepAspect && annotation.Kind != AnnotationKind.Text)
            extent = diagonal * Math.Max(Math.Max(minimumX / bounds.Width, minimumY / bounds.Height),
                Vector.Multiply(diagonal, extent) / diagonal.LengthSquared);

        var signX = Math.Sign(diagonal.X);
        var signY = Math.Sign(diagonal.Y);
        var width = Math.Max(minimumX, extent.X * signX);
        var height = Math.Max(minimumY, extent.Y * signY);
        if (annotation.Kind == AnnotationKind.Text)
        {
            width = Math.Clamp(width, 1, int.MaxValue);
            var box = annotation with { TextWidth = width, TextHeight = Math.Clamp(height, 1, int.MaxValue) };
            var x = signX > 0 ? fixedCorner.X : fixedCorner.X - width;
            var y = signY > 0 ? fixedCorner.Y : fixedCorner.Y - AnnotationGraphics.TextBoxBounds(box).Height;
            return box with { Points = [new(x, y)] };
        }
        if (image is not null)
        {
            var center = placement.Transform(fixedCorner + new Vector(width * signX / 2, height * signY / 2));
            return annotation with { Points = [new(center.X, center.Y)], Image = image with { Width = width, Height = height } };
        }

        placement.ScaleAtPrepend(width / bounds.Width, height / bounds.Height, fixedCorner.X, fixedCorner.Y);
        var resized = AnnotationGraphics.WithPlacement(annotation, placement);
        return CaptureStore.IsValidAnnotation(resized) ? resized : annotation;
    }

    private static (Point Start, Point End) Endpoints(Annotation annotation)
    {
        var placement = AnnotationGraphics.Placement(annotation);
        var start = annotation.Points[0];
        var end = annotation.Points[1];
        return (placement.Transform(new Point(start.X, start.Y)), placement.Transform(new Point(end.X, end.Y)));
    }

    private static (Rect Bounds, Matrix Placement) Frame(Annotation annotation)
    {
        var placement = AnnotationGraphics.Placement(annotation);
        if (annotation.Image is not null)
        {
            var rotation = AnnotationGraphics.ImageRotation(annotation);
            rotation.Append(placement);
            return (AnnotationGraphics.ImageBounds(annotation), rotation);
        }

        var bounds = annotation.Kind switch
        {
            AnnotationKind.Text => AnnotationGraphics.TextBoxBounds(annotation),
            AnnotationKind.SpeechBubble => AnnotationGraphics.BubbleBody(annotation),
            _ => AnnotationGraphics.CreateLocal(annotation).Bounds
        };
        if (!bounds.IsEmpty)
            bounds.Inflate(Math.Max(0, (1 - bounds.Width) / 2), Math.Max(0, (1 - bounds.Height) / 2));
        return (bounds, placement);
    }

    internal static Point? ConnectorHandle(Annotation annotation, double zoom)
    {
        if (annotation.Kind is not (AnnotationKind.Number or AnnotationKind.SpeechBubble))
            return null;

        var placement = AnnotationGraphics.Placement(annotation);
        var target = annotation.Points[^1];
        if (annotation.Points.Length > 1)
            return placement.Transform(new Point(target.X, target.Y));

        var bounds = AnnotationGraphics.CreateLocal(annotation).Bounds;
        return placement.Transform(new Point(bounds.Right, target.Y)) + new Vector(11 / zoom, 0);
    }

    private static Point[] Corners(Rect bounds) => [bounds.TopLeft, bounds.TopRight, bounds.BottomRight, bounds.BottomLeft];

    private static Point RotationHandle(Point[] corners, double zoom)
    {
        var edge = corners[1] - corners[0];
        var outward = new Vector(edge.Y, -edge.X);
        outward.Normalize();
        return corners[0] + edge / 2 + outward * (17 / zoom);
    }
}
