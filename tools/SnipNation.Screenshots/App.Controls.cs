using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;
using SnipNation.Windows;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static async Task SaveWindowsControls(BitmapSource page, CaptureStore store, ToolPresets presets,
        string output, bool testInput)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        CaptureStore.SaveEdits(capture, new CaptureEdits(
        [
            Control(ControlShape.Dialog, 317, 122, 703, 401, "Export document\nChoose a file name and format."),
            Control(ControlShape.Label, 338, 198, 438, 230, "File name"),
            Control(ControlShape.TextBox, 443, 198, 682, 230, "Lorem ipsum"),
            Control(ControlShape.Label, 338, 243, 438, 275, "Format"),
            Control(ControlShape.CheckBox, 336, 301, 437, 329, "Keep a copy"),
            Control(ControlShape.DropDown, 443, 243, 682, 331, "PNG\nPNG\nJPEG")
        ]));
        await SaveEditor(capture, presets, AnnotationKind.Control, output, "editor-controls.png", desktop: false);
        SavePresetPickers(capture, presets, output, [AnnotationKind.Control]);
        if (testInput)
            await VerifyControlEditing(page, store, presets);

        Annotation Control(ControlShape shape, double left, double top, double right, double bottom, string text)
        {
            var index = AnnotationPresetStore.IndexAt((int)shape);
            return presets.Get(AnnotationKind.Control, index).CreateAnnotation(AnnotationKind.Control,
                [new(left, top), new(right, bottom)], index, text);
        }
    }

    private static async Task VerifyControlEditing(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, activate: true);
        var tool = (RadioButton)editor.FindName("ControlTool");
        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        try
        {
            tool.IsChecked = true;
            await Place(new Point(70, 110), new Point(70, 110));
            tool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var picker = (UniformGrid)editor.FindName("PresetButtons");
            ((Button)picker.Children[(int)ControlShape.DropDown]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Place(new Point(70, 161), new Point(250, 255));
            Click(editor, "SaveButton");
            var marks = CaptureStore.LoadEdits(capture).Annotations;
            if (marks is not [{ Control.Shape: ControlShape.Button, Text: "OK" }, { Control.Shape: ControlShape.DropDown }] ||
                Math.Abs(marks[0].Points[1].X - marks[0].Points[0].X - 100) > 0.01 ||
                Math.Abs(marks[1].Points[1].X - marks[1].Points[0].X - 180) > 3)
                throw new InvalidOperationException("Clicking or dragging did not place a control with the correct size.");

            ((RadioButton)editor.FindName("SelectTool")).IsChecked = true;
            await Place(new Point(156, 176), new Point(156, 176));
            var edit = editor.Dispatcher.InvokeAsync(() =>
            {
                var dialog = Current.Windows.OfType<AnnotationStyleDialog>().Single();
                try
                {
                    var shapes = (ComboBox)dialog.FindName("ControlShapeBox");
                    if (shapes.Items.Count != AnnotationPresetStore.SlotCount ||
                        shapes.SelectedItem is not ComboBoxItem { Tag: ControlShape.DropDown, ContentTemplate: not null })
                        throw new InvalidOperationException("Control settings did not show the current shape and its preview.");
                    shapes.SelectedIndex = (int)ControlShape.CheckBox;
                    ((TextBox)dialog.FindName("ControlTextBox")).Text = "Keep a copy";
                    ((CheckBox)dialog.FindName("ControlCheckedBox")).IsChecked = true;
                    Click(dialog, "ApplyStyleButton");
                }
                finally
                {
                    if (dialog.IsVisible)
                        dialog.Close();
                }
            }, DispatcherPriority.ApplicationIdle);
            ((MenuItem)surface.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await edit.Task;
            Click(editor, "SaveButton");
            if (CaptureStore.LoadEdits(capture).Annotations[1] is not
                { Text: "Keep a copy", Control: { Shape: ControlShape.CheckBox, Checked: true } })
                throw new InvalidOperationException("The edited control did not retain its shape, caption, and state.");
            editor.Close();
        }
        finally
        {
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }

        async Task Place(Point start, Point end)
        {
            MoveTo(start);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            mouse_event(0x0002, 0, 0, 0, 0);
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                MoveTo(end);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            finally
            {
                mouse_event(0x0004, 0, 0, 0, 0);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
        }

        void MoveTo(Point point)
        {
            var screen = surface.PointToScreen(point);
            if (!SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y)))
                throw new InvalidOperationException("Could not move the cursor to place or select a control.");
        }
    }
}
