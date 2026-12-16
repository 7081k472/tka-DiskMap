#Requires -Version 7.0
param([string]$DotnetPath,[switch]$Offline)

$ErrorActionPreference = 'Stop'
$source = if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Scanner')) { $PSScriptRoot } else { Split-Path -Parent $PSScriptRoot }
if (!$DotnetPath) {
    if (!$Offline) { & (Join-Path $source 'Restore-BuildDependencies.ps1') }
    $DotnetPath = Join-Path $source $(if ($Offline) { '.tools/build-tools/dotnet/dotnet.exe' } else { 'Tools/build-tools/dotnet/dotnet.exe' })
}
$DotnetPath = (Resolve-Path -LiteralPath $DotnetPath).Path
$version = Get-Content -LiteralPath (Join-Path $source 'release/release.json') -Raw | ConvertFrom-Json
$sdk = (Get-Content -LiteralPath (Join-Path $source 'global.json') -Raw | ConvertFrom-Json).sdk.version
$out = Join-Path (Split-Path -Parent $source) "artifacts/v$($version.Version)"
if(Test-Path -LiteralPath $out){throw 'Build output already exists.'}
Push-Location $source
try {
    if ((& $DotnetPath --version) -ne $sdk) { throw "SDK $sdk is required." }
    & ./Release/Export-Icons.ps1 -SourceRoot $source
    $restore = Join-Path $source 'NuGet.Config'
    if ($Offline) {
        $env:NUGET_PACKAGES = Join-Path $source '.tools/build-tools/nuget-packages'
        $restore = Join-Path $out 'offline.nuget.config'
        New-Item -ItemType Directory -Path $out | Out-Null
        Set-Content -LiteralPath $restore -Value '<configuration><packageSources><clear /></packageSources></configuration>'
    }
    & $DotnetPath publish ./Scanner/Scanner.csproj -c Release -r win-x64 --self-contained true -o $out "-p:BuildTimestamp=$($version.BuildTime)" "-p:RestoreConfigFile=$restore" "-p:NuGetAudit=false"
    if($LASTEXITCODE -ne 0){throw 'Build failed.'}
    Copy-Item -LiteralPath tka-DiskMap.default.json -Destination "$out/tka-DiskMap.json"
    Copy-Item -LiteralPath ManualFallback -Destination "$out/Manual" -Recurse
    New-Item "$out/Program" -ItemType Directory | Out-Null
    Copy-Item -LiteralPath release/release.json -Destination "$out/Program/version.json"
} finally { Pop-Location }
