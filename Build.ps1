
param([string]$DotnetPath, [string]$PackagesPath, [string]$GitHubRepository, [switch]$Package)
$ErrorActionPreference='Stop'
if($GitHubRepository -and ($GitHubRepository -notmatch '\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z' -or $GitHubRepository.EndsWith('.git',[StringComparison]::OrdinalIgnoreCase))){
 throw 'GitHubRepository must be a GitHub owner/repository name.'
}
$source=Join-Path $PSScriptRoot 'Source'
$version=Get-Content -LiteralPath (Join-Path $source 'release-info.json') -Raw | ConvertFrom-Json
$expected=(Get-Content -LiteralPath (Join-Path $source 'global.json') -Raw | ConvertFrom-Json).sdk.version
if(!$DotnetPath){
 & (Join-Path $source 'Restore-BuildDependencies.ps1')
 $DotnetPath=Join-Path $source 'Tools/build-tools/dotnet/dotnet.exe'
}
$repoProperty=@()
if($GitHubRepository){$repoProperty+=("-p:GitHubRepository="+$GitHubRepository)}
$DotnetPath=(Resolve-Path -LiteralPath $DotnetPath).Path
if($PackagesPath){$env:NUGET_PACKAGES=(Resolve-Path -LiteralPath $PackagesPath).Path}
if((& $DotnetPath --version) -ne $expected){throw "The pinned .NET SDK $expected is required."}
$artifacts=Join-Path $PSScriptRoot 'artifacts'
$out=Join-Path $artifacts ("v"+$version.Version)
if(Test-Path -LiteralPath $out){throw "Build output already exists: $out"}
$stage=Join-Path $artifacts ('.stage-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $stage | Out-Null
& (Join-Path $source 'Release/Export-Icons.ps1') -SourceRoot $source
& $DotnetPath publish (Join-Path $source 'Scanner/Scanner.csproj') -c Release -r win-x64 --self-contained true -o $stage "-p:BuildTimestamp=$($version.BuildTime)" @repoProperty "-p:RestoreConfigFile=$(Join-Path $source 'NuGet.Config')" --nologo
if($LASTEXITCODE -ne 0){throw 'Publish failed'}
& (Join-Path $source 'Release/Test-ExeIcons.ps1') -Path (Join-Path $stage 'tka-DiskMap.exe') -SourceRoot $source
Copy-Item -LiteralPath (Join-Path $source 'tka-DiskMap.default.json') -Destination (Join-Path $stage 'tka-DiskMap.json')
[IO.Directory]::Move($stage,$out)
Write-Output "Portable build created at $out"


if($Package){
 $stampDate=[datetime]::ParseExact($version.BuildTime.Substring(0,16),'yyyy-MM-dd HH:mm',[Globalization.CultureInfo]::InvariantCulture)
 $zone=$version.BuildTime.Substring(17)
 if($zone -notin 'CET','CEST'){throw 'Invalid release time zone'}
 $stamp=$stampDate.ToString('yyyyMMdd-HHmm',[Globalization.CultureInfo]::InvariantCulture)+'-'+$zone
 $file="tka-DiskMap-v$($version.Version)-$stamp-win-x64.zip"
 $archive=Join-Path $artifacts $file
 if((Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath "$archive.sha256")){throw 'Release package already exists'}
 $packageDirectory=Join-Path $artifacts ('.package-'+[guid]::NewGuid().ToString('N'))
 New-Item -ItemType Directory -Force "$packageDirectory/Portable","$packageDirectory/Notices"|Out-Null
 try {
  Copy-Item -LiteralPath "$out/tka-DiskMap.exe","$out/tka-DiskMap.json" -Destination "$packageDirectory/Portable"
  Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $packageDirectory
  $notice=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.md')).Replace('](Source/Scanner/Notices)','](Notices/)')
  [IO.File]::WriteAllText("$packageDirectory/THIRD-PARTY-NOTICES.md",$notice)
  Get-ChildItem -LiteralPath "$source/Scanner/Notices" -File -Filter '*.txt' | Copy-Item -Destination "$packageDirectory/Notices"
  [IO.Compression.ZipFile]::CreateFromDirectory($packageDirectory,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
 }finally{
  # Only remove files created by this invocation, in the checked artifacts directory.
  $resolved=(Resolve-Path -LiteralPath $packageDirectory).Path
  $expected=(Resolve-Path -LiteralPath $artifacts).Path+[IO.Path]::DirectorySeparatorChar
  if(!$resolved.StartsWith($expected,[StringComparison]::OrdinalIgnoreCase) -or
      (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unsafe packaging directory'}
  Remove-Item -LiteralPath $resolved -Recurse -Force
 }
 $digest=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
 $writer=[IO.StreamWriter]::new([IO.File]::Open("$archive.sha256",[IO.FileMode]::CreateNew))
 try{$writer.WriteLine("$digest  $file")}finally{$writer.Dispose()}
 Write-Output "Release ZIP created at $archive"
}

