param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$SourceRoot)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class DiskMapIconCheck
{
    private delegate bool EnumNames(IntPtr module, IntPtr kind, IntPtr name, IntPtr parameter);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern bool EnumResourceNames(IntPtr module,IntPtr kind,EnumNames callback,IntPtr parameter);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
    [DllImport("kernel32.dll")] private static extern uint SizeofResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file,int index,IntPtr[] large,IntPtr[] small,uint count);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);

    public static void Check(string path,byte[] primary,byte[] alternate)
    {
        var module=LoadLibraryEx(path,IntPtr.Zero,2|32);
        if(module==IntPtr.Zero) throw new InvalidOperationException("Cannot read the portable EXE's resources.");
        byte[] Read(int type,int id)
        {
            var handle=FindResource(module,(IntPtr)id,(IntPtr)type);
            if(handle==IntPtr.Zero) throw new InvalidOperationException($"Missing resource {type}/{id}.");
            var bytes=new byte[SizeofResource(module,handle)];
            Marshal.Copy(LockResource(LoadResource(module,handle)),bytes,0,bytes.Length);
            return bytes;
        }
        try
        {
            var ids=new List<int>();
            EnumResourceNames(module,(IntPtr)14,(m,t,n,p)=>{ ids.Add(n.ToInt32());return true;},IntPtr.Zero);
            if(ids.Count!=2||ids[0]>=ids[1]||ids[1]!=32513)throw new InvalidOperationException("Expected two consecutive Windows icon choices (A then B).");
            foreach(var pair in new[]{(ids[0],primary),(ids[1],alternate)})
            {
                var group=Read(14,pair.Item1);
                var count=BitConverter.ToUInt16(group,4);
                if(count!=9||count!=BitConverter.ToUInt16(pair.Item2,4))throw new InvalidOperationException("Missing icon sizes.");
                for(int i=0;i<count;i++)
                {
                    int entry=6+i*16;
                    var frame=Read(3,BitConverter.ToUInt16(group,6+i*14+12));
                    int start=BitConverter.ToInt32(pair.Item2,entry+12), length=BitConverter.ToInt32(pair.Item2,entry+8);
                    if(frame.Length!=length||!new ReadOnlySpan<byte>(pair.Item2,start,length).SequenceEqual(frame))
                        throw new InvalidOperationException($"Mismatched icon choice {pair.Item1}, image {i}.");
                }
            }
        }
        finally {FreeLibrary(module);}
        for(int index=0;index<2;index++)
        {
            var large=new IntPtr[1];
            try {
                if(ExtractIconEx(path,index,large,null,1)!=1||large[0]==IntPtr.Zero)throw new InvalidOperationException($"Windows cannot extract icon {index}.");
            } finally { if(large[0]!=IntPtr.Zero)DestroyIcon(large[0]); }
        }
    }
}
"@
$assets=Join-Path $SourceRoot 'Scanner/Assets'
[DiskMapIconCheck]::Check((Resolve-Path -LiteralPath $Path).Path,[IO.File]::ReadAllBytes((Join-Path $assets 'classic.ico')),[IO.File]::ReadAllBytes((Join-Path $assets 'quiet.ico')))
Write-Output 'Windows resource and shell check passed: A (index 0), B (index 1), nine sizes each.'
