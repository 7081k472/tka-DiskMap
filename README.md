# tka-DiskMap

A portable disk usage analyzer for Windows x64. See which folders take up the most space, then drill down in a radar chart or treemap.

**[Download the latest Windows x64 release](https://github.com/7081k472/tka-DiskMap/releases/latest)**

## Screenshots

**Radar view in light mode**

![Radar chart showing folder sizes and a ranked list of subfolders](docs/radar.png)

<details>
<summary>Treemap in dark mode</summary>

![Treemap showing folder sizes as nested rectangles in dark mode](Source/ManualFallback/images/treemap-dark.png)

</details>

Screenshots use sample folders and files.

## Features

- Scan a drive or folder and see its largest subfolders at a glance.
- Switch between radar and treemap views, or search and filter the scanned results.
- Export file lists as CSV or plain text with optional metadata and checksums.
- Click the app logo to open the offline manual.

## Run

For a per-user installation, run the x64 Setup EXE from the release. It adds a Start menu shortcut and a Windows uninstall entry. Uninstall preserves your DiskMap settings. To run portably, extract the ZIP to a writable folder and run `tka-DiskMap.exe`. The app includes the .NET runtime. Keep `tka-DiskMap.json` next to the executable if you want to move your settings and relative favorites with the app.

The app scans locally. Cleanup actions require your confirmation.

## Build from source

On Windows x64, open PowerShell 7 and run `pwsh -NoProfile -File ./Build.ps1`. The build downloads and checks the pinned .NET SDK if needed. It creates a self-contained executable and default configuration under `artifacts/`. The source includes the vector icons and embedded manual assets used by the app.

## GitHub updates

The check in the footer looks for the newest stable release. Downloading an available update saves the portable ZIP after verifying the SHA-256 digest published by GitHub. It leaves the running executable and settings alone.

For a release build, run `pwsh -NoProfile -File ./Build.ps1 -GitHubRepository 7081k472/tka-DiskMap -Package` with the actual public repository. Tag releases as `v<version>` using all four version components. Attach one Windows x64 portable asset named `tka-DiskMap-v<version>-yyyyMMdd-HHmm-CET-win-x64.zip` or use `CEST` when applicable. The app uses the digest from GitHub release metadata.

## Public release files

The [public file inventory](Source/Release/public-files.txt) lists every path in the public Git tree. It includes buildable application source, documentation and example screenshots, licensing, and the scripts needed to build or check a release. The portable ZIP contains the app, empty default settings, and licensing notices. The optional x64 setup installs the same app.

Always review changes in the clean public checkout before pushing. Run `git config core.hooksPath .github/hooks` once per checkout to enable the pre-push file check for `origin`. Review new paths and public assets before updating the inventory. Check the release ZIP before upload with `pwsh -NoProfile -File ./Source/Release/Test-PublicRelease.ps1 -PortableZip <zip>`. Keep the private project, user settings, scans, exports, and development notes outside the public checkout.

Use Inno Setup 7.1.1 to build the installer from a verified `Build.ps1` output. Run `pwsh -NoProfile -File ./Source/Release/Build-Installer.ps1 -AppDirectory <build-dir> -CompilerPath <ISCC.exe> -OutputDirectory <dir>`.

## Privacy

Scans and settings stay on the device. Checking for updates contacts GitHub for public release information. The update request does not include scanned paths or files.

## License

See [LICENSE](LICENSE) for DiskMap and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for bundled components.
