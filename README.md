# tka-DiskMap

A portable disk usage analyzer for Windows x64. See which folders take up the most space, then drill down in a radar chart or treemap.

**[Download the latest Windows x64 release](https://github.com/7081k472/tka-DiskMap/releases/latest)**

## Screenshots

**Radar view in light mode**

![Radar chart showing folder sizes and a ranked list of subfolders](Source/ManualFallback/images/main-light.png)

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

Extract the portable ZIP to a writable folder and run `tka-DiskMap.exe`. The app includes the .NET runtime. Keep `tka-DiskMap.json` next to the executable if you want to move your settings and relative favorites with the app.

The app scans locally. Cleanup actions require your confirmation.

## Build from source

On Windows x64, open PowerShell 7 and run `pwsh -NoProfile -File ./Build.ps1`. The build downloads and checks the pinned .NET SDK if needed. It creates a self-contained executable and default configuration under `artifacts/`. The source includes the vector icons and embedded manual assets used by the app.

## GitHub updates

The check in the footer looks for the newest stable release. Downloading an available update saves the portable ZIP after verifying the SHA-256 digest published by GitHub. It leaves the running executable and settings alone.

For a release build, run `pwsh -NoProfile -File ./Build.ps1 -GitHubRepository 7081k472/tka-DiskMap -Package` with the actual public repository. Tag releases as `v<version>` using all four version components. Attach one Windows x64 portable asset named `tka-DiskMap-v<version>-yyyyMMdd-HHmm-CET-win-x64.zip` or use `CEST` when applicable. The app uses the digest from GitHub release metadata.

## License

See [LICENSE](LICENSE) for DiskMap and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for bundled components.
