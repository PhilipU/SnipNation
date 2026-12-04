# SnipNation

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/branding/readme-banner-dark.svg">
  <source media="(prefers-color-scheme: light)" srcset="assets/branding/readme-banner-light.svg">
  <img alt="SnipNation — Capture. Edit. Share." src="assets/branding/readme-banner-dark.svg" width="100%">
</picture>

[![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat&logo=data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAABHNCSVQICAgIfAhkiAAAAAlwSFlzAAAA3QAAAN0BcFOiBwAAABl0RVh0U29mdHdhcmUAd3d3Lmlua3NjYXBlLm9yZ5vuPBoAAAIoSURBVFiF7Zc9a1RBFIafM3f27mYhMSYkFjGGvbnZVP4DGwsbCzEpRLC1FUV/gZWFkCYIFgHTp/MXCFpaqqRIYJuAX0EJko/de89roZGIxLgha5p9qzkMZ94Hzhlmjkmi15pbbg3X2sxiagJN8KawWYxzdlIAVxfXqsM1cmFNsKbELMZPQ8YOSdvrCuDywxdxbKIxuXJ7qnV9cfVK2ek8qg/WP4E1gSkgdMm9+wfA/JPV0TRNMzNlLssCasgsQ2TAJBCtDI2d7W/3O53izuDIUJeev2kvXlt48zKtpZ1YiSNAI03TIQDJMEAY9LBNYtHuXEqrld45HKFua9YH6AP0AfoAJy3FmKZLKLTM7L2Qy+UWkAgeXC6Ti+DB8P39M2Fzo6wMPMXSLwr2Gqk0SSLxxOQq5W5y2Y/YzV2FPCRRbvKkkMvcCZWdGIx3Jv9opW/aPlcJ4ACYDqyBMiRCUFSKz6b41sqw4Sbffy4KGYRfJ1HKQAkEcAEyymBAIACxvddeiGnEDyT9TYaz5aMN7W7fa++171YHasevo9g9fq77SfSPnXYTnvot6AP0AfoAxFiJ62ZWAOPA2f8O8PzBxXw/mFtuDVfbRWYhydw9M7NMkBlkwAXgxP/v/zya3VghSTZbkx7KxjBfX33Yqc97WT6uD9a3gGmgdgz/7mbDw2RgN5+tn/cOeQjMyEMuU25iBmMaGOgpwFFwt5bWJkrIXcmMoVwwY5AD498BE4v5SmUiezYAAAAASUVORK5CYII=&logoColor=white)](https://github.com/philipthamm/SnipNation/releases)
![.NET](https://img.shields.io/badge/.NET-5C2D91?style=flat&logo=.net&logoColor=white)
![C#](https://img.shields.io/badge/c%23-%23239120.svg?style=flat=csharp&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-5C2D91?style=flat)
[![GPL-3.0](https://img.shields.io/github/license/philipthamm/SnipNation?style=flat&label=License)](LICENSE)
[![Build and tests](https://img.shields.io/github/actions/workflow/status/philipthamm/SnipNation/ci.yml?branch=main&style=flat&label=CI)](https://github.com/philipthamm/SnipNation/actions/workflows/ci.yml)

SnipNation is a screenshot tool for Windows 11. Capture and annotate screenshots for step-by-step guides and quick explanations for your team.

## Quick start

Download the [Stable installer](https://github.com/philipthamm/SnipNation/releases/latest/download/SnipNation-win-Setup.exe).

1. Press **Print Screen**, or click the SnipNation icon in the system tray and choose **New Screenshot**.
2. Click a green outline to capture the highlighted window or control. Hold **Shift** to snap to whole windows. Click an unmarked area to capture its monitor, double-click to capture all monitors, or drag and release to capture a region. Dashed guides follow the pointer to the monitor edges. Press **Esc** or right-click to cancel.
3. Paste the screenshot with **Ctrl+V**, or double-click it in the tray gallery to edit it. Drag image files into the gallery to import them or onto the editor canvas to insert them as overlays. Drag a gallery thumbnail into File Explorer to copy the edited screenshot as a PNG. The newest image appears last. Scroll with the mouse wheel and hold **Ctrl** to resize thumbnails. Drag the gallery header to snap it to a screen edge and drag a side or corner to resize it. Click outside the gallery or switch to another window to hide it.
4. Pick one of the 12 presets for an annotation tool. Presets scale with the image. With **Text**, click to use the preset font size or drag a box to set the initial size and wrapping width. Drag the box handles to make room for text while keeping the font size. Click an existing annotation or press **Esc** to return to **Select**. With **Obscure**, drag over a region to blur or pixelate it. Right-click an annotation for **Settings**, **Copy**, or **Remove**. Settings preview changes on the image. Type a pixel value from 0 to 1,000 or use **↑** and **↓** to change it by one pixel.
5. Zoom around the pointer with the mouse wheel over the image or surrounding canvas. You can also use **Ctrl+Plus** and **Ctrl+Minus**. To crop, choose **Crop image**, drag the sides or corners inward, and press **Enter**.
6. Close the editor to save your edits. Gallery images retain their undo history. Press **Ctrl+S** to save while you work or **Ctrl+Shift+C** to copy the edited screenshot. Choose **Apply** (the save icon with a check mark) to save, copy, and close. Use **Export** to save a PNG or JPEG.

Choose **Open image** to edit a supported single-frame image directly. Saving overwrites that file in its original folder and format. Drag an image into the gallery to edit a separate copy.

Drag with **Frame** to outline an area or with **Shapes** to add a filled shape. Set its color and opacity in **Settings**. With **Numbering**, click to place the next number or drag from the marker to its target. Select a number and drag its round handle to add or move its connector. Use **Speech Bubble** to place a callout, type on the image, and drag the tip to point at a detail. Use **Eraser** to paint over details with the screenshot's dominant background color.

Choose **Windows controls**, pick a preset, and click or drag to place it. In **Select** mode, double-click a control to edit its text or state.

Use **Select** to move an element or drag its handles to resize and rotate it. Hold **Ctrl** while resizing to change its proportions. Drag either endpoint to adjust a selected arrow or line. Hold **Shift** while drawing an arrow or line to snap to 45° increments. **Ctrl+C** copies the selected element and **Ctrl+V** pastes it as an editable element. **Ctrl+V** also pastes images from other apps.

Right-click an empty area of the gallery and choose **Open folder in File Explorer** to see your saved screenshots. Open **Settings** from the same menu or the gallery footer to choose a screenshot folder, switch between the default **Light** theme and **Dark**, manage updates, or register **Print Screen** again. The **Beta** channel offers the newest version from both stable and beta releases. The footer shows your current version, any available update, and the date of the last installed update once known. It also warns if Windows blocks automatic updates. With automatic updates enabled, SnipNation installs ready updates and restarts when capture and editing are idle. Click the checkmark in the gallery to apply a ready update manually.

[Illustrated user guide](https://github.com/philipthamm/SnipNation/wiki) · [Connect SnipNation to an MCP client](MCP.md)

## Screenshots

**On the Microsoft Windows 11 desktop**

![SnipNation tray gallery beside a sample document on the Windows 11 desktop](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/desktop-gallery.png)

![SnipNation editor in a window above the Windows 11 taskbar](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/desktop-editor.png)

<p>
  <img src="https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/capture.png" width="500" alt="SnipNation outlining a window with dashed guides extending to the edges of the monitor">
  <img src="https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/gallery.png" width="280" alt="SnipNation tray gallery with recent screenshots, the current and available versions, and the last installed update date">
</p>

![SnipNation settings with theme, screenshot folder, update, and Print Screen options](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/settings.png)

![SnipNation editor in the light theme with frames and numbered annotations on a document](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-light.png)

**Arrows, lines, and freehand**

![Editor with the Freehand tool selected and a screenshot annotated with an arrow, a line, and a freehand outline](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-drawing.png)

**Highlights and text**

![Editor with the Text tool selected and a screenshot annotated with a highlight and a text block](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-text.png)

![Styled text being entered directly on the document screenshot](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-inline-text.png)

**Speech bubbles and erasing**

![Editor with a speech bubble pointing to a line in a sample document](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-speech-bubble.png)

![Editor with the Eraser selected and part of a line painted over in the sample document](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-eraser.png)

**Filled shapes**

![Editor with a filled triangle, circle, diamond, and translucent rounded rectangle on a document](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-shapes.png)

**Windows controls**

![A gray dialog with a text box, check box, and open drop-down over a sample document in the editor](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-controls.png)

![Twelve gray presets for buttons, drop-downs, text fields, labels, selection controls, and dialogs](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-controls.png)

**Crop**

![The crop frame with eight handles, shaded margins, and the current zoom level](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-crop.png)

**Pasted images**

![A pasted document excerpt selected in the editor with resize and rotation handles, a border, and a shadow](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/editor-pasted-image.png)

![Image settings with a live preview, border color and width, and shadow enabled](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/image-settings.png)

**Tool presets**

![Twelve arrow presets with basic filled arrows in red, green, yellow, and blue along the first row](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-arrow.png)

![Twelve Highlighter presets showing the tool icon in each color](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-highlight.png)

![Text tool with sans serif, serif, and monospace samples, each with a plain and outlined version](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-text.png)

![Frame presets with plain rectangles on the first row and rounded rectangles, circles, clouds, and ellipses below](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-frame.png)

![Twelve filled shape presets including colored rectangles, circles, ellipses, triangles, diamonds, hexagons, and clouds](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-shapes.png)

![Numbering tool with twelve color, marker shape, and connector presets above a document with numbered steps](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-number.png)

![Twelve Obscure presets previewing strengths for blur, pixelation, and directional filters on a sample document](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-obscure.png)

![Twelve Speech Bubble presets featuring rounded rectangles, ovals, clouds, bursts, and stars](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-speech-bubble.png)

![Twelve Eraser presets showing different stroke widths](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/presets-eraser.png)

![Annotation settings with the arrow shape dropdown open and a preview beside each option](https://raw.githubusercontent.com/philipthamm/SnipNation/readme-screenshots/tool-settings.png)

[Contributing](CONTRIBUTING.md) · [Security policy](SECURITY.md)
