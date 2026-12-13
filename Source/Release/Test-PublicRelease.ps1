#Requires -Version 7.0
param(
    [string] $Ref = 'HEAD',
    [string] $PortableZip
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$entries = @(git -C $root ls-tree -r --full-tree $Ref)
if ($LASTEXITCODE -ne 0) { throw 'Unable to enumerate the public Git tree.' }
$paths = foreach ($entry in $entries) {
    if ($entry -cnotmatch '^100(644|755) blob [0-9a-f]+\t(.+)$') {
        throw 'Public source must contain regular files only.'
    }
    $Matches[2]
}
$manifest = @(git -C $root show "${Ref}:Source/Release/public-files.txt")
if ($LASTEXITCODE -ne 0) { throw 'Public file inventory is missing from this revision.' }
$unexpected = @(Compare-Object -ReferenceObject $manifest -DifferenceObject $paths -CaseSensitive)
if ($unexpected.Count) {
    $unexpected | Format-Table | Out-String | Write-Host
    throw 'Public file list changed. Explicitly review every added or removed path before updating the manifest.'
}

$blocked = '([A-Za-z]:[\\/](Users|Temp[\\/]Code)[\\/]|OneDrive[\\/]|github_pat_[A-Za-z0-9_]{20,}|gh[pousr]_[A-Za-z0-9_]{20,}|-----BEGIN ([A-Z]+ )?PRIVATE KEY-----)'
$hits = @(git -C $root grep -I -l -i -E -e $blocked $Ref -- . ':!Source/Release/Test-PublicRelease.ps1')
if ($LASTEXITCODE -gt 1) { throw 'Public text scan failed.' }
if ($hits.Count) { throw "Possible local paths or credentials in: $($hits -join ', ')" }

if ($PortableZip) {
    $expectedZipFiles = @(
        'LICENSE', 'THIRD-PARTY-NOTICES.md',
        'Notices/netcore-license.txt', 'Notices/netcore-third-party.txt', 'Notices/windowsdesktop-license.txt',
        'Portable/tka-DiskMap.exe', 'Portable/tka-DiskMap.json'
    )
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $PortableZip).Path)
    try {
        $zipPaths = @($zip.Entries | ForEach-Object FullName)
        if (($zipPaths.Count -ne $expectedZipFiles.Count) -or
            (Compare-Object $expectedZipFiles $zipPaths -CaseSensitive)) {
            throw 'Unexpected public ZIP contents.'
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry('Portable/tka-DiskMap.json').Open())
        try {
            $config = $reader.ReadToEnd() | ConvertFrom-Json
        } finally {
            $reader.Dispose()
        }
        $defaults = Get-Content -LiteralPath (Join-Path $root 'Source/tka-DiskMap.default.json') -Raw | ConvertFrom-Json
        if (($config | ConvertTo-Json -Compress) -cne ($defaults | ConvertTo-Json -Compress) -or
            $config.Favorites.Count -or $config.StartupFolder -or $config.ScanOnStartup -or $config.CacheLastScan) {
            throw 'The portable ZIP must ship with empty default settings.'
        }
    } finally {
        $zip.Dispose()
    }
}
Write-Output "Public release inventory verified ($($paths.Count) source files)."
