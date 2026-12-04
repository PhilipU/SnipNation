using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class EditorWindow
{
    private Annotation? _textEdit;
    private int _textIndex;
    private (Annotation Annotation, ElementHandle Handle, Point Start)? _textResize;

    private Annotation TextAnnotation(AnnotationKind kind, ImagePoint start, ImagePoint end)
    {
        var style = _gestureStyle!;
        var bounds = new Rect(new Point(start.X, start.Y), new Point(end.X, end.Y));
        var dragged = bounds.Width >= 1 && bounds.Height >= 1 &&
            (bounds.Width * _scale.ScaleX >= SystemParameters.MinimumHorizontalDragDistance ||
                bounds.Height * _scale.ScaleY >= SystemParameters.MinimumVerticalDragDistance);
        if (kind == AnnotationKind.Text)
        {
            if (!dragged)
                return style.CreateAnnotation(kind, [start], _activePreset);
            style = style with
            {
                Size = Math.Min(AnnotationStyle.MaximumSize, Math.Round(bounds.Height, MidpointRounding.AwayFromZero))
            };
            return style.CreateAnnotation(kind, [new(bounds.X, bounds.Y)], _activePreset) with
                { TextWidth = bounds.Width, TextHeight = bounds.Height };
        }

        if (!dragged)
        {
            var scale = ToolPresets.ImageScale(_image.PixelWidth, _image.PixelHeight);
            var width = Math.Min(_image.PixelWidth, 168 * scale);
            var height = Math.Min(_image.PixelHeight, 56 * scale);
            bounds = new Rect(Math.Min(start.X, _image.PixelWidth - width),
                Math.Min(start.Y, _image.PixelHeight - height), width, height);
        }
        var tipY = bounds.Bottom + 24 < _image.PixelHeight ? bounds.Bottom + 24 : bounds.Top - 24;
        return style.CreateAnnotation(kind, [new(bounds.Left, bounds.Top), new(bounds.Right, bounds.Bottom),
            new(bounds.Left + bounds.Width / 4, tipY)], _activePreset);
    }

    internal void StartInlineText(Annotation annotation, int index = -1)
    {
        _textEdit = annotation;
        _textIndex = index;
        LayoutInlineText(annotation);
        InlineText.FontFamily = AnnotationGraphics.TextFont(annotation.Font);
        InlineText.FontSize = annotation.Size == 0 ? 1 : annotation.Size;
        InlineText.FontWeight = annotation.Bold ? FontWeights.Bold : FontWeights.Normal;
        InlineText.Text = annotation.Text;
        InlineText.Visibility = Visibility.Visible;
        InlineText.Focus();
        InlineText.SelectAll();
        UpdateView();
    }

    private void LayoutInlineText(Annotation annotation)
    {
        var matrix = AnnotationGraphics.Placement(annotation);
        var point = annotation.Points[0];
        var layout = annotation.Kind == AnnotationKind.SpeechBubble ? AnnotationGraphics.BubbleTextArea(annotation) : Rect.Empty;
        var width = layout.IsEmpty ? annotation.TextWidth : layout.Width;
        var origin = matrix.Transform(layout.IsEmpty ? new Point(point.X, point.Y) : layout.TopLeft);
        Canvas.SetLeft(InlineText, origin.X);
        Canvas.SetTop(InlineText, origin.Y);
        InlineText.RenderTransform = new MatrixTransform(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0);
        InlineText.MinWidth = width is null ? 96 : 0;
        InlineText.Width = width ?? double.NaN;
        InlineText.MinHeight = annotation.TextHeight ?? 0;
        InlineText.TextWrapping = width is null ? TextWrapping.NoWrap : TextWrapping.Wrap;
    }

    private void BeginInlineResize(object sender, MouseButtonEventArgs e)
    {
        if (_textEdit is not { Kind: AnnotationKind.Text, TextWidth: not null } annotation)
            return;

        var start = e.GetPosition(_surface);
        var draft = annotation with { Text = InlineText.Text };
        if (ElementTransform.HitHandle(draft, start, _scale.ScaleX, allowRotation: false) is not { } handle ||
            !ImageLayout.CaptureMouse())
            return;

        _textResize = (draft, handle, start);
        e.Handled = true;
    }

    private void MoveInlineResize(object sender, MouseEventArgs e)
    {
        if (_textResize is not { } resize)
            return;

        var cursor = e.GetPosition(_surface);
        _textEdit = cursor == resize.Start ? resize.Annotation :
            ElementTransform.Drag(resize.Annotation, resize.Handle, resize.Start, cursor, keepAspect: false);
        LayoutInlineText(_textEdit);
        UpdateView();
        e.Handled = true;
    }

    private void EndInlineResize(object sender, MouseButtonEventArgs e)
    {
        if (_textResize is null)
            return;

        MoveInlineResize(sender, e);
        ImageLayout.ReleaseMouseCapture();
    }

    private void InlineResizeLostCapture(object sender, MouseEventArgs e)
    {
        if (e.OriginalSource == ImageLayout)
            _textResize = null;
    }

    internal void FinishInlineText(bool apply)
    {
        if (_textEdit is not { } annotation)
            return;

        var edited = annotation with { Text = InlineText.Text.TrimEnd() };
        _textEdit = null;
        if (ImageLayout.IsMouseCaptured)
            ImageLayout.ReleaseMouseCapture();
        InlineText.Visibility = Visibility.Collapsed;
        if (apply && (edited.Text.Length > 0 || edited.Kind == AnnotationKind.SpeechBubble) &&
            (_textIndex < 0 || edited != Annotations[_textIndex]))
        {
            if (_textIndex < 0)
                Add(edited);
            else
                Commit(_edits.ReplaceAt(_textIndex, edited));
        }
        else
            UpdateView();
    }

    private void InlineTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_textEdit is not { } annotation)
            return;
        if (annotation.Kind == AnnotationKind.SpeechBubble && annotation.Bubble != SpeechBubbleShape.RoundedRectangle)
            LayoutInlineText(annotation with { Text = InlineText.Text });
        UpdateView();
    }

    private void InlineTextLostFocus(object sender, KeyboardFocusChangedEventArgs e) => FinishInlineText(apply: true);
}
