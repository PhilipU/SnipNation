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
2. Click an outlined window or drag and release to capture an area. Hover over the exposed part of a main window to capture it with its pop-up. Press **Esc** to cancel.
3. Paste the screenshot with **Ctrl+V**, or double-click it in the tray gallery to edit it. The newest capture appears last. Drag the gallery header to snap it to a screen edge and drag a side or corner to resize it.
4. Pick one of the 12 presets for an annotation tool. With **Text**, click the image and type directly on it. With **Obscure**, drag over a region to cover, blur, or pixelate it. Right-click an annotation and choose **Settings** to preview and change its style.
5. To crop, choose **Crop image**, drag the sides or corners inward, and press **Enter**. The current zoom is shown beside the zoom controls.
6. Press **Ctrl+S** to save your edits or **Ctrl+Shift+C** to copy the edited screenshot. Choose **Apply** (the save icon with a check mark) to save, copy, and close. Use **Export** to save a PNG or JPEG.

Drag with **Frame** to outline an area. With **Numbering**, click to place the next number or drag from the marker to its target. Use **Select** to adjust either end of a connection.

Use **Select** to move an element or drag its handles to resize and rotate it. Hold **Shift** to keep its proportions. **Ctrl+C** copies the selected element and **Ctrl+V** pastes it as an editable element. **Ctrl+V** also pastes images from other apps.

The gallery footer opens **Settings** and the GitHub repository and shows the update status. In **Settings**, choose a screenshot folder, select the **Stable** or **Beta** channel, or choose **Register Print Screen again**. The installer assigns **Print Screen** to SnipNation. The tray menu offers **Ctrl+Shift+Print Screen** as an alternative and shows **Restart to update** when an update is ready.

[Connect SnipNation to an MCP client](MCP.md)

## Screenshots

**On the Microsoft Windows 11 desktop**

![SnipNation tray gallery beside a sample document on the Windows 11 desktop](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/desktop-gallery.png)

![SnipNation editor in a window above the Windows 11 taskbar](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/desktop-editor.png)

<p>
  <img src="https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/capture.png" width="500" alt="SnipNation outlining a window for capture">
  <img src="https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/gallery.png" width="280" alt="SnipNation tray gallery with recent screenshots, Settings, GitHub, and update controls">
</p>

![SnipNation settings showing the screenshot folder, the Stable update channel, and the Print Screen registration button](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/settings.png)

**Arrows, lines, and freehand**

![Editor with the Freehand tool selected and a screenshot annotated with an arrow, a line, and a freehand outline](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-drawing.png)

**Highlights and text**

![Editor with the Text tool selected and a screenshot annotated with a highlight and a text block](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-text.png)

![Styled text being entered directly on the document screenshot](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-inline-text.png)

**Crop**

![The crop frame with eight handles, shaded margins, and the current zoom level](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-crop.png)

**Pasted images**

![A pasted document excerpt selected in the editor with resize and rotation handles, a border, and a shadow](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/editor-pasted-image.png)

![Image settings with a live preview, border color and width, and shadow enabled](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/image-settings.png)

**Tool presets**

![Twelve arrow presets with basic filled arrows in red, green, yellow, and blue along the first row](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-arrow.png)

![Highlight tool with twelve color swatches](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-highlight.png)

![Text tool with sans serif, serif, and monospace samples, each with a plain and outlined version](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-text.png)

![Frame presets with plain rectangles on the first row and rounded rectangles, circles, clouds, and ellipses below](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-frame.png)

![Numbering tool with twelve color, marker shape, and connector presets above a document with numbered steps](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-number.png)

![Obscure presets with solid covers, blur, and pixelation applied to a sample document](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/presets-obscure.png)

![Annotation settings with the arrow shape dropdown open and a preview beside each option](https://raw.githubusercontent.com/PhilipU/SnipNation/readme-screenshots/tool-settings.png)

[Contributing](CONTRIBUTING.md) · [Security policy](SECURITY.md)
