using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using SnipNation.Core;

namespace SnipNation.Windows;

internal static class WindowComponents
{
    private static readonly SemaphoreSlim QuerySlot = new(1);

    private static readonly ControlType[] Types =
    [
        ControlType.Button, ControlType.CheckBox, ControlType.ComboBox, ControlType.DataGrid,
        ControlType.Document, ControlType.Edit, ControlType.Group, ControlType.Hyperlink, ControlType.Image,
        ControlType.List, ControlType.ListItem, ControlType.Menu, ControlType.MenuBar, ControlType.MenuItem,
        ControlType.Pane, ControlType.ProgressBar, ControlType.RadioButton, ControlType.ScrollBar,
        ControlType.Slider, ControlType.Tab, ControlType.TabItem, ControlType.Table, ControlType.TitleBar,
        ControlType.ToolBar, ControlType.Tree, ControlType.TreeItem
    ];

    internal static async Task<PixelRect[]> ReadAsync(DesktopWindow window, CancellationToken cancellationToken)
    {
        try
        {
            await QuerySlot.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return [];
        }

        try
        {
            return cancellationToken.IsCancellationRequested ? [] :
                await Task.Run(() => Read(window)).ConfigureAwait(false);
        }
        finally
        {
            QuerySlot.Release();
        }
    }

    private static PixelRect[] Read(DesktopWindow window)
    {
        try
        {
            var root = AutomationElement.FromHandle(window.Handle);
            if (root is null)
                return [];
            var condition = new AndCondition(
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
                new OrCondition(Types.Select(type => new PropertyCondition(AutomationElement.ControlTypeProperty, type)).ToArray()));
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            using (cache.Activate())
                return root.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>()
                    .Select(element => Clip(element.Cached.BoundingRectangle, window.Bounds))
                    .Where(bounds => bounds.Width >= 6 && bounds.Height >= 6 && bounds != window.Bounds)
                    .Distinct().OrderBy(bounds => (long)bounds.Width * bounds.Height).ToArray();
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException or
            ElementNotAvailableException or UnauthorizedAccessException or TimeoutException)
        {
            return [];
        }
    }

    private static PixelRect Clip(Rect bounds, PixelRect window)
    {
        var clipped = Rect.Intersect(bounds, new Rect(window.X, window.Y, window.Width, window.Height));
        return clipped.IsEmpty ? default : PixelRect.FromEdges((int)Math.Floor(clipped.Left), (int)Math.Floor(clipped.Top),
            (int)Math.Ceiling(clipped.Right), (int)Math.Ceiling(clipped.Bottom));
    }
}
