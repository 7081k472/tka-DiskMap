# tka-DiskMap

Portable disk usage analyzer for Windows x64. Explore folders in a radar chart or treemap, search scanned entries and export file lists as CSV or text.

## Run

Download the portable ZIP from [Releases](https://github.com/7081k472/tka-DiskMap/releases), extract it to a writable folder and run `tka-DiskMap.exe`. The app includes the .NET runtime. Keep `tka-DiskMap.json` next to the executable if you want to move your settings and relative favorites with the app.

Click the logo to open the offline manual. The app scans locally. Cleanup actions require your confirmation.

## Build from source

On Windows x64, open PowerShell 7 and run `pwsh -NoProfile -File ./Build.ps1`. The build downloads and checks the pinned .NET SDK if needed. It creates a self-contained executable and default configuration under `artifacts/`. The source includes the vector icons and embedded manual assets used by the app.

## License

See [LICENSE](LICENSE) for DiskMap and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for bundled components.


## GitHub updates

The check in the footer looks for the newest stable release. Downloading an available update saves the portable ZIP after verifying the SHA-256 digest published by GitHub. It leaves the running executable and settings alone.

For a release build, run `pwsh -NoProfile -File ./Build.ps1 -GitHubRepository 7081k472/tka-DiskMap -Package` with the actual public repository. Tag releases as `v<version>` using all four version components. Attach one Windows x64 portable asset named `tka-DiskMap-v<version>-yyyyMMdd-HHmm-CET-win-x64.zip` or use `CEST` when applicable. The app uses the digest from GitHub release metadata.
