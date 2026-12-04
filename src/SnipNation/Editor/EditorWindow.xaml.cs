using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;
using SnipNation.Windows;
using Forms = System.Windows.Forms;

namespace SnipNation.Editor;

public partial class EditorWindow : Window
{
    private const double ZoomStep = 1.25;
    private readonly CaptureFile? _capture;
    private readonly ExternalImage? _externalImage;
    private readonly BitmapSource _original;
    private readonly EditorSurface _surface;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Stack<CaptureEdits> _undo;
    private readonly Stack<CaptureEdits> _redo;
    private readonly List<ImagePoint> _stroke = [];
    private BitmapSource _image;
    private CaptureEdits _edits;
    private SavedCaptureEdits _saved;
    private bool _isDirty;
    private AnnotationKind? _tool;
    private int _selected = -1;
    private ImagePoint? _anchor;
    private Annotation? _preview;
    private Annotation? _stylePreview;
    private AnnotationStyle? _gestureStyle;
    private int _gestureNumber;
    private int _clickTarget = -1;
    private uint? _eraserColor;
    private ElementHandle? _elementHandle;
    private PixelRect? _cropSelection;
    private PixelRect? _cropStart;
    private CropEdge _cropEdge;
    private bool _fit = true;
    private bool _applying;

    internal EditorWindow(ExternalImage image, ToolPresets presets)
        : this(null, image.Bitmap, new SavedCaptureEdits(new CaptureEdits([]), "0"), presets)
    {
        _externalImage = image;
        Title = $"{Path.GetFileName(image.Path)} – SnipNation";
    }

    internal EditorWindow(CaptureFile? capture, BitmapSource original, SavedCaptureEdits document, ToolPresets presets)
    {
        _capture = capture;
        _original = original;
        _presets = presets;
        if (document.Undo.Concat(document.Redo).Any(edits => edits.Crop is { } crop &&
                !crop.FitsWithin(original.PixelWidth, original.PixelHeight)))
            throw new InvalidDataException("The edit history contains a crop outside the original screenshot.");
        _saved = document;
        _edits = document.Edits;
        _undo = new Stack<CaptureEdits>(document.Undo.Reverse());
        _redo = new Stack<CaptureEdits>(document.Redo.Reverse());
        _image = Images.Crop(original, _edits.Crop);
        _surface = new EditorSurface(_image) { Cursor = Cursors.Arrow };
        InitializeComponent();

        ImageLayout.LayoutTransform = _scale;
        CanvasHost.Child = _surface;
        _surface.MouseLeftButtonDown += BeginGesture;
        _surface.MouseMove += MovePointer;
        _surface.MouseLeftButtonUp += EndGesture;
        var settings = AnnotationMenuItem("Settings", "settings");
        settings.Click += EditAnnotationStyle;
        var copy = AnnotationMenuItem("Copy", "copy");
        copy.InputGestureText = "Ctrl+C";
        copy.Click += async (_, _) => await CopySelectionAsync();
        var remove = AnnotationMenuItem("Remove", "remove");
        remove.InputGestureText = "Delete";
        remove.Click += (_, _) => DeleteSelection();
        var menu = new ContextMenu { Items = { settings, copy, remove } };
        menu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete)
            {
                DeleteSelection();
                e.Handled = true;
            }
        };
        _surface.ContextMenu = menu;
        _surface.ContextMenuOpening += AnnotationMenuOpening;
        _surface.LostMouseCapture += (_, _) =>
        {
            if (_anchor is not null && IsCropping)
                _cropSelection = _cropStart;
            ClearGesture();
        };
        Loaded += (_, _) => FitToViewport();
        UpdateView();
    }

    internal event Action? Saved;
    internal event Action? OpenImageRequested;

    private Annotation[] Annotations => _edits.Annotations;
    private Annotation? SelectedAnnotation => _selected >= 0 ? Annotations[_selected] : null;
    private bool IsCropping => CropButton.IsChecked == true;
    private bool IsTransforming => _tool is null || _elementHandle is not null;
    private bool DrawsByDragging => _tool is AnnotationKind.Arrow or AnnotationKind.Line or AnnotationKind.Freehand
        or AnnotationKind.Frame or AnnotationKind.Shape or AnnotationKind.Highlight or AnnotationKind.Obscure or AnnotationKind.Text
        or AnnotationKind.SpeechBubble or AnnotationKind.Eraser;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        var dpi = NativeMethods.GetDpiForWindow(handle);
        var scale = (dpi == 0 ? 96 : dpi) / 96.0;
        if (Width * scale > area.Width || Height * scale > area.Height)
        {
            var availableWidth = area.Width / scale;
            var availableHeight = area.Height / scale;
            MinWidth = Math.Min(MinWidth, availableWidth);
            MinHeight = Math.Min(MinHeight, availableHeight);
            Width = Math.Min(Width, availableWidth);
            Height = Math.Min(Height, availableHeight);
            Left = area.Left / scale + (availableWidth - Width) / 2;
            Top = area.Top / scale + (availableHeight - Height) / 2;
        }
        Brand.ApplyCaption(this);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        FinishInlineText(apply: true);
        e.Cancel = _applying || !Save(closing: true);
        base.OnClosing(e);
    }

    private void ToolChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
            return;

        FinishInlineText(apply: true);
        ClearGesture();
        ClosePresets();
        ResetToolIcon();
        _tool = Enum.TryParse<AnnotationKind>((string?)((RadioButton)sender).Tag, out var kind) ? kind : null;
        _toolButton = _tool is null ? null : (RadioButton)sender;
        _activePreset = AnnotationPresetStore.IndexAt(0);
        _selected = -1;
        UpdateToolIcon();
        UpdateCursor();
        UpdateView();
    }

    private Cursor ToolCursor => _tool switch
    {
        AnnotationKind.Text => Cursors.IBeam,
        null => Cursors.Arrow,
        _ => Cursors.Cross
    };

    private void UpdateCursor() => _surface.Cursor = IsCropping ? Cursors.Cross : ToolCursor;

    private void BeginGesture(object sender, MouseButtonEventArgs e)
    {
        if (_anchor is not null)
            return;

        if (_tool is AnnotationKind.Text or AnnotationKind.SpeechBubble && _textEdit is not null)
        {
            FinishInlineText(apply: true);
            SelectTool.IsChecked = true;
            _surface.Focus();
            e.Handled = true;
            return;
        }

        _surface.Focus();
        var cursor = e.GetPosition(_surface);
        _elementHandle = !IsCropping && SelectedAnnotation is { } selected
            ? ElementTransform.HitHandle(selected, cursor, _scale.ScaleX)
            : null;
        if (!IsCropping && _tool is null)
        {
            if (_elementHandle is null)
                _selected = FindAnnotation(cursor);
            UpdateView();
            if (_selected < 0)
                return;
            if (_elementHandle is null && e.ClickCount == 2)
            {
                var annotation = Annotations[_selected];
                if (annotation.Kind is AnnotationKind.Text or AnnotationKind.SpeechBubble or AnnotationKind.Control)
                {
                    e.Handled = true;
                    if (annotation.Kind is AnnotationKind.Text or AnnotationKind.SpeechBubble)
                        StartInlineText(annotation, _selected);
                    else
                        EditSelectedStyle();
                    return;
                }
            }
        }

        if (_surface.CaptureMouse())
        {
            var point = ImagePosition(cursor);
            _anchor = point;
            if (IsCropping)
            {
                _cropStart = _cropSelection;
                _cropEdge = _cropSelection is { } area ? CropRegion.HitTest(area, cursor, 7 / _scale.ScaleX) : CropEdge.None;
            }
            else
            {
                if (!IsTransforming && DrawsByDragging)
                    _clickTarget = FindAnnotation(cursor);
                _gestureStyle = _tool is { } kind ? _presets.ForImage(kind, _activePreset, _image.PixelWidth, _image.PixelHeight) : null;
                if (_tool == AnnotationKind.Eraser && _gestureStyle is { } eraser)
                    _gestureStyle = eraser with { Argb = (_eraserColor ??= Images.DominantBackground(_image)),
                        Pattern = StrokePattern.Solid };
                _stroke.Add(point);
                if (_tool == AnnotationKind.Number)
                    _gestureNumber = _edits.NextNumber;
                if (_tool is AnnotationKind.Number or AnnotationKind.Control)
                {
                    UpdateGesture(point);
                }
            }
        }
        else
            _elementHandle = null;
        e.Handled = true;
    }

    private void MovePointer(object sender, MouseEventArgs e)
    {
        var pointer = e.GetPosition(_surface);
        if (_anchor is not null)
            UpdateGesture(ImagePosition(pointer));
        else if (IsCropping && _cropSelection is { } crop)
            _surface.Cursor = CropRegion.CursorFor(CropRegion.HitTest(crop, pointer, 7 / _scale.ScaleX));
        else if (!IsCropping)
            _surface.Cursor = SelectionCursor(pointer);
    }

    private void EndGesture(object sender, MouseButtonEventArgs e)
    {
        if (_anchor is null)
            return;

        UpdateGesture(ImagePosition(e.GetPosition(_surface)));
        var preview = _preview;
        var replacing = IsTransforming;
        var clicked = _clickTarget;
        ClearGesture();
        if (preview is not null)
        {
            if (replacing)
                ReplaceSelected(preview);
            else if (preview.Kind is AnnotationKind.Text or AnnotationKind.SpeechBubble)
                StartInlineText(preview);
            else
            {
                _selected = -1;
                Add(preview);
            }
        }
        else if (clicked >= 0)
            SelectAnnotation(clicked);
        e.Handled = true;
    }

    private void UpdateGesture(ImagePoint point)
    {
        if (_anchor is not { } start)
            return;

        var dx = point.X - start.X;
        var dy = point.Y - start.Y;
        var moved = dx * dx + dy * dy >= 1;
        if (_clickTarget >= 0)
        {
            if (Math.Abs(dx) * _scale.ScaleX < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(dy) * _scale.ScaleY < SystemParameters.MinimumVerticalDragDistance)
                return;
            _clickTarget = -1;
        }

        if (IsCropping)
        {
            _cropSelection = _cropStart is { } crop && _cropEdge != CropEdge.None
                ? CropRegion.Resize(crop, _cropEdge, new Vector(dx, dy), _image.PixelWidth, _image.PixelHeight)
                : Math.Abs(dx) >= 1 && Math.Abs(dy) >= 1
                ? PixelRect.FromEdges(
                    (int)Math.Floor(Math.Min(start.X, point.X)), (int)Math.Floor(Math.Min(start.Y, point.Y)),
                    (int)Math.Ceiling(Math.Max(start.X, point.X)), (int)Math.Ceiling(Math.Max(start.Y, point.Y)))
                : _cropStart;
        }
        else if (_tool is not { } kind || _elementHandle is not null)
        {
            if (!moved)
                _preview = null;
            else if (_elementHandle is { } handle && SelectedAnnotation is { } annotation)
                _preview = ElementTransform.Drag(annotation, handle, new Point(start.X, start.Y), new Point(point.X, point.Y),
                    keepAspect: !Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            else
                _preview = Annotations[_selected].Offset(dx, dy);
        }
        else if (kind is AnnotationKind.Text or AnnotationKind.SpeechBubble)
        {
            _preview = TextAnnotation(kind, start, point);
        }
        else if (kind == AnnotationKind.Number)
        {
            var style = _gestureStyle!;
            var minimumConnector = Math.Max(4 / _scale.ScaleX, style.Size / 2 + 4);
            ImagePoint[] points = dx * dx + dy * dy >= minimumConnector * minimumConnector ? [start, point] : [start];
            _preview = style.CreateAnnotation(kind, points, _activePreset, number: _gestureNumber);
        }
        else if (_gestureStyle is { Control: { } control } controlStyle)
        {
            var defaults = AnnotationGraphics.ControlDefaults(control.Shape);
            var threshold = Math.Max(1, 4 / _scale.ScaleX);
            ImagePoint[] points;
            if (Math.Abs(dx) >= threshold && Math.Abs(dy) >= threshold)
            {
                points = [start, point];
            }
            else
            {
                var width = Math.Min(defaults.Size.Width, _image.PixelWidth);
                var height = Math.Min(defaults.Size.Height, _image.PixelHeight);
                var x = Math.Min(start.X, _image.PixelWidth - width);
                var y = Math.Min(start.Y, _image.PixelHeight - height);
                points = [new(x, y), new(x + width, y + height)];
            }
            _preview = controlStyle.CreateAnnotation(kind, points, _activePreset, defaults.Text);
        }
        else if (kind is AnnotationKind.Freehand or AnnotationKind.Eraser)
        {
            var last = _stroke[^1];
            if (Math.Abs(last.X - point.X) >= 0.5 || Math.Abs(last.Y - point.Y) >= 0.5)
                _stroke.Add(point);
            _preview = _stroke.Count >= 2
                ? _gestureStyle!.CreateAnnotation(kind, _stroke.ToArray(), _activePreset)
                : null;
        }
        else
        {
            var valid = kind is AnnotationKind.Highlight or AnnotationKind.Frame or AnnotationKind.Shape or AnnotationKind.Obscure
                ? Math.Abs(dx) >= 1 && Math.Abs(dy) >= 1
                : moved;
            if (kind is AnnotationKind.Arrow or AnnotationKind.Line && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                point = SnapDirection(start, dx, dy);
            _preview = valid ? _gestureStyle!.CreateAnnotation(kind, [start, point], _activePreset) : null;
        }
        UpdateView();
    }

    private static ImagePoint SnapDirection(ImagePoint start, double dx, double dy)
    {
        const double step = Math.PI / 4;
        var angle = Math.Round(Math.Atan2(dy, dx) / step) * step;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        return new ImagePoint(start.X + distance * Math.Cos(angle), start.Y + distance * Math.Sin(angle));
    }

    private void ClearGesture()
    {
        if (_anchor is null)
            return;
        _anchor = null;
        _preview = null;
        _gestureStyle = null;
        _clickTarget = -1;
        _elementHandle = null;
        _cropStart = null;
        _stroke.Clear();
        _surface.ReleaseMouseCapture();
        UpdateView();
    }

    private ImagePoint ImagePosition(Point point)
    {
        if (!IsCropping && IsTransforming && SelectedAnnotation is not null)
            return new ImagePoint(point.X, point.Y);

        var inset = IsCropping ? 0 : 1;
        return new ImagePoint(Math.Clamp(point.X, 0, _image.PixelWidth - inset),
            Math.Clamp(point.Y, 0, _image.PixelHeight - inset));
    }

    private void CropModeChanged(object sender, RoutedEventArgs e)
    {
        FinishInlineText(apply: true);
        ClearGesture();
        ClosePresets();
        CropActions.Visibility = IsCropping ? Visibility.Visible : Visibility.Collapsed;
        ToolRail.IsEnabled = !IsCropping;
        if (IsCropping)
            ResetToolIcon();
        else
            UpdateToolIcon();
        _cropSelection = IsCropping ? new PixelRect(0, 0, _image.PixelWidth, _image.PixelHeight) : null;
        _selected = -1;
        UpdateCursor();
        UpdateView();
    }

    private void ApplyCrop()
    {
        if (_cropSelection is not { } crop || _anchor is not null)
            return;

        ExitCropMode();
        if (crop != new PixelRect(0, 0, _image.PixelWidth, _image.PixelHeight))
            Commit(_edits.CropTo(crop));
    }

    private int FindAnnotation(Point point) =>
        Array.FindLastIndex(Annotations, mark => AnnotationGraphics.HitTest(mark, point, 5 / _scale.ScaleX));

    private void SelectAnnotation(int index)
    {
        SelectTool.IsChecked = true;
        _selected = index;
        UpdateView();
    }

    private void Add(Annotation annotation) => Commit(_edits.Add(annotation));

    private void ReplaceSelected(Annotation annotation) => Commit(_edits.ReplaceAt(_selected, annotation));

    private void DeleteSelection()
    {
        _surface.ContextMenu.IsOpen = false;
        if (_selected < 0)
            return;
        var index = _selected;
        _selected = -1;
        Commit(_edits.RemoveAt(index));
    }

    private void Commit(CaptureEdits next)
    {
        _undo.Push(_edits);
        _redo.Clear();
        SetEdits(next);
    }

    private void Restore(Stack<CaptureEdits> source, Stack<CaptureEdits> destination)
    {
        if (!source.TryPop(out var previous))
            return;

        ClearGesture();
        ClosePresets();
        CropButton.IsChecked = false;
        destination.Push(_edits);
        _selected = -1;
        SetEdits(previous);
    }

    private void SetEdits(CaptureEdits edits)
    {
        var imageChanged = edits.Crop != _edits.Crop;
        _edits = edits;
        _isDirty = edits != _saved.Edits || (_capture is not null &&
            (!_undo.SequenceEqual(_saved.Undo) || !_redo.SequenceEqual(_saved.Redo)));
        if (imageChanged)
        {
            _image = Images.Crop(_original, edits.Crop);
            _eraserColor = null;
            _surface.SetImage(_image);
            FitToViewport();
        }
        UpdateView();
    }

    private void UpdateView()
    {
        UndoButton.IsEnabled = _undo.Count > 0;
        RedoButton.IsEnabled = _redo.Count > 0;
        SaveButton.IsEnabled = _isDirty;
        ApplyCropButton.IsEnabled = _cropSelection is not null && _anchor is null;
        if (_textEdit is { } text)
            _surface.SetView(Annotations, _textIndex, text with { Text = InlineText.Text }, _textIndex >= 0, _scale.ScaleX,
                _cropSelection, showSelection: false, showTextBoxHandles: text is { Kind: AnnotationKind.Text, TextWidth: not null });
        else
            _surface.SetView(Annotations, _selected, _stylePreview ?? _preview, _stylePreview is not null || IsTransforming,
                _scale.ScaleX, _cropSelection);
    }

    private bool Save(bool closing = false)
    {
        if (!_isDirty)
            return true;

        try
        {
            if (_externalImage is { } external)
            {
                Images.SaveExternal(external, Images.Compose(_image, Annotations));
                _saved = _saved with { Edits = _edits };
            }
            else if (_capture is { } capture)
            {
                var undo = _undo.ToArray();
                var redo = _redo.ToArray();
                var revision = CaptureStore.SaveEdits(capture, _edits, _saved.Revision, undo, redo);
                _saved = new SavedCaptureEdits(_edits, revision) { Undo = undo, Redo = redo };
            }
            _isDirty = false;
            SetStatus(null);
            UpdateView();
            Saved?.Invoke();
            return true;
        }
        catch (CaptureEditConflictException)
        {
            if (closing && _edits == _saved.Edits)
                return true;
            SetStatus("This screenshot was edited elsewhere. Reopen it to load the saved edits.");
            return false;
        }
        catch (Exception error) when (Images.IsFileError(error) ||
            (_externalImage is not null && error is ArgumentException or InvalidOperationException))
        {
            SetStatus("Could not save the edits.");
            Trace.TraceWarning("Save edits: {0}", error.Message);
            return false;
        }
    }

    private async Task<bool> CopyAsync()
    {
        try
        {
            var copied = await Images.CopyAsync(Images.Compose(_image, Annotations));
            SetStatus(copied ? null : "Clipboard is busy.");
            return copied;
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            SetStatus("Could not copy the image.");
            Trace.TraceWarning("Copy edited image: {0}", error.Message);
            return false;
        }
    }

    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            FileName = _externalImage is { } external ? Path.GetFileNameWithoutExtension(external.Path) : "Screenshot",
            Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var path = Path.GetFullPath(dialog.FileName);
            if (string.Equals(path, _capture?.OriginalPath ?? _externalImage?.Path, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, _capture?.AnnotationPath, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("Choose a different name for the exported image.");
                return;
            }
            var encode = Images.EncoderFor(path);
            if (encode is null)
            {
                SetStatus("Use a .png, .jpg, or .jpeg file name.");
                return;
            }

            var rendered = Images.Compose(_image, Annotations);
            CaptureStore.WriteFile(path, stream => encode(rendered, stream));
            SetStatus(null);
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            SetStatus("Could not export the image.");
            Trace.TraceWarning("Export: {0}", error.Message);
        }
    }

    private void SetStatus(string? message)
    {
        StatusText.Text = message;
        StatusText.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EditorKeyDown(object sender, KeyEventArgs e)
    {
        RefreshGestureForModifier(sender, e);
        if ((Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.Control &&
            e.Key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus)
        {
            ZoomBy(e.Key is Key.Add or Key.OemPlus ? ZoomStep : 1 / ZoomStep);
            e.Handled = true;
            return;
        }

        if (_textEdit is not null)
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                FinishInlineText(apply: e.Key == Key.Enter);
                if (e.Key == Key.Escape)
                    SelectTool.IsChecked = true;
                _surface.Focus();
                e.Handled = true;
                return;
            }
            if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control)
                return;
            FinishInlineText(apply: true);
        }

        if (e.Key == Key.Escape)
        {
            if (IsCropping)
                ExitCropMode();
            else
            {
                ClearGesture();
                SelectAnnotation(-1);
                _surface.Focus();
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.S: Save(); break;
                case Key.C: _ = CopySelectionAsync(); break;
                case Key.V: Paste(); break;
                case Key.Z: Restore(_undo, _redo); break;
                case Key.Y: Restore(_redo, _undo); break;
                default: return;
            }
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            _ = CopyAsync();
        }
        else if (e.Key == Key.Enter && IsCropping && _cropSelection is not null && _anchor is null)
        {
            ApplyCrop();
        }
        else if (e.Key == Key.Delete && _anchor is null)
        {
            DeleteSelection();
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

    private void RefreshGestureForModifier(object sender, KeyEventArgs e)
    {
        if (_anchor is not null && !IsCropping &&
            e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)
            UpdateGesture(ImagePosition(Mouse.GetPosition(_surface)));
    }

    private void FitToViewport()
    {
        if (_fit && Viewport.ViewportWidth > 32 && Viewport.ViewportHeight > 32)
        {
            var widthRatio = (Viewport.ViewportWidth - 32) / _image.PixelWidth;
            var heightRatio = (Viewport.ViewportHeight - 32) / _image.PixelHeight;
            SetZoom(Math.Min(1, Math.Min(widthRatio, heightRatio)));
        }
    }

    private void SetZoom(double level)
    {
        var scale = Math.Clamp(level, 0.02, 8);
        if (Math.Abs(scale - _scale.ScaleX) < 0.0001)
            return;
        _scale.ScaleX = _scale.ScaleY = scale;
        ZoomText.Text = FormattableString.Invariant($"{scale * 100:0}%");
        UpdateView();
    }

    private void ZoomBy(double factor)
    {
        _fit = false;
        SetZoom(_scale.ScaleX * factor);
    }

    private void ZoomWithWheel(object sender, MouseWheelEventArgs e)
    {
        if (_anchor is not null)
            return;

        var point = e.GetPosition(_surface);
        var before = _surface.TranslatePoint(point, Viewport);
        var scale = _scale.ScaleX;
        ZoomBy(Math.Pow(ZoomStep, e.Delta / 120.0));
        if (_scale.ScaleX != scale)
        {
            Viewport.UpdateLayout();
            var after = _surface.TranslatePoint(point, Viewport);
            Viewport.ScrollToHorizontalOffset(Viewport.HorizontalOffset + after.X - before.X);
            Viewport.ScrollToVerticalOffset(Viewport.VerticalOffset + after.Y - before.Y);
            Viewport.UpdateLayout();
        }
        e.Handled = true;
    }

    private void ViewportChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0 || e.ViewportHeightChange != 0)
            FitToViewport();
    }

    private void FitClicked(object sender, RoutedEventArgs e)
    {
        _fit = true;
        FitToViewport();
    }

    private void ZoomOutClicked(object sender, RoutedEventArgs e) => ZoomBy(1 / ZoomStep);
    private void ZoomInClicked(object sender, RoutedEventArgs e) => ZoomBy(ZoomStep);
    private void OpenImageClicked(object sender, RoutedEventArgs e) => OpenImageRequested?.Invoke();
    private void UndoClicked(object sender, RoutedEventArgs e) => Restore(_undo, _redo);
    private void RedoClicked(object sender, RoutedEventArgs e) => Restore(_redo, _undo);
    private void SaveClicked(object sender, RoutedEventArgs e) => Save();

    private async void ApplyEditsClicked(object sender, RoutedEventArgs e)
    {
        if (_applying || !Save())
            return;

        _applying = true;
        IsEnabled = false;
        bool copied;
        try
        {
            copied = await CopyAsync();
        }
        finally
        {
            _applying = false;
            IsEnabled = true;
        }
        if (copied)
            Close();
    }

    private async void CopyClicked(object sender, RoutedEventArgs e) => await CopyAsync();
    private void ApplyCropClicked(object sender, RoutedEventArgs e) => ApplyCrop();
    private void CancelCropClicked(object sender, RoutedEventArgs e) => ExitCropMode();
    private void ExportClicked(object sender, RoutedEventArgs e) => Export();

    private void ExitCropMode()
    {
        CropButton.IsChecked = false;
        CropButton.Focus();
    }
}
