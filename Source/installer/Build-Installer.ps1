#Requires -Version 7.0
param(
    [Parameter(Mandatory)] [string] $AppDirectory,
    [Parameter(Mandatory)] [string] $CompilerPath,
    [Parameter(Mandatory)] [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$appDirectory = (Resolve-Path -LiteralPath $AppDirectory).Path
$compiler = (Resolve-Path -LiteralPath $CompilerPath).Path
$exe = Join-Path $appDirectory 'tka-DiskMap.exe'
$release = Get-Content -LiteralPath (Join-Path $AppDirectory 'Program/version.json') -Raw | ConvertFrom-Json
$product = (Get-Item -LiteralPath $exe).VersionInfo
$productVersion = [version]::new($product.ProductMajorPart, $product.ProductMinorPart, $product.ProductBuildPart, $product.ProductPrivatePart)
if ($product.ProductName -ne 'tka-DiskMap' -or $productVersion -ne [version]$release.Version) {
    throw 'The input executable must match the DiskMap release metadata.'
}

$output = (Resolve-Path -LiteralPath $OutputDirectory).Path
$fileName = "tka-DiskMap-v$($release.Version)-Setup-x64"
$target = Join-Path $output "$fileName.exe"
if (Test-Path -LiteralPath $target) {
    throw "Installer already exists: $target"
}

& (Join-Path $PSScriptRoot '../Release/Export-Icons.ps1') -SourceRoot (Split-Path -Parent $PSScriptRoot)
& $compiler "/DAppVersion=$($release.Version)" "/DAppDirectory=$appDirectory" "/O$output" "/F$fileName" (Join-Path $PSScriptRoot 'DiskMap.iss')
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $target -PathType Leaf)) {
    throw 'Inno Setup did not create the installer.'
}
Write-Output $target
