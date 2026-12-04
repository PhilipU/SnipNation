using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static partial class AnnotationGraphics
{
    private static readonly FontFamily Serif = new("Georgia");
    private static readonly FontFamily Monospace = new("Consolas");

    internal static DrawingGroup Create(Annotation annotation)
    {
        var drawing = CreateLocal(annotation);
        if (annotation.Transform is not null)
            drawing.Transform = new MatrixTransform(Placement(annotation));
        return drawing;
    }

    internal static Matrix Placement(Annotation annotation) => annotation.Transform is { } matrix
        ? new Matrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.X, matrix.Y)
        : Matrix.Identity;

    internal static Annotation WithPlacement(Annotation annotation, Matrix matrix) => annotation with
    {
        Transform = new AnnotationTransform(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.OffsetX, matrix.OffsetY)
    };

    internal static DrawingGroup CreateLocal(Annotation annotation)
    {
        var group = new DrawingGroup();
        using var context = group.Open();
        if (annotation.Image is { } image)
        {
            DrawPastedImage(context, annotation, image);
            return group;
        }
        if (annotation.Control is { } control)
        {
            DrawControl(context, annotation, control);
            return group;
        }

        var points = annotation.Points;
        var start = ToPoint(points[0]);
        var brush = new SolidColorBrush(ToColor(annotation.Argb));
        var pen = RoundedPen(brush, annotation.Size, annotation.Pattern switch
        {
            StrokePattern.Dashed => DashStyles.Dash,
            StrokePattern.Dotted => DashStyles.Dot,
            _ => DashStyles.Solid
        });

        switch (annotation.Kind)
        {
            case AnnotationKind.Arrow:
                DrawArrow(context, pen, start, ToPoint(points[1]), annotation.Arrowhead);
                break;
            case AnnotationKind.Line:
                context.DrawLine(pen, start, ToPoint(points[1]));
                break;
            case AnnotationKind.Freehand:
            case AnnotationKind.Eraser:
                context.DrawGeometry(null, pen, Path(start, points.Skip(1).Select(ToPoint).ToArray(), false));
                break;
            case AnnotationKind.Highlight:
                context.DrawRectangle(brush, null, new Rect(start, ToPoint(points[1])));
                break;
            case AnnotationKind.Obscure:
                context.DrawRectangle(new SolidColorBrush(ToColor(annotation.Argb | 0xFF000000)), null,
                    new Rect(start, ToPoint(points[1])));
                break;
            case AnnotationKind.Text:
                DrawText(context, annotation, brush, start, FormatText(annotation, brush, annotation.TextWidth));
                break;
            case AnnotationKind.SpeechBubble:
                DrawSpeechBubble(context, annotation, brush);
                break;
            case AnnotationKind.Frame:
                DrawShape(context, null, pen, start, ToPoint(points[1]), annotation.Frame);
                break;
            case AnnotationKind.Shape:
                DrawShape(context, brush, null, start, ToPoint(points[1]), annotation.Frame);
                break;
            case AnnotationKind.Number:
                DrawNumber(context, annotation, brush, start);
                break;
        }
        return group;
    }

    internal static bool HitTest(Annotation annotation, Point point, double tolerance)
    {
        if (annotation.Transform is not null)
        {
            var inversePlacement = Placement(annotation);
            inversePlacement.Invert();
            point = inversePlacement.Transform(point);
            tolerance *= Math.Max(inversePlacement.Transform(new Vector(1, 0)).Length,
                inversePlacement.Transform(new Vector(0, 1)).Length);
        }
        if (annotation.Image is not null)
        {
            var imageBounds = ImageBounds(annotation);
            imageBounds.Inflate(tolerance, tolerance);
            var inverse = ImageRotation(annotation);
            inverse.Invert();
            return imageBounds.Contains(inverse.Transform(point));
        }
        if (annotation.Kind == AnnotationKind.Text && annotation.TextWidth is not null)
        {
            var textBounds = TextBoxBounds(annotation);
            textBounds.Inflate(tolerance, tolerance);
            return textBounds.Contains(point);
        }

        var drawing = CreateLocal(annotation);
        var bounds = drawing.Bounds;
        if (bounds.IsEmpty)
            return false;

        bounds.Inflate(tolerance, tolerance);
        if (!bounds.Contains(point))
            return false;
        if (annotation.Kind is AnnotationKind.Text or AnnotationKind.Control)
            return true;

        foreach (var item in drawing.Children.OfType<GeometryDrawing>())
        {
            if (item.Brush is not null && item.Geometry.FillContains(point))
                return true;
            if (item.Pen is not { } stroke)
                continue;
            var pen = stroke.Clone();
            pen.Thickness += 2 * tolerance;
            pen.DashStyle = DashStyles.Solid;
            if (item.Geometry.StrokeContains(pen, point))
                return true;
        }
        return false;
    }

    internal static Color ToColor(uint argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    internal static bool IsLight(Color color) => 299 * color.R + 587 * color.G + 114 * color.B >= 120_000;

    private static Point ToPoint(ImagePoint point) => new(point.X, point.Y);

    private static Pen RoundedPen(Brush brush, double width, DashStyle dashStyle) => new(brush, width)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        DashCap = PenLineCap.Round,
        DashStyle = dashStyle,
        LineJoin = PenLineJoin.Round
    };

    internal static FontFamily TextFont(AnnotationFont font) => font switch
    {
        AnnotationFont.Serif => Serif,
        AnnotationFont.Monospace => Monospace,
        _ => Brand.FontFamily
    };

    internal static Rect TextBoxBounds(Annotation annotation)
    {
        var text = FormatText(annotation, Brushes.Black, annotation.TextWidth);
        return new Rect(ToPoint(annotation.Points[0]), new Size(
            annotation.TextWidth ?? Math.Max(1, text.WidthIncludingTrailingWhitespace),
            Math.Max(annotation.TextHeight ?? annotation.Size, text.Height)));
    }

    private static FormattedText FormatText(Annotation annotation, Brush brush, double? width)
    {
        var typeface = new Typeface(TextFont(annotation.Font), FontStyles.Normal,
            annotation.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var text = new FormattedText(annotation.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, annotation.Size == 0 ? 1 : annotation.Size, brush, 1);
        if (width is { } constraint)
        {
            text.MaxTextWidth = constraint;
            if (annotation.Kind == AnnotationKind.Text || annotation.Bubble != SpeechBubbleShape.RoundedRectangle)
                text.Trimming = TextTrimming.None;
        }
        return text;
    }

    private static void DrawText(DrawingContext context, Annotation annotation, SolidColorBrush brush, Point start,
        FormattedText text)
    {
        if (!annotation.Outline)
        {
            context.DrawText(text, start);
            return;
        }

        var glyphs = text.BuildGeometry(start);
        var outline = Brand.ColorFor(IsLight(brush.Color) ? "Background" : "Foreground");
        outline.A = brush.Color.A;
        var pen = new Pen(new SolidColorBrush(outline), Math.Clamp(annotation.Size * 0.125, 2, 8))
        {
            LineJoin = PenLineJoin.Round
        };
        context.DrawGeometry(null, pen, glyphs);
        context.DrawGeometry(brush, null, glyphs);
    }

    private static void DrawArrow(DrawingContext context, Pen pen, Point start, Point end, ArrowheadStyle arrowhead)
    {
        var direction = end - start;
        var length = direction.Length;
        if (length < 0.01)
            return;

        direction /= length;
        if (arrowhead is ArrowheadStyle.Tapered or ArrowheadStyle.Block)
        {
            var shapeHeadLength = Math.Min(Math.Max(12, pen.Thickness * 4.8), length * 0.54);
            var shoulder = end - direction * shapeHeadLength;
            var halfHead = ArrowWing(direction, shapeHeadLength);
            var halfShaft = halfHead * 0.46;
            var halfTail = arrowhead == ArrowheadStyle.Tapered ? new Vector() : halfShaft;
            context.DrawGeometry(pen.Brush, null, Path(start + halfTail,
                [shoulder + halfShaft, shoulder + halfHead, end, shoulder - halfHead, shoulder - halfShaft, start - halfTail],
                true));
            return;
        }

        var doubleEnded = arrowhead == ArrowheadStyle.DoubleEnded;
        var headLength = Math.Min(Math.Max(9, pen.Thickness * 3.8), length * (doubleEnded ? 0.4 : 0.6));
        if (arrowhead == ArrowheadStyle.Curved)
        {
            DrawCurvedArrow(context, pen, start, end, direction, length, headLength);
            return;
        }
        if (arrowhead == ArrowheadStyle.Open)
        {
            var headPen = pen.Clone();
            headPen.DashStyle = DashStyles.Solid;
            var headBase = end - direction * headLength;
            var wing = ArrowWing(direction, headLength);
            context.DrawLine(pen, start, end);
            context.DrawGeometry(null, headPen, Path(headBase + wing, [end, headBase - wing], false));
            return;
        }

        var inset = Math.Max(0, headLength - pen.Thickness / 2);
        context.DrawLine(pen, doubleEnded ? start + direction * inset : start, end - direction * inset);
        DrawFilledHead(context, pen.Brush, end, direction, headLength);
        if (doubleEnded)
            DrawFilledHead(context, pen.Brush, start, -direction, headLength);
    }

    private static void DrawCurvedArrow(DrawingContext context, Pen pen, Point start, Point end, Vector direction,
        double length, double headLength)
    {
        var normal = new Vector(-direction.Y, direction.X);
        var bow = Math.Min(96, length * 0.32);
        var tangent = direction - normal * (bow / (length * 0.36));
        tangent.Normalize();
        var shaftEnd = end - tangent * Math.Max(0, headLength - pen.Thickness / 2);
        var shaft = new StreamGeometry();
        using (var curve = shaft.Open())
        {
            curve.BeginFigure(start, isFilled: false, isClosed: false);
            curve.BezierTo(start + direction * (length * 0.30) + normal * bow,
                shaftEnd - tangent * (length * 0.32), shaftEnd, isStroked: true, isSmoothJoin: true);
        }
        shaft.Freeze();
        context.DrawGeometry(null, pen, shaft);
        DrawFilledHead(context, pen.Brush, end, tangent, headLength);
    }

    private static void DrawFilledHead(DrawingContext context, Brush brush, Point tip, Vector direction, double length)
    {
        var headBase = tip - direction * length;
        var wing = ArrowWing(direction, length);
        context.DrawGeometry(brush, null, Path(tip, [headBase + wing, headBase - wing], true));
    }

    private static Vector ArrowWing(Vector direction, double length) =>
        new Vector(-direction.Y, direction.X) * (length * 0.47);

    private static StreamGeometry Path(Point start, IList<Point> points, bool closed)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, isFilled: closed, isClosed: closed);
            context.PolyLineTo(points, isStroked: true, isSmoothJoin: true);
        }
        geometry.Freeze();
        return geometry;
    }
}
