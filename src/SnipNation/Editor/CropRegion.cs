using System.Windows;
using System.Windows.Input;
using SnipNation.Core;

namespace SnipNation.Editor;

[Flags]
internal enum CropEdge
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8
}

internal static class CropRegion
{
    internal static CropEdge HitTest(PixelRect area, Point point, double tolerance)
    {
        var bounds = new Rect(area.X, area.Y, area.Width, area.Height);
        bounds.Inflate(tolerance, tolerance);
        if (!bounds.Contains(point))
            return CropEdge.None;

        var dx = Math.Min(tolerance, area.Width / 2.0);
        var dy = Math.Min(tolerance, area.Height / 2.0);
        var side = Math.Abs(point.X - area.X) <= dx ? CropEdge.Left :
            Math.Abs(point.X - area.Right) <= dx ? CropEdge.Right : CropEdge.None;
        var edge = Math.Abs(point.Y - area.Y) <= dy ? CropEdge.Top :
            Math.Abs(point.Y - area.Bottom) <= dy ? CropEdge.Bottom : CropEdge.None;
        return side | edge;
    }

    internal static PixelRect Resize(PixelRect area, CropEdge edge, Vector delta, int width, int height)
    {
        var dx = (int)Math.Round(delta.X);
        var dy = (int)Math.Round(delta.Y);
        return PixelRect.FromEdges(
            edge.HasFlag(CropEdge.Left) ? Math.Clamp(area.X + dx, 0, area.Right - 1) : area.X,
            edge.HasFlag(CropEdge.Top) ? Math.Clamp(area.Y + dy, 0, area.Bottom - 1) : area.Y,
            edge.HasFlag(CropEdge.Right) ? Math.Clamp(area.Right + dx, area.X + 1, width) : area.Right,
            edge.HasFlag(CropEdge.Bottom) ? Math.Clamp(area.Bottom + dy, area.Y + 1, height) : area.Bottom);
    }

    internal static Cursor CursorFor(CropEdge edge) => edge switch
    {
        (CropEdge.Top | CropEdge.Left) or (CropEdge.Bottom | CropEdge.Right) => Cursors.SizeNWSE,
        (CropEdge.Top | CropEdge.Right) or (CropEdge.Bottom | CropEdge.Left) => Cursors.SizeNESW,
        CropEdge.Left or CropEdge.Right => Cursors.SizeWE,
        CropEdge.Top or CropEdge.Bottom => Cursors.SizeNS,
        _ => Cursors.Cross
    };
}
