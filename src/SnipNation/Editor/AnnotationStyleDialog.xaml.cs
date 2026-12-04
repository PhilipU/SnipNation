using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class AnnotationStyleDialog : Window
{
    private readonly Annotation _annotation;
    private readonly string _originalSizeText;
    private bool _ready;

    internal AnnotationStyleDialog(Window owner, Annotation annotation)
    {
        _annotation = annotation;
        _originalSizeText = annotation.Size.ToString("R", CultureInfo.InvariantCulture);
        InitializeComponent();
        Owner = owner;

        var isText = annotation.Kind is AnnotationKind.Text or AnnotationKind.SpeechBubble;
        var isHighlight = annotation.Kind == AnnotationKind.Highlight;
        var isShape = annotation.Kind == AnnotationKind.Shape;
        var isNumber = annotation.Kind == AnnotationKind.Number;
        var isObscure = annotation.Kind == AnnotationKind.Obscure;
        var isControl = annotation.Control is not null;
        var textVisibility = isText ? Visibility.Visible : Visibility.Collapsed;
        var numberVisibility = isNumber ? Visibility.Visible : Visibility.Collapsed;
        SizeRow.Visibility = isHighlight || isShape ? Visibility.Collapsed : Visibility.Visible;
        ArrowShapeRow.Visibility = annotation.Kind == AnnotationKind.Arrow ? Visibility.Visible : Visibility.Collapsed;
        FrameShapeRow.Visibility = annotation.Kind is AnnotationKind.Frame or AnnotationKind.Shape or AnnotationKind.SpeechBubble
            ? Visibility.Visible : Visibility.Collapsed;
        OpacityRow.Visibility = isHighlight || isShape ? Visibility.Visible : Visibility.Collapsed;
        FontRow.Visibility = textVisibility;
        BoldBox.Visibility = textVisibility;
        OutlineBox.Visibility = textVisibility;
        NumberShapeRow.Visibility = numberVisibility;
        ConnectorRow.Visibility = numberVisibility;
        NumberRow.Visibility = numberVisibility;
        FilterRow.Visibility = isObscure ? Visibility.Visible : Visibility.Collapsed;
        DefaultBox.Visibility = annotation.PresetIndex is { } index && AnnotationPresetStore.IsEditable(index)
            ? Visibility.Visible : Visibility.Collapsed;
        SizeLabel.Content = annotation.Kind switch
        {
            AnnotationKind.Text or AnnotationKind.SpeechBubble or AnnotationKind.Control => "Font size",
            AnnotationKind.Number => "Marker size",
            AnnotationKind.Image => "Border width",
            AnnotationKind.Obscure => "Strength",
            _ => "Width"
        };
        SizeBox.Text = _originalSizeText;
        if (isShape)
        {
            Title = "Shape settings";
            ColorLabel.Content = "Fill color";
        }
        if (annotation.Image is { } image)
        {
            Title = "Image settings";
            ColorLabel.Content = "Border color";
            ImageBorderBox.Visibility = ImageShadowBox.Visibility = Visibility.Visible;
            ImageBorderBox.IsChecked = image.Border;
            ImageShadowBox.IsChecked = image.Shadow;
            PreviewFrame.Background = new SolidColorBrush(Brand.ColorFor("Foreground"));
            PreviewFrame.Padding = new Thickness(10);
            PreviewImage.Height = 104;
            PatternRow.Visibility = Visibility.Collapsed;
        }
        if (annotation.Control is { } control)
        {
            Title = "Control settings";
            ColorLabel.Content = "Text color";
            PreviewFrame.Background = new SolidColorBrush(Brand.ColorFor("Foreground"));
            PreviewImage.Height = 104;
            ControlShapeRow.Visibility = Visibility.Visible;
            ControlTextBox.Text = annotation.Text;
            ControlPercentBox.Text = control.Percent.ToString(CultureInfo.InvariantCulture);
            ControlCheckedBox.IsChecked = control.Checked;
            SetOptions(ControlShapeBox, Enum.GetValues<ControlShape>(), control.Shape,
                shape => AnnotationGraphics.ControlDefaults(shape).Name, shape => annotation.Style with { Control = control with { Shape = shape } });
        }

        if (isObscure)
        {
            ColorRow.Visibility = Visibility.Collapsed;
            SetOptions(FilterBox, ToolPresets.FilterChoices, annotation.Filter, ToolPresets.FilterLabel,
                filter => annotation.Style with { Filter = filter });
        }
        else
        {
            if (annotation.Kind == AnnotationKind.Eraser)
                ColorRow.Visibility = Visibility.Collapsed;
            var colors = ToolPresets.Palette.ToList();
            var color = annotation.Argb | 0xFF000000;
            if (!colors.Any(option => option.Argb == color))
                colors.Add(new ToolPresets.StyleColor("Current color", color));
            ColorBox.ItemsSource = colors;
            ColorBox.SelectedItem = colors.First(option => option.Argb == color);
        }
        if (annotation.Kind is AnnotationKind.Line or AnnotationKind.Freehand or AnnotationKind.Frame or AnnotationKind.Arrow)
            SetOptions(PatternBox, Enum.GetValues<StrokePattern>(), annotation.Pattern, pattern => pattern.ToString(),
                pattern => annotation.Style with { Pattern = pattern, Arrowhead = ToolPresets.UsesStrokePattern(annotation.Arrowhead)
                    ? annotation.Arrowhead : ArrowheadStyle.Filled });
        if (annotation.Kind == AnnotationKind.Arrow)
            SetOptions(ArrowShapeBox, Enum.GetValues<ArrowheadStyle>(), annotation.Arrowhead, ToolPresets.ArrowShapeLabel,
                arrow => annotation.Style with { Arrowhead = arrow });
        if (isText || isControl)
            SetOptions(FontBox, Enum.GetValues<AnnotationFont>(), annotation.Font, ToolPresets.FontLabel,
                font => annotation.Style with { Font = font });
        if (annotation.Kind is AnnotationKind.Frame or AnnotationKind.Shape)
            SetOptions(FrameShapeBox, Enum.GetValues<FrameShape>().Where(shape =>
                    isShape || shape <= FrameShape.Ellipse || shape == annotation.Frame), annotation.Frame, ToolPresets.FrameShapeLabel,
                frame => annotation.Style with { Frame = frame });
        else if (annotation.Kind == AnnotationKind.SpeechBubble)
            SetOptions(FrameShapeBox, Enum.GetValues<SpeechBubbleShape>(), annotation.Bubble, ToolPresets.BubbleShapeLabel,
                shape => annotation.Style with { Bubble = shape });
        if (isNumber)
        {
            SetOptions(NumberShapeBox, Enum.GetValues<NumberShape>(), annotation.Marker, ToolPresets.NumberShapeLabel,
                marker => annotation.Style with { Marker = marker });
            SetOptions(ConnectorBox, Enum.GetValues<ConnectorStyle>(), annotation.Connector, ToolPresets.ConnectorLabel,
                connector => annotation.Style with { Connector = connector });
        }
        var alpha = (byte)(annotation.Argb >> 24);
        byte[] opacities = isShape
            ? [0, 26, 51, 77, 102, 128, 153, 179, 204, 230, 255]
            : [64, 76, 102, 115, 153, 179, 204];
        if (isHighlight || isShape)
            SetOptions(OpacityBox, opacities.Append(alpha).Distinct().Order(), alpha, ToolPresets.OpacityLabel,
                opacity => annotation.Style with { Argb = (annotation.Argb & 0x00FFFFFF) | ((uint)opacity << 24) });
        BoldBox.IsChecked = annotation.Bold;
        OutlineBox.IsChecked = annotation.Outline;
        NumberBox.Text = annotation.Number.ToString(CultureInfo.InvariantCulture);

        _ready = true;
        RefreshPreview();
        Loaded += (_, _) => (isObscure ? (Control)FilterBox : isControl ? ControlShapeBox :
            annotation.Kind == AnnotationKind.Eraser ? SizeBox :
            annotation.Image is null ? (Control)ColorBox : ImageBorderBox).Focus();
    }

    internal event Action<Annotation>? PreviewChanged;

    internal bool SaveAsDefault => DefaultBox.IsChecked == true && DefaultBox.IsEnabled;
    internal int Number => TryReadNumber(out var number) ? number : _annotation.Number;

    internal Annotation EditedAnnotation
    {
        get
        {
            var style = SelectedStyle;
            return _annotation.Image is { } image
                ? _annotation with
                {
                    Argb = style.Argb, Size = style.Size,
                    Image = image with { Border = ImageBorderBox.IsChecked == true, Shadow = ImageShadowBox.IsChecked == true }
                }
                : style.CreateAnnotation(_annotation.Kind, _annotation.Points, _annotation.PresetIndex,
                    style.Control is null ? _annotation.Text : ControlTextBox.Text.ReplaceLineEndings("\n"), Number)
                    with { Transform = _annotation.Transform, TextWidth = _annotation.TextWidth, TextHeight = _annotation.TextHeight };
        }
    }

    internal AnnotationStyle SelectedStyle
    {
        get
        {
            var color = ColorBox.SelectedItem as ToolPresets.StyleColor;
            var rgb = (color?.Argb ?? _annotation.Argb) & 0x00FFFFFF;
            var alpha = SelectedValue(OpacityBox, (byte)(_annotation.Argb >> 24));
            var control = _annotation.Control is { } original ? new ControlStyle(
                SelectedValue(ControlShapeBox, original.Shape), ControlCheckedBox.IsChecked == true,
                TryReadControlPercent(out var percent) ? percent : original.Percent) : null;
            return new AnnotationStyle(rgb | ((uint)alpha << 24), TryReadSize(out var size) ? size : _annotation.Size,
                SelectedValue(PatternBox, _annotation.Pattern), SelectedValue(ArrowShapeBox, _annotation.Arrowhead),
                BoldBox.IsChecked == true, SelectedValue(FontBox, _annotation.Font), OutlineBox.IsChecked == true,
                SelectedValue(FrameShapeBox, _annotation.Frame), SelectedValue(NumberShapeBox, _annotation.Marker),
                SelectedValue(ConnectorBox, _annotation.Connector), SelectedValue(FilterBox, _annotation.Filter), control,
                SelectedValue(FrameShapeBox, _annotation.Bubble));
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Brand.ApplyCaption(this);
    }

    private void ApplyClicked(object sender, RoutedEventArgs e)
    {
        if (SizeRow.Visibility == Visibility.Visible && SizeBox.IsEnabled && !TryReadSize(out _))
        {
            SizeError.Visibility = Visibility.Visible;
            SizeBox.Focus();
            return;
        }
        if (_annotation.Kind == AnnotationKind.Number && !TryReadNumber(out _))
        {
            NumberError.Visibility = Visibility.Visible;
            NumberBox.Focus();
            return;
        }
        if (ControlPercentRow.Visibility == Visibility.Visible && !TryReadControlPercent(out _))
        {
            ControlPercentError.Visibility = Visibility.Visible;
            ControlPercentBox.Focus();
            return;
        }
        DialogResult = true;
    }

    private void StyleChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
            return;
        if (TryReadSize(out _))
            SizeError.Visibility = Visibility.Collapsed;
        RefreshPreview();
        PreviewChanged?.Invoke(EditedAnnotation);
    }

    private void SizeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down))
            return;

        var current = int.TryParse(SizeBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : Math.Round(_annotation.Size, MidpointRounding.AwayFromZero);
        var next = Math.Clamp(current + (e.Key == Key.Up ? 1 : -1), 0, AnnotationStyle.MaximumSize);
        SizeBox.Text = next.ToString(CultureInfo.InvariantCulture);
        SizeBox.CaretIndex = SizeBox.Text.Length;
        e.Handled = true;
    }

    private bool TryReadSize(out double size)
    {
        if (int.TryParse(SizeBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) &&
            value is >= 0 and <= AnnotationStyle.MaximumSize)
        {
            size = value;
            return true;
        }

        size = _annotation.Size;
        return SizeBox.Text == _originalSizeText;
    }

    private void RefreshPreview()
    {
        if (_annotation.Image is not null)
        {
            ColorBox.IsEnabled = SizeBox.IsEnabled = ImageBorderBox.IsChecked == true;
            PreviewImage.Source = new DrawingImage(AnnotationGraphics.Create(EditedAnnotation));
            return;
        }

        var style = SelectedStyle;
        if (style.Control is { } control)
        {
            var showsText = AnnotationGraphics.ControlHasText(control.Shape);
            var showsPercent = AnnotationGraphics.ControlHasPercent(control.Shape);
            ControlTextRow.Visibility = ColorRow.Visibility = SizeRow.Visibility = FontRow.Visibility = BoldBox.Visibility =
                showsText ? Visibility.Visible : Visibility.Collapsed;
            ControlCheckedBox.Visibility = AnnotationGraphics.ControlHasCheck(control.Shape) ? Visibility.Visible : Visibility.Collapsed;
            ControlPercentRow.Visibility = showsPercent ? Visibility.Visible : Visibility.Collapsed;
            if (!showsPercent || TryReadControlPercent(out _))
                ControlPercentError.Visibility = Visibility.Collapsed;
            ControlTextLabel.Content = control.Shape switch
            {
                ControlShape.Dialog => "Title and body",
                ControlShape.ListBox or ControlShape.DropDown => "Items",
                ControlShape.Tabs => "Tab labels",
                _ => "Text"
            };
            ControlTextBox.ToolTip = control.Shape switch
            {
                ControlShape.Dialog => "Enter the title on the first line and the message below.",
                ControlShape.DropDown => "Enter the selected item on the first line and menu options below.",
                ControlShape.ListBox or ControlShape.Tabs => "Enter one label per line.",
                _ => null
            };
            PatternRow.Visibility = Visibility.Collapsed;
            PreviewImage.Source = new DrawingImage(AnnotationGraphics.CreateLocal(EditedAnnotation));
            return;
        }
        if (_annotation.Kind == AnnotationKind.Obscure)
        {
            SizeRow.Visibility = style.Filter == ObscureFilter.Cover ? Visibility.Collapsed : Visibility.Visible;
            DefaultBox.IsEnabled = style.Filter != ObscureFilter.Cover;
        }
        var showsPattern = _annotation.Kind is AnnotationKind.Line or AnnotationKind.Freehand or AnnotationKind.Frame ||
            (_annotation.Kind == AnnotationKind.Arrow && ToolPresets.UsesStrokePattern(style.Arrowhead));
        PatternRow.Visibility = showsPattern ? Visibility.Visible : Visibility.Collapsed;
        var validNumber = TryReadNumber(out var number);
        if (validNumber)
            NumberError.Visibility = Visibility.Collapsed;
        PreviewImage.Source = AnnotationPreview.Render(_annotation.Kind, style, validNumber ? number : Math.Max(1, Number));
    }

    private bool TryReadNumber(out int number) =>
        int.TryParse(NumberBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number > 0;

    private bool TryReadControlPercent(out int percent) =>
        int.TryParse(ControlPercentBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out percent) && percent is >= 0 and <= 100;

    private void SetOptions<T>(ComboBox box, IEnumerable<T> options, T selected, Func<T, string> label,
        Func<T, AnnotationStyle> getStyle)
    {
        var template = (DataTemplate)FindResource("StyleOption");
        foreach (var option in options)
        {
            var style = getStyle(option);
            var preview = _annotation.Image is { } image
                ? new DrawingImage(AnnotationGraphics.Create(_annotation with { Size = style.Size, Image = image with { Border = true } }))
                : AnnotationPreview.Render(_annotation.Kind, style, Math.Max(1, _annotation.Number));
            var name = label(option);
            var item = new ComboBoxItem { Content = new StyleOption(name, preview), ContentTemplate = template, Tag = option };
            AutomationProperties.SetName(item, name);
            box.Items.Add(item);
            if (EqualityComparer<T>.Default.Equals(option, selected))
                box.SelectedItem = item;
        }
    }

    private static T SelectedValue<T>(ComboBox box, T fallback) =>
        box.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;

    private sealed record StyleOption(string Name, ImageSource Preview);
}
