using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class EditorWindow
{
    private readonly ToolPresets _presets;
    private RadioButton? _presetAnchor;
    private RadioButton? _toolButton;
    private int _activePreset;

    private void ToolClicked(object sender, RoutedEventArgs e)
    {
        if (IsCropping || _anchor is not null || _tool is not { } kind)
            return;

        _presetAnchor = (RadioButton)sender;
        PresetButtons.Children.Clear();
        for (var position = 0; position < AnnotationPresetStore.SlotCount; position++)
        {
            var index = AnnotationPresetStore.IndexAt(position);
            var style = _presets.Get(kind, index);
            var label = ToolPresets.Describe(kind, index, style);
            var button = new Button
            {
                Style = (Style)FindResource("BrandButton"),
                MaxWidth = 100,
                MaxHeight = 64,
                Margin = new Thickness(3),
                Padding = new Thickness(4),
                Content = new Image { Source = AnnotationPreview.Render(kind, style) },
                ToolTip = label,
                Tag = index
            };
            if (index == _activePreset)
                button.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
            AutomationProperties.SetName(button, label);
            button.Click += PresetClicked;
            PresetButtons.Children.Add(button);
        }

        PresetPanel.Visibility = Visibility.Visible;
        PositionPresets();
        ((Button)PresetButtons.Children[AnnotationPresetStore.PositionOf(_activePreset)]).Focus();
    }

    private void PresetClicked(object sender, RoutedEventArgs e)
    {
        _activePreset = (int)((Button)sender).Tag;
        UpdateToolIcon();
        ClosePresets();
        _surface.Focus();
    }

    private void ResetToolIcon()
    {
        if (_toolButton is not null && _tool is { } previous)
        {
            _toolButton.Content = SvgIconExtension.GetIcon(previous.ToString().ToLowerInvariant());
            _toolButton.ClearValue(ContentControl.ContentTemplateProperty);
        }
    }

    private void UpdateToolIcon()
    {
        if (_toolButton is not null && _tool is { } kind)
        {
            _toolButton.ContentTemplate = null;
            _toolButton.Content = new Image { Width = 38, Height = 25, Source = AnnotationPreview.Render(kind, _presets.Get(kind, _activePreset)) };
        }
    }

    private void ClosePresets()
    {
        if (_presetAnchor is null)
            return;

        _presetAnchor = null;
        PresetPanel.Visibility = Visibility.Collapsed;
    }

    private void PresetAreaChanged(object sender, RoutedEventArgs e) => PositionPresets();

    private void PositionPresets()
    {
        if (_presetAnchor is not { } anchor)
            return;

        const double inset = 8;
        var viewport = Viewport.TranslatePoint(new Point(), PresetLayer);
        PresetPanel.MaxWidth = Math.Max(0, Viewport.ActualWidth - 2 * inset);
        PresetPanel.MaxHeight = Math.Max(0, Viewport.ActualHeight - 2 * inset);
        PresetPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var origin = anchor.TranslatePoint(new Point(anchor.ActualWidth + 12, 0), PresetLayer);
        var size = PresetPanel.DesiredSize;
        var left = viewport.X + inset;
        var top = viewport.Y + inset;
        Canvas.SetLeft(PresetPanel, Math.Clamp(origin.X, left, Math.Max(left, left + PresetPanel.MaxWidth - size.Width)));
        Canvas.SetTop(PresetPanel, Math.Clamp(origin.Y, top, Math.Max(top, top + PresetPanel.MaxHeight - size.Height)));
    }

    private void EditorMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_presetAnchor is null || PresetPanel.IsMouseOver)
            return;

        ClosePresets();
        if (e.ChangedButton == MouseButton.Left && _surface.IsMouseOver)
        {
            _surface.Focus();
            e.Handled = true;
        }
    }

    private void AnnotationMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (IsCropping || _anchor is not null)
        {
            e.Handled = true;
            return;
        }

        var index = e.CursorLeft == -1 && e.CursorTop == -1
            ? _selected
            : FindAnnotation(Mouse.GetPosition(_surface));
        if (index < 0)
        {
            e.Handled = true;
            return;
        }

        ClosePresets();
        _surface.Focus();
        SelectAnnotation(index);
    }

    private static MenuItem AnnotationMenuItem(string title, string icon)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = SvgIconExtension.GetIcon(icon), Width = 15, Height = 15, Stretch = Stretch.Uniform,
            StrokeThickness = 1.3,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
        };
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "InkBrush");
        return new MenuItem { Header = title, Icon = path };
    }

    private void EditAnnotationStyle(object sender, RoutedEventArgs e) => EditSelectedStyle();

    private void EditSelectedStyle()
    {
        if (_selected < 0)
            return;

        var annotation = Annotations[_selected];
        var dialog = new AnnotationStyleDialog(this, annotation);
        var bounds = AnnotationGraphics.Create(annotation).Bounds;
        var center = bounds.IsEmpty ? new Point(annotation.Points[0].X, annotation.Points[0].Y) :
            new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        var position = _surface.TranslatePoint(center, this);
        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = Left + (position.X >= ActualWidth / 2 ? 12 : Math.Max(12, ActualWidth - dialog.Width - 12));
        dialog.Top = Top + 36;
        dialog.PreviewChanged += preview =>
        {
            _stylePreview = preview;
            UpdateView();
        };
        try
        {
            if (dialog.ShowDialog() != true)
                return;
        }
        finally
        {
            _stylePreview = null;
            UpdateView();
        }

        var edited = dialog.EditedAnnotation;
        if (edited != annotation)
            ReplaceSelected(edited);

        if (dialog.SaveAsDefault && annotation.PresetIndex is { } index)
        {
            try
            {
                _presets.Save(annotation.Kind, index, edited.Style with
                {
                    ReferenceScale = ToolPresets.ImageScale(_image.PixelWidth, _image.PixelHeight)
                });
                UpdateToolIcon();
                SetStatus(null);
            }
            catch (Exception error) when (Images.IsFileError(error))
            {
                SetStatus("Could not save the default preset.");
                Trace.TraceWarning("Save annotation preset: {0}", error.Message);
            }
        }
    }
}
