using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;

namespace SnipNation.Windows;

internal sealed class CaptureOverlay : Window
{
    private readonly OverlayDrawing _drawing;
    private readonly CaptureGuides _guides;

    internal CaptureOverlay(MonitorFrame frame)
    {
        MonitorBounds = frame.Bounds;
        _drawing = new OverlayDrawing(frame);
        _guides = new CaptureGuides(frame.Bounds) { IsHitTestVisible = false };
        Content = new Grid { Children = { _drawing, _guides } };
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Background = Brand.BrushFor("PaneBrush");
        Cursor = Cursors.Cross;
    }

    internal PixelRect MonitorBounds { get; }

    internal void DrawSelection(PixelRect? selection, PixelPoint cursor)
    {
        _drawing.DrawSelection(selection);
        _guides.Move(MonitorBounds.Contains(cursor) ? cursor : null);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var bounds = MonitorBounds;
        if (!NativeMethods.SetWindowPos(hwnd, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                NativeMethods.NoActivateOrZOrder))
            throw new Win32Exception();
    }

    private sealed class OverlayDrawing : FrameworkElement
    {
        private static readonly Brush Shade = new SolidColorBrush(Brand.ColorFor("Background")) { Opacity = 0.32 };
        private readonly Pen _outline = new(Brand.BrushFor("AccentBrush"), 2);
        private readonly Pen _outlineBacking = new(Brand.BrushFor("PaneBrush"), 4);
        private readonly MonitorFrame _frame;
        private PixelRect? _selection;

        internal OverlayDrawing(MonitorFrame frame)
        {
            _frame = frame;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        internal void DrawSelection(PixelRect? selection)
        {
            if (_selection == selection)
                return;
            _selection = selection;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            var viewport = new Rect(RenderSize);
            context.DrawImage(_frame.Image, viewport);
            if (_selection is not { } selection || selection.Intersect(_frame.Bounds).IsEmpty)
            {
                context.DrawRectangle(Shade, null, viewport);
                return;
            }

            var local = selection.RelativeTo(_frame.Bounds);
            var scaleX = viewport.Width / _frame.Bounds.Width;
            var scaleY = viewport.Height / _frame.Bounds.Height;
            var highlight = new Rect(local.X * scaleX, local.Y * scaleY, local.Width * scaleX, local.Height * scaleY);
            var shade = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(viewport),
                new RectangleGeometry(highlight));
            context.DrawGeometry(Shade, null, shade);
            context.DrawRectangle(null, _outlineBacking, highlight);
            context.DrawRectangle(null, _outline, highlight);
        }
    }

    private sealed class CaptureGuides(PixelRect bounds) : FrameworkElement
    {
        private readonly Pen _dash = new(Brand.BrushFor("InkBrush"), 1)
        {
            DashCap = PenLineCap.Flat,
            DashStyle = DashStyles.Dash
        };
        private readonly Pen _backing = new(Brand.BrushFor("PaneBrush"), 3)
        {
            DashCap = PenLineCap.Flat,
            DashStyle = new DashStyle([2d / 3, 2d / 3], 0)
        };
        private PixelPoint? _cursor;

        internal void Move(PixelPoint? cursor)
        {
            if (_cursor == cursor)
                return;
            _cursor = cursor;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (_cursor is not { } cursor)
                return;

            var x = (cursor.X - bounds.X) * RenderSize.Width / bounds.Width;
            var y = (cursor.Y - bounds.Y) * RenderSize.Height / bounds.Height;
            var left = new Point(0, y);
            var right = new Point(RenderSize.Width, y);
            var top = new Point(x, 0);
            var bottom = new Point(x, RenderSize.Height);
            context.DrawLine(_backing, left, right);
            context.DrawLine(_backing, top, bottom);
            context.DrawLine(_dash, left, right);
            context.DrawLine(_dash, top, bottom);
        }
    }
}
