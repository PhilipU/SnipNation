using System.Text.Json.Serialization;

namespace SnipNation.Core;

public enum AnnotationKind
{
    Arrow,
    Line,
    Freehand,
    Highlight,
    Text,
    Frame,
    Number,
    Image,
    Obscure,
    Control,
    SpeechBubble,
    Eraser,
    Shape
}

public readonly record struct ImagePoint(double X, double Y);

public enum StrokePattern
{
    Solid,
    Dashed,
    Dotted
}

public enum ArrowheadStyle
{
    Filled,
    Open,
    DoubleEnded,
    Tapered,
    Curved,
    Block
}

public enum AnnotationFont
{
    SansSerif,
    Serif,
    Monospace
}

public enum FrameShape
{
    Rectangle,
    RoundedRectangle,
    Circle,
    Cloud,
    Ellipse,
    Triangle,
    Diamond,
    Hexagon
}

public enum SpeechBubbleShape
{
    RoundedRectangle,
    Oval,
    Cloud,
    Burst,
    Star
}

public enum NumberShape
{
    Circle,
    RoundedSquare,
    Diamond,
    Square,
    Hexagon,
    Pill
}

public enum ConnectorStyle
{
    Straight,
    Elbow,
    Arrow,
    Dashed,
    Curved,
    Dotted
}

public enum ObscureFilter
{
    Cover,
    Blur,
    Pixelate,
    GaussianBlur,
    BoxBlur,
    HorizontalBlur,
    VerticalBlur
}

public enum ControlShape
{
    Button,
    DropDown,
    TextBox,
    Label,
    CheckBox,
    RadioButton,
    ToggleSwitch,
    Slider,
    ProgressBar,
    ListBox,
    Tabs,
    Dialog
}

public sealed record ControlStyle(ControlShape Shape, bool Checked = false, int Percent = 60)
{
    internal bool IsValid => Enum.IsDefined(Shape) && Percent is >= 0 and <= 100;
}

public readonly record struct AnnotationTransform(double M11, double M12, double M21, double M22, double X, double Y)
{
    internal bool IsValid => double.IsFinite(M11) && double.IsFinite(M12) && double.IsFinite(M21) &&
        double.IsFinite(M22) && double.IsFinite(X) && double.IsFinite(Y) && M11 * M22 - M12 * M21 is >= 1e-12 and <= 1e12;
}

public sealed record AnnotationStyle(uint Argb, double Size, StrokePattern Pattern = StrokePattern.Solid,
    ArrowheadStyle Arrowhead = ArrowheadStyle.Filled, bool Bold = false,
    AnnotationFont Font = AnnotationFont.SansSerif, bool Outline = false, FrameShape Frame = FrameShape.Rectangle,
    NumberShape Marker = NumberShape.Circle, ConnectorStyle Connector = ConnectorStyle.Straight,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ObscureFilter Filter = ObscureFilter.Cover,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ControlStyle? Control = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] SpeechBubbleShape Bubble = SpeechBubbleShape.RoundedRectangle,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ReferenceScale = null)
{
    public const int MaximumSize = 1000;

    internal bool IsValidFor(AnnotationKind kind) => double.IsFinite(Size) && Size >= 0 &&
        (ReferenceScale is null or (>= 0.5 and <= 4)) && Enum.IsDefined(Pattern) &&
        Enum.IsDefined(Arrowhead) && Enum.IsDefined(Font) && Enum.IsDefined(Frame) &&
        Enum.IsDefined(Marker) && Enum.IsDefined(Connector) && Enum.IsDefined(Filter) &&
        Enum.IsDefined(Bubble) && (kind == AnnotationKind.SpeechBubble || Bubble == SpeechBubbleShape.RoundedRectangle) &&
        (kind == AnnotationKind.Control ? Control is { IsValid: true } : Control is null);

    public Annotation CreateAnnotation(AnnotationKind kind, ImagePoint[] points, int? presetIndex = null, string text = "",
        int number = 0) =>
        new(kind, points, Argb, Size, text, Pattern, Arrowhead, Bold, presetIndex, Font, Outline, Frame, Marker, Connector,
            number, Filter: Filter, Control: Control, Bubble: Bubble);
}

public sealed record Annotation(AnnotationKind Kind, ImagePoint[] Points, uint Argb, double Size, string Text = "",
    StrokePattern Pattern = StrokePattern.Solid, ArrowheadStyle Arrowhead = ArrowheadStyle.Filled, bool Bold = false,
    int? PresetIndex = null, AnnotationFont Font = AnnotationFont.SansSerif, bool Outline = false,
    FrameShape Frame = FrameShape.Rectangle, NumberShape Marker = NumberShape.Circle,
    ConnectorStyle Connector = ConnectorStyle.Straight, int Number = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PastedImage? Image = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AnnotationTransform? Transform = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ObscureFilter Filter = ObscureFilter.Cover,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ControlStyle? Control = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TextWidth = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TextHeight = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] SpeechBubbleShape Bubble = SpeechBubbleShape.RoundedRectangle)
{
    public AnnotationStyle Style => new(Argb, Size, Pattern, Arrowhead, Bold, Font, Outline, Frame, Marker, Connector, Filter, Control, Bubble);

    public Annotation Offset(double x, double y) => Transform is { } matrix
        ? this with { Transform = matrix with { X = matrix.X + x, Y = matrix.Y + y } }
        : this with { Points = Points.Select(point => new ImagePoint(point.X + x, point.Y + y)).ToArray() };
}

public sealed record PastedImage(byte[] Png, double Width, double Height, double Rotation = 0,
    bool Border = false, bool Shadow = false)
{
    internal bool IsValid => Png is { Length: > 0 } && Width is >= 1 and <= int.MaxValue &&
        Height is >= 1 and <= int.MaxValue && double.IsFinite(Rotation);
}
