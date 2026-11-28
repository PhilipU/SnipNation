# SnipNation

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/branding/readme-banner-dark.svg">
  <source media="(prefers-color-scheme: light)" srcset="assets/branding/readme-banner-light.svg">
  <img alt="SnipNation — Capture. Edit. Share." src="assets/branding/readme-banner-dark.svg" width="100%">
</picture>

[![Windows 11](assets/branding/badges/windows-11.svg)](https://github.com/PhilipU/SnipNation/releases)
![.NET 10](assets/branding/badges/dotnet-10.svg)
![WPF](assets/branding/badges/wpf.svg)
[![GPL-3.0](assets/branding/badges/license.svg)](LICENSE)
[![Build and tests](assets/branding/badges/ci.svg)](https://github.com/PhilipU/SnipNation/actions/workflows/ci.yml)

SnipNation is a screenshot tool for Windows 11. Capture and annotate screenshots for step-by-step guides and quick explanations for your team.

## Quick start

Download the [Stable installer](https://github.com/PhilipU/SnipNation/releases/latest/download/SnipNation-win-Setup.exe).

1. Press **Print Screen**, or click the SnipNation icon in the system tray and choose **Screenshot**.
2. Click an outlined window or drag to capture an area. Hover over the exposed part of a main window to capture it with its pop-up. Press **Esc** to cancel.
3. Paste the screenshot with **Ctrl+V**, or double-click it in the tray gallery to edit it. Each annotation tool has 12 presets. The first row shows the basic red, green, yellow, and blue styles.
4. Right-click an annotation and choose **Settings** to change its style. For presets 5 through 12, **Save as default for this preset** saves the style for future annotations.
5. To crop, choose **Crop image** at the top, drag over the area to keep, and press **Enter**.
6. Press **Ctrl+S** to save your edits or **Ctrl+Shift+C** to copy the edited screenshot. Choose **Apply** (the save icon with a check mark) to save, copy, and close. Use **Export** to save a PNG or JPEG.

Drag with **Frame** to outline an area. With **Numbering**, click to place the next number or drag from the marker to its target. Use **Select** to adjust either end of a connection.

Select an element and press **Ctrl+C** to copy it. Press **Ctrl+V** to paste it as an editable element in the same or another screenshot. **Ctrl+V** also pastes images from other apps.

Drag a pasted image to move it, its corners to resize it, or the round handle to rotate it. Hold **Shift** to keep its proportions while resizing. Right-click the image and choose **Settings** to add a border or shadow.

To change the screenshot folder, right-click the tray icon and choose **Settings**. The gallery shows the screenshots in the chosen folder.

Choose **Stable** or **Beta** under **Update channel** in **Settings**. Choose **Restart to update** from the tray menu when an update is ready.

If **Print Screen** is already in use, right-click the tray icon and choose **Ctrl+Shift+Print Screen** under **Keyboard shortcuts**.

Use a local MCP client to capture, annotate, and export screenshots for a guide. [Connect SnipNation to an MCP client](MCP.md)

## Screenshots

**On the Microsoft Windows 11 desktop**

![SnipNation tray gallery beside a sample document on the Windows 11 desktop](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/desktop-gallery.png)

![SnipNation editor in a window above the Windows 11 taskbar](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/desktop-editor.png)

<p>
  <img src="https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/capture.png" width="500" alt="SnipNation outlining a window for capture">
  <img src="https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/gallery.png" width="280" alt="SnipNation tray gallery with recent screenshots">
</p>

![SnipNation settings showing the screenshot folder and the Stable update channel](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/settings.png)

**Arrows, lines, and freehand**

![Editor with the Freehand tool selected and a screenshot annotated with an arrow, a line, and a freehand outline](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-drawing.png)

**Highlights and text**

![Editor with the Text tool selected and a screenshot annotated with a highlight and a text block](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-text.png)

**Pasted images**

![A pasted document excerpt selected in the editor with resize and rotation handles, a border, and a shadow](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-pasted-image.png)

![Image settings with a live preview, border color and width, and shadow enabled](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/image-settings.png)

**Tool presets**

![Twelve arrow presets with basic filled arrows in red, green, yellow, and blue along the first row](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-arrow.png)

![Highlight tool with twelve color swatches](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-highlight.png)

![Text tool with sans serif, serif, and monospace samples, each with a plain and outlined version](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-text.png)

![Frame presets with plain rectangles on the first row and rounded rectangles, circles, clouds, and ellipses below](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-frame.png)

![Numbering tool with twelve color, marker shape, and connector presets above a document with numbered steps](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-number.png)

[Contributing](CONTRIBUTING.md) · [Security policy](SECURITY.md)
