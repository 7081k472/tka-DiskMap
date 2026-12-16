<img src="Source/Design/tka/assets/logos/classic/tka-DiskMap.svg" alt="" width="44" align="left">

# tka-DiskMap

A portable disk usage analyzer for Windows. See which folders take up space and explore them in a radar chart or treemap.

[![Latest release](https://img.shields.io/github/v/release/7081k472/tka-DiskMap)](https://github.com/7081k472/tka-DiskMap/releases/latest)
![Platform: Windows x64](https://img.shields.io/badge/Windows-x64-blue)
[![MIT license](https://img.shields.io/badge/License-MIT-blue)](LICENSE)

![Radar overview in light mode](Source/ManualFallback/images/main-light.png)

## Download

| Windows x64 download | How to use it |
| --- | --- |
| `tka-DiskMap-v<version>-Setup-x64.exe` | Recommended. Installs the app for all users and adds a Start menu entry. |
| `tka-DiskMap-v<version>-Portable-x64.zip` | Extract to a writable folder and run `Portable/tka-DiskMap.exe`. Move the entire Portable folder to carry your settings and manual. |

Use [the latest stable release](https://github.com/7081k472/tka-DiskMap/releases/latest). The application includes the .NET runtime. The installer and program are unsigned. Windows SmartScreen may show a warning when you first run either download.

## Features

- Scan a local folder or drive and sort its largest contents.
- Switch between radar and treemap views. Select a folder to see its immediate children.
- Search scanned entries, preview supported files, and export file lists as CSV or text with optional metadata and hashes.
- Review your cleanup collection before moving items to the Recycle Bin.
- Check for updates in the footer. DiskMap verifies the download and preserves settings when installing it.
- Click the app logo to open the [offline manual](Source/ManualFallback/index.html).

| Screen | Screen |
| --- | --- |
| ![Radar in dark mode](Source/ManualFallback/images/main-dark.png) · Radar in dark mode | ![Treemap in dark mode](Source/ManualFallback/images/treemap-dark.png) · Treemap in dark mode |
| ![Search results](Source/ManualFallback/images/search-results.png) · Search results | ![Export options](Source/ManualFallback/images/export-options.png) · Export options |
| ![Appearance settings](Source/ManualFallback/images/settings.png) · Settings | ![File preview](Source/ManualFallback/images/file-preview.png) · File preview |

## Privacy

Scans, previews, favorites and settings stay on the device. Checking for updates contacts GitHub for public release information. The update request does not include scanned paths or files.

## Build from source

On Windows x64 with PowerShell 7, run `pwsh -NoProfile -File ./Source/Build.ps1`. The build restores the pinned .NET SDK and builds the application. Review recent changes in the [changelog](Source/CHANGELOG.txt).

## License

[MIT](LICENSE) · [Bundled component notices](Source/THIRD-PARTY-NOTICES.md)
