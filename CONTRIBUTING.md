# Contributing

Use [GitHub Issues](https://github.com/philipthamm/SnipNation/issues) to report bugs and suggest features. For a security vulnerability, follow the [security policy](SECURITY.md). Follow the [code of conduct](CODE_OF_CONDUCT.md) when taking part.

Open pull requests against `main`. Write in English and use Conventional Commit subjects such as `fix: preserve annotation color` so Release Please can determine the next version.

Use the .NET SDK selected in [global.json](global.json). Run the build and tests before opening your pull request.

```sh
dotnet restore SnipNation.slnx --locked-mode -warnaserror
dotnet build SnipNation.slnx -c Release --no-restore -warnaserror
dotnet test SnipNation.slnx -c Release --no-build --no-restore
```

On Windows, run `./tools/Test-Mcp.ps1` after a Release build to verify the stdio server, capture, preview, editing, clipboard, and export. Run the test in an interactive desktop session.

## README screenshots

GitHub Actions renders the capture, gallery, editor, and settings views on Windows 11. It also captures the gallery and editor on the Windows desktop with the taskbar visible. Download **snipnation-screenshots** from a pull request's **Build and test** run to review the current images. Successful builds of `main` publish those images to `readme-screenshots`.

When an interface change affects a screenshot, check the result and update the sample content in `tools/SnipNation.Screenshots` if needed. Use the Lorem Ipsum document with its own paper and ink colors. Show the toolbar and the resulting annotations, including the open preset pickers for Arrow, Highlight, Text, Frame, Numbering, Obscure, and Windows controls. Show a composed dialog, inline text editing, the crop handles, a tool settings dropdown, and the handles and settings for a pasted document excerpt.

The [user guide](https://github.com/philipthamm/SnipNation/wiki) also uses this branch for app screenshots, including the region selection and the exported example. Its release download illustration is a browser screenshot.

To produce the same images on Windows after building, run the following command.

```powershell
dotnet run --project tools/SnipNation.Screenshots -c Release --no-build --no-restore -- artifacts/screenshots
```

Add `--desktop` to include the two full-screen images. Run that option in an interactive test session with the taskbar visible and only public content on the desktop.

## Beta and stable releases

Successful CI runs on `main` package a Windows beta on Ubuntu and publish it as a GitHub pre-release. Beta versions use the next patch number from the Release Please manifest and the CI run number. GitHub retains the five newest automated beta releases.

Manually run **Build and test** on a feature branch to verify beta packaging. Download the **snipnation-beta** artifact from that run. Request a stable release through **Actions → Release SnipNation → Run workflow** on `main`.
