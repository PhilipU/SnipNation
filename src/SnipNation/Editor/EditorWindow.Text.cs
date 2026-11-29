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

    internal void StartInlineText(Annotation annotation, int index = -1)
    {
        _textEdit = annotation;
        _textIndex = index;
        var matrix = AnnotationGraphics.Placement(annotation);
        var point = annotation.Points[0];
        var origin = matrix.Transform(new Point(point.X, point.Y));
        Canvas.SetLeft(InlineText, origin.X);
        Canvas.SetTop(InlineText, origin.Y);
        InlineText.RenderTransform = new MatrixTransform(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0);
        InlineText.FontFamily = AnnotationGraphics.TextFont(annotation.Font);
        InlineText.FontSize = annotation.Size;
        InlineText.FontWeight = annotation.Bold ? FontWeights.Bold : FontWeights.Normal;
        InlineText.Text = annotation.Text;
        InlineText.Visibility = Visibility.Visible;
        InlineText.Focus();
        InlineText.SelectAll();
        UpdateView();
    }

    internal void FinishInlineText(bool apply)
    {
        if (_textEdit is not { } annotation)
            return;

        var text = InlineText.Text.TrimEnd();
        _textEdit = null;
        InlineText.Visibility = Visibility.Collapsed;
        if (apply && text.Length > 0 && text != annotation.Text)
        {
            var edited = annotation with { Text = text };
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
        if (_textEdit is not null)
            UpdateView();
    }

    private void InlineTextLostFocus(object sender, KeyboardFocusChangedEventArgs e) => FinishInlineText(apply: true);
}
