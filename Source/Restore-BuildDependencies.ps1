$ErrorActionPreference='Stop'
$dependency=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'BuildDependencies.json') -Raw|ConvertFrom-Json
$root=Join-Path $PSScriptRoot 'Tools/build-tools';New-Item -ItemType Directory -Path $root -Force|Out-Null
$sdk=Join-Path $root 'dotnet'
if(Test-Path -LiteralPath (Join-Path $sdk 'dotnet.exe')){Write-Output 'Pinned local SDK already present.';return}
$download=Join-Path $root 'dotnet-sdk-download.zip'
Invoke-WebRequest -Uri $dependency.url -OutFile $download
if((Get-FileHash -LiteralPath $download -Algorithm SHA512).Hash -ne $dependency.hash){throw 'SDK SHA-512 mismatch; archive was not extracted.'}
Expand-Archive -LiteralPath $download -DestinationPath $sdk
Remove-Item -LiteralPath $download
Write-Output 'Pinned .NET SDK restored locally. No system installation performed.'
