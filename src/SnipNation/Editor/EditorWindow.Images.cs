using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class EditorWindow
{
    internal void InsertImage(BitmapSource source)
    {
        using var png = new MemoryStream();
        Images.SavePng(source, png);
        var scale = Math.Min(1, Math.Min(_image.PixelWidth / (2.0 * source.PixelWidth),
            _image.PixelHeight / (2.0 * source.PixelHeight)));
        var image = new PastedImage(png.ToArray(), Math.Max(1, scale * source.PixelWidth), Math.Max(1, scale * source.PixelHeight));
        var center = ImageCenterInViewport();
        InsertAnnotation(new Annotation(AnnotationKind.Image, [new(center.X, center.Y)], Brand.Argb("Background"), 3,
            Image: image));
    }

    private Cursor SelectionCursor(Point point)
    {
        if (SelectedAnnotation is not { } annotation)
            return ToolCursor;

        return ElementTransform.HitHandle(annotation, point, _scale.ScaleX) switch
        {
            ElementHandle.Rotate => Cursors.Hand,
            ElementHandle.TopLeft or ElementHandle.BottomRight => Cursors.SizeNWSE,
            ElementHandle.TopRight or ElementHandle.BottomLeft => Cursors.SizeNESW,
            ElementHandle.Start or ElementHandle.End or ElementHandle.Connector => Cursors.SizeAll,
            _ => _tool is null && AnnotationGraphics.HitTest(annotation, point, 5 / _scale.ScaleX)
                ? Cursors.SizeAll : ToolCursor
        };
    }
}
