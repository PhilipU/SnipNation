using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static partial class AnnotationGraphics
{
    private static readonly FontFamily WindowsControlFont = new("Segoe UI");
    private static readonly Brush ControlFace = GrayBrush(240);
    private static readonly Brush ControlHeader = GrayBrush(225);
    private static readonly Brush ControlHighlight = GrayBrush(211);
    private static readonly Pen ControlBorder = FrozenPen(GrayBrush(128), 1);
    private static readonly Pen ControlStroke = FrozenPen(Brushes.DimGray, 1.5);
    private static readonly Pen ControlTrack = FrozenPen(ControlHighlight, 4);
    private static readonly Pen ControlTrackActive = FrozenPen(Brushes.DimGray, 4);

    internal static (string Name, string Text, Size Size) ControlDefaults(ControlShape shape) => shape switch
    {
        ControlShape.Button => ("Button", "OK", new(100, 32)),
        ControlShape.DropDown => ("Drop-down", "Choose an option\nFirst option\nSecond option", new(148, 86)),
        ControlShape.TextBox => ("Text box", "Enter text", new(144, 32)),
        ControlShape.Label => ("Text label", "Name", new(92, 26)),
        ControlShape.CheckBox => ("Check box", "Selected", new(118, 28)),
        ControlShape.RadioButton => ("Radio button", "Option", new(118, 28)),
        ControlShape.ToggleSwitch => ("Toggle switch", "Enabled", new(110, 28)),
        ControlShape.Slider => ("Slider", "", new(138, 28)),
        ControlShape.ProgressBar => ("Progress bar", "", new(136, 20)),
        ControlShape.ListBox => ("List box", "Option 1\nOption 2\nOption 3", new(128, 78)),
        ControlShape.Tabs => ("Tabs", "General\nAdvanced", new(162, 52)),
        ControlShape.Dialog => ("Dialog", "Message\nYour changes were saved.", new(208, 118)),
        _ => throw new ArgumentOutOfRangeException(nameof(shape))
    };

    internal static bool ControlHasText(ControlShape shape) => !ControlHasPercent(shape);

    internal static bool ControlHasCheck(ControlShape shape) =>
        shape is ControlShape.CheckBox or ControlShape.RadioButton or ControlShape.ToggleSwitch;

    internal static bool ControlHasPercent(ControlShape shape) => shape is ControlShape.Slider or ControlShape.ProgressBar;

    private static void DrawControl(DrawingContext context, Annotation annotation, ControlStyle control)
    {
        var bounds = new Rect(ToPoint(annotation.Points[0]), ToPoint(annotation.Points[1]));
        var natural = ControlDefaults(control.Shape).Size;
        if (control.Shape == ControlShape.DropDown && !annotation.Text.Contains('\n'))
            natural.Height = 32;
        var scale = Math.Min(1, Math.Min(bounds.Width / natural.Width, bounds.Height / natural.Height));
        var width = bounds.Width / scale;
        var height = bounds.Height / scale;
        var area = new Rect(0, 0, width, height);
        var middle = height / 2;
        var font = new Typeface(annotation.Font == AnnotationFont.SansSerif ? WindowsControlFont : TextFont(annotation.Font),
            FontStyles.Normal, annotation.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var ink = new SolidColorBrush(ToColor(annotation.Argb));
        var size = Math.Clamp(annotation.Size, 8, 64);

        context.PushTransform(new MatrixTransform(scale, 0, 0, scale, bounds.X, bounds.Y));
        context.PushClip(new RectangleGeometry(area));
        context.DrawRectangle(Brushes.Transparent, null, area);

        switch (control.Shape)
        {
            case ControlShape.Button:
                DrawBox(context, area, ControlFace);
                WriteControlText(context, annotation.Text, area, font, ink, size, centered: true);
                break;
            case ControlShape.TextBox:
                DrawBox(context, area, Brushes.White);
                WriteControlText(context, annotation.Text, new Rect(8, 0, width - 16, height), font, ink, size);
                break;
            case ControlShape.Label:
                WriteControlText(context, annotation.Text, area, font, ink, size);
                break;
            case ControlShape.DropDown:
                var lines = annotation.Text.Split('\n', StringSplitOptions.TrimEntries);
                var headerHeight = lines.Length == 1 ? height : 32;
                var arrowY = headerHeight / 2;
                DrawBox(context, new Rect(0, 0, width, headerHeight), ControlFace);
                WriteControlText(context, lines[0], new Rect(8, 0, width - 36, headerHeight), font, ink, size);
                context.DrawGeometry(null, ControlStroke,
                    Path(new Point(width - 22, arrowY - 2), [new(width - 17, arrowY + 3), new(width - 12, arrowY - 2)], false));
                if (lines.Length > 1)
                    DrawControlList(context, new Rect(0, 35, width, height - 35), lines.AsSpan(1), font, ink, size);
                break;
            case ControlShape.CheckBox:
                DrawBox(context, new Rect(2, middle - 9, 18, 18), control.Checked ? ControlHeader : Brushes.White);
                if (control.Checked)
                    context.DrawGeometry(null, ControlStroke, Path(new Point(6, middle), [new(10, middle + 4), new(16, middle - 4)], false));
                WriteControlText(context, annotation.Text, new Rect(28, 0, width - 28, height), font, ink, size);
                break;
            case ControlShape.RadioButton:
                context.DrawEllipse(Brushes.White, ControlBorder, new Point(11, middle), 9, 9);
                if (control.Checked)
                    context.DrawEllipse(Brushes.DimGray, null, new Point(11, middle), 4.5, 4.5);
                WriteControlText(context, annotation.Text, new Rect(28, 0, width - 28, height), font, ink, size);
                break;
            case ControlShape.ToggleSwitch:
                context.DrawRoundedRectangle(control.Checked ? Brushes.DimGray : ControlHeader, ControlBorder,
                    new Rect(1, middle - 10, 40, 20), 10, 10);
                context.DrawEllipse(Brushes.White, ControlBorder, new Point(control.Checked ? 31 : 11, middle), 6.5, 6.5);
                WriteControlText(context, annotation.Text, new Rect(49, 0, width - 49, height), font, ink, size);
                break;
            case ControlShape.ProgressBar:
                DrawBox(context, area, ControlFace);
                if (control.Percent > 0)
                    context.DrawRoundedRectangle(Brushes.DimGray, null, new Rect(3, 3, (width - 6) * control.Percent / 100, height - 6), 2, 2);
                break;
            case ControlShape.Slider:
                var thumb = 10 + (width - 20) * control.Percent / 100;
                context.DrawLine(ControlTrack, new Point(10, middle), new Point(width - 10, middle));
                context.DrawLine(ControlTrackActive, new Point(10, middle), new Point(thumb, middle));
                context.DrawEllipse(Brushes.White, ControlBorder, new Point(thumb, middle), 8, 8);
                context.DrawEllipse(ControlHighlight, null, new Point(thumb, middle), 4, 4);
                break;
            case ControlShape.ListBox:
                DrawControlList(context, area, annotation.Text.Split('\n', StringSplitOptions.TrimEntries), font, ink, size);
                break;
            case ControlShape.Tabs:
                DrawBox(context, new Rect(0, 28, width, height - 28), Brushes.White);
                var tabs = annotation.Text.Split('\n', StringSplitOptions.TrimEntries);
                var visibleTabs = (int)Math.Min(tabs.Length, (width - 8) / 24);
                var tabWidth = Math.Min(120, (width - 8) / visibleTabs);
                for (var index = 0; index < visibleTabs; index++)
                {
                    var tab = new Rect(4 + index * tabWidth, 1, tabWidth, 27);
                    DrawBox(context, tab, index == 0 ? ControlHighlight : ControlFace);
                    WriteControlText(context, tabs[index], tab, font, ink, size, centered: true);
                }
                break;
            case ControlShape.Dialog:
                DrawBox(context, area, ControlFace);
                context.DrawRectangle(ControlHeader, null, new Rect(1, 1, width - 2, 28));
                var content = annotation.Text.Split('\n', 2, StringSplitOptions.TrimEntries);
                WriteControlText(context, content[0], new Rect(12, 1, width - 42, 28), font, ink, size);
                context.DrawLine(ControlStroke, new Point(width - 21, 11), new Point(width - 13, 19));
                context.DrawLine(ControlStroke, new Point(width - 13, 11), new Point(width - 21, 19));
                if (content.Length > 1)
                    WriteControlText(context, content[1], new Rect(12, 34, width - 24, height - 80), font, ink, size, singleLine: false);
                var button = new Rect(width - 81, height - 38, 68, 26);
                DrawBox(context, button, Brushes.White);
                WriteControlText(context, "OK", button, font, ink, size, centered: true);
                break;
        }

        context.Pop();
        context.Pop();
    }

    private static void DrawControlList(DrawingContext context, Rect bounds, ReadOnlySpan<string> items, Typeface font, Brush ink, double size)
    {
        DrawBox(context, bounds, Brushes.White);
        var rowHeight = Math.Max(20, size + 5);
        var rowCount = (int)Math.Min(items.Length, Math.Max(1, (bounds.Height - 6) / rowHeight));
        var left = bounds.X + 4;
        for (var index = 0; index < rowCount; index++)
        {
            var row = new Rect(left, bounds.Y + 3 + index * rowHeight, bounds.Width - 8, rowHeight);
            if (index == 0)
                context.DrawRectangle(ControlHighlight, null, row);
            row.Inflate(-4, 0);
            WriteControlText(context, items[index], row, font, ink, size);
        }
    }

    private static void DrawBox(DrawingContext context, Rect bounds, Brush fill) =>
        context.DrawRoundedRectangle(fill, ControlBorder, new Rect(bounds.X + 0.5, bounds.Y + 0.5, bounds.Width - 1, bounds.Height - 1), 3, 3);

    private static void WriteControlText(DrawingContext context, string text, Rect bounds, Typeface font, Brush ink,
        double size, bool centered = false, bool singleLine = true)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, size, ink, 1)
        {
            MaxTextWidth = bounds.Width,
            MaxLineCount = singleLine ? 1 : Math.Max(1, (int)(bounds.Height / (size * 1.2))),
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = centered ? TextAlignment.Center : TextAlignment.Left
        };
        context.PushClip(new RectangleGeometry(bounds));
        context.DrawText(label, new Point(bounds.X, bounds.Y + (singleLine ? Math.Max(0, (bounds.Height - label.Height) / 2) : 0)));
        context.Pop();
    }

    private static SolidColorBrush GrayBrush(byte shade)
    {
        var brush = new SolidColorBrush(Color.FromRgb(shade, shade, shade));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Brush brush, double width)
    {
        var pen = new Pen(brush, width);
        pen.Freeze();
        return pen;
    }
}
