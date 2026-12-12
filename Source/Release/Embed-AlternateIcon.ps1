param([Parameter(Mandatory)][string]$HostPath,[Parameter(Mandatory)][string]$IconPath)
$ErrorActionPreference='Stop'

# Add the second group to the unbundled host, before .NET appends its single-file payload.
# The compiler already added the default icon, version information and manifest.
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class DiskMapIconResources
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    public static extern IntPtr BeginUpdateResource(string file, bool deleteExisting);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    public static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[] data, uint length);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    public static extern bool EndUpdateResource(IntPtr update, bool discard);
}
"@
function Stop-ResourceError([string]$action) {
 $code=[Runtime.InteropServices.Marshal]::GetLastWin32Error()
 throw [ComponentModel.Win32Exception]::new($code,$action)
}
$hostFile=(Resolve-Path -LiteralPath $HostPath).Path
$bytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $IconPath).Path)
$count=[BitConverter]::ToUInt16($bytes,4)
if([BitConverter]::ToUInt16($bytes,0) -ne 0 -or [BitConverter]::ToUInt16($bytes,2) -ne 1 -or $count -ne 9){throw 'Unexpected alternate ICO format'}
$update=[DiskMapIconResources]::BeginUpdateResource($hostFile,$false)
if($update -eq [IntPtr]::Zero){Stop-ResourceError 'Cannot open the pre-bundle host resources'}
$commit=$false
try {
 $stream=[IO.MemoryStream]::new()
 $writer=[IO.BinaryWriter]::new($stream)
 try {
  $writer.Write($bytes,0,6)
  for($i=0;$i -lt $count;$i++){
   $entry=6+16*$i
   $length=[BitConverter]::ToInt32($bytes,$entry+8)
   $offset=[BitConverter]::ToInt32($bytes,$entry+12)
   if($length -le 0 -or $offset -lt 6+16*$count -or [long]$offset+$length -gt $bytes.Length){throw 'Invalid ICO image bounds'}
   $frame=[byte[]]::new($length)
   [Array]::Copy($bytes,$offset,$frame,0,$length)
   $id=201+$i
   if(![DiskMapIconResources]::UpdateResource($update,[IntPtr]3,[IntPtr]$id,0,$frame,$length)){Stop-ResourceError 'Cannot add alternate icon image'}
   $writer.Write($bytes,$entry,12)
   $writer.Write([uint16]$id)
  }
  $group=$stream.ToArray()
  if(![DiskMapIconResources]::UpdateResource($update,[IntPtr]14,[IntPtr]32513,0,$group,$group.Length)){Stop-ResourceError 'Cannot add alternate icon group'}
  $commit=$true
 }finally{$writer.Dispose()}
}finally{
 if(![DiskMapIconResources]::EndUpdateResource($update,!$commit) -and $commit){Stop-ResourceError 'Cannot save icon resources'}
}
