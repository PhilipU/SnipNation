# SnipNation MCP

An MCP client can use SnipNation to capture Windows screenshots, annotate them, and export finished images for a guide. The server uses the same screenshot folder, presets, and image editor as the tray app.

## Connect your client

In the local MCP client, add a stdio server with the full path to your installed **SnipNation.exe** as the command and `--mcp` as the argument. Run the client in the Windows desktop session you want to capture. The client starts the server on demand.

For a client that accepts an `mcpServers` JSON configuration, replace the example path with your installation path.

```json
{
  "mcpServers": {
    "snipnation": {
      "command": "C:\\Users\\Alex\\AppData\\Local\\SnipNation\\current\\SnipNation.exe",
      "args": ["--mcp"]
    }
  }
}
```

Capture and preview calls can return image data to your MCP client.

## Create a guide

Use the **create_guide** prompt with a goal and an output folder, or ask your client to capture the relevant window, mark the controls with numbered callouts, export each step as a PNG, and write instructions with the exported images.

1. Use `list_capture_targets` to get the ID of a visible window or display. Bring the window into view before capturing it. A window capture uses the visible desktop pixels inside its bounds.
2. Call `capture_screenshot` and inspect the preview. To select the area yourself, use the `interactive` target and select a region in the normal capture overlay.
3. Use the response's screenshot ID and revision with `edit_screenshot`. Add callouts, customize their styles, and crop the image as needed. Set `save` to `false` to review a batch before saving it.
4. Export to a full Windows path such as `C:\Guides\Save a document\01-save.png`. Use `open_editor` for manual review while the MCP client is connected. Save changes in the editor before disconnecting.

## Tools

| Tool | Use |
| --- | --- |
| `list_capture_targets` | Discover displays and visible windows with bounds in desktop pixels. |
| `capture_screenshot` | Capture a window, display, desktop region, entire desktop, or interactive selection. Preview and clipboard copying are configurable. |
| `import_image` | Open a local image file as a new editable gallery item. |
| `list_screenshots` | List saved screenshots newest first. Pass `nextCursor` as `before` to fetch the next page. |
| `get_screenshot` | Read image dimensions, saved annotations, crop, and revision. Request the edited or original PNG preview. |
| `edit_screenshot` | Add, update, and remove annotations, crop, or reset to the original. Apply changes in a single batch. |
| `copy_screenshot` | Copy the edited screenshot or original to the Windows clipboard. |
| `export_screenshot` | Save the edited image or original at full resolution as PNG or JPEG. |
| `list_presets` | Read the twelve style presets for each annotation tool. |
| `save_preset` | Save changes to a preset numbered 5 through 12 for later use in MCP and the editor. |
| `get_workspace` | Read the current and default screenshot folders. |
| `set_capture_folder` | Change the screenshot folder shared with the tray gallery. |
| `open_editor` | Open an existing screenshot in the Windows editor. |

## Coordinates and edits

Capture positions use desktop pixels. Displays to the left of or above the primary display can have negative coordinates. Edit positions use pixels from the top-left corner of the current image. Preview metadata includes both preview and source dimensions for translating positions after downscaling.

Add a number with one point for the badge or two points for a badge and connector target. Text uses one point and an optional `textWidth` in pixels for wrapping. With a width, `textHeight` sets the minimum box height. Set either dimension to `0` to clear it. A `speechBubble` uses three points for the two opposite body corners and the tail tip. Choose `roundedRectangle`, `oval`, `cloud`, `burst`, or `star` in `style.bubble`.

Arrows, lines, highlights, frames, filled shapes, and obscure regions use two points. For a filled `shape`, set `style.frame` to its geometry, such as `roundedRectangle`, `circle`, or `triangle`. Use `#AARRGGBB` in `style.color` to set fill opacity. `freehand` and `eraser` accept two or more points. The eraser samples the dominant color of the screenshot background and uses `style.size` for stroke width. For an `obscure` region, choose `blur`, `gaussianBlur`, `boxBlur`, `horizontalBlur`, `verticalBlur`, or `pixelate` in `style.filter`. Set its size to a whole value from 0 to 1,000 pixels. Zero leaves the area unchanged. Updates and removals use the zero-based annotation indexes returned by the server. Presets use numbers 1 through 12 in editor order. Presets 1 through 4 are fixed. Applying a preset scales its size to the image, and an explicit `style.size` supplies the exact pixel value.

Use `transform` to rotate, scale, or move an annotation relative to its `points`. Its `m11`, `m12`, `m21`, and `m22` fields describe the linear transform. Its `x` and `y` fields are offsets in image pixels.

For a `control` annotation, give two opposite corners and choose a preset or set `style.control.shape` to a value returned by `list_presets`. Use `text` for labels. In a drop-down, put the selected item on the first line and the open menu options on subsequent lines. A list or tab strip uses one label per line, and a dialog uses a title followed by its body. Use `style.control.checked` for selection states and `style.control.percent` for slider or progress values from 0 to 100.

An edit batch uses the revision of the saved screenshot. If it changed elsewhere, call `get_screenshot` and review the new edits before retrying. Each operation uses the state produced by the preceding operations. The full-resolution original is kept when edits or a crop are saved.
