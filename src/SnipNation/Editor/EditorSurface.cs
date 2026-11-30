using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

internal sealed class EditorSurface : FrameworkElement
{
    private static readonly DependencyProperty HandleBrushProperty = DependencyProperty.Register(
        "HandleBrush", typeof(Brush), typeof(EditorSurface), new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender));
    private BitmapSource _image;
    private IReadOnlyList<Annotation> _annotations = [];
    private Annotation? _preview;
    private int _selection = -1;
    private bool _moving;
    private bool _showSelection;
    private double _zoom = 1;
    private PixelRect? _cropSelection;

    internal EditorSurface(BitmapSource image)
    {
        _image = image;
        Width = image.PixelWidth;
        Height = image.PixelHeight;
        ClipToBounds = true;
        Focusable = true;
        SetResourceReference(HandleBrushProperty, "AccentBrush");
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    internal void SetImage(BitmapSource image)
    {
        _image = image;
        Width = image.PixelWidth;
        Height = image.PixelHeight;
        InvalidateVisual();
    }

    internal void SetView(IReadOnlyList<Annotation> annotations, int selection, Annotation? preview, bool moving, double zoom,
        PixelRect? cropSelection, bool showSelection = true)
    {
        _annotations = annotations;
        _selection = selection;
        _preview = preview;
        _moving = moving;
        _showSelection = showSelection;
        _zoom = zoom;
        _cropSelection = cropSelection;
        ClipToBounds = cropSelection is null && (selection < 0 || !showSelection);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        Images.Draw(context, _image, new Size(Width, Height), VisibleAnnotations());
        if (_cropSelection is { } crop)
        {
            var cropBounds = new Rect(crop.X, crop.Y, crop.Width, crop.Height);
            var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(RenderSize)),
                new RectangleGeometry(cropBounds));
            context.PushOpacity(0.62);
            context.DrawGeometry(Brand.BrushFor("PaneBrush"), null, outside);
            context.Pop();
            var accent = (Brush)GetValue(HandleBrushProperty);
            var outline = new Pen(Brand.BrushFor("PaneBrush"), 1.5 / _zoom);
            context.DrawRectangle(null, new Pen(outline.Brush, 4 / _zoom), cropBounds);
            context.DrawRectangle(null, new Pen(accent, 2 / _zoom), cropBounds);
            var middleX = crop.X + crop.Width / 2.0;
            var middleY = crop.Y + crop.Height / 2.0;
            Point[] grips = [cropBounds.TopLeft, cropBounds.TopRight, cropBounds.BottomLeft, cropBounds.BottomRight,
                new(middleX, crop.Y), new(middleX, crop.Bottom), new(crop.X, middleY), new(crop.Right, middleY)];
            foreach (var grip in grips)
                ElementTransform.DrawGrip(context, grip, 5 / _zoom, accent, outline);
        }
        if (_selection < 0 || !_showSelection)
            return;

        var selected = _moving && _preview is not null ? _preview : _annotations[_selection];
        ElementTransform.DrawHandles(context, selected, _zoom);
        if (selected is { Kind: AnnotationKind.Number, Points: [_, var target] })
        {
            var outline = new Pen(Brand.BrushFor("PaneBrush"), 1 / _zoom);
            var point = AnnotationGraphics.Placement(selected).Transform(new Point(target.X, target.Y));
            context.DrawEllipse((Brush)GetValue(HandleBrushProperty), outline, point, 4.5 / _zoom, 4.5 / _zoom);
        }
    }

    private IEnumerable<Annotation> VisibleAnnotations()
    {
        for (var index = 0; index < _annotations.Count; index++)
            yield return _moving && index == _selection && _preview is not null ? _preview : _annotations[index];
        if (!_moving && _preview is not null)
            yield return _preview;
    }
}
