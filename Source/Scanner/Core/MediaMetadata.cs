using System.Globalization;
using System.Runtime.InteropServices;

namespace Scanner.Core;

// Read-only Windows property handlers. No codecs, helper EXEs or tag libraries are shipped.
public static class MediaMetadata
{
    private static readonly (string Column,string Property,decimal Divisor)[] Definitions=
    [
        ("MediaDurationSeconds","System.Media.Duration",10000000),
        ("VideoWidthPixels","System.Video.FrameWidth",1),("VideoHeightPixels","System.Video.FrameHeight",1),
        ("VideoFrameRateFps","System.Video.FrameRate",1000),("VideoBitrateBitsPerSecond","System.Video.EncodingBitrate",1),
        ("AudioBitrateBitsPerSecond","System.Audio.EncodingBitrate",1),("AudioSampleRateHz","System.Audio.SampleRate",1),("AudioChannels","System.Audio.ChannelCount",1),
        ("MediaTitle","System.Title",1),("MediaArtist","System.Music.Artist",1),("MediaAlbum","System.Music.AlbumTitle",1),("MediaYear","System.Media.Year",1)
    ];
    public static IReadOnlyList<string> Columns {get;}=Array.AsReadOnly(Definitions.Select(d=>d.Column).ToArray());
    private static readonly HashSet<string> Extensions=new(StringComparer.OrdinalIgnoreCase){".wav",".mp3",".mp4",".m4a",".m4v",".mkv",".mov",".avi",".wmv",".wma",".flac",".ogg",".oga",".opus",".aac",".aiff",".aif",".webm",".mpeg",".mpg",".ts",".m2ts",".3gp",".vob"};
    public static bool IsCandidate(string path)=>Extensions.Contains(Path.GetExtension(path));
    public static string[] Read(string path,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();var output=new string[Definitions.Length];Array.Fill(output,"");if(!IsCandidate(path))return output;
        int initialized=CoInitializeEx(IntPtr.Zero,0);IPropertyStore? store=null;
        try
        {
            if(initialized<0&&initialized!=unchecked((int)0x80010106))Marshal.ThrowExceptionForHR(initialized);
            Guid iid=typeof(IPropertyStore).GUID;
            Marshal.ThrowExceptionForHR(SHGetPropertyStoreFromParsingName(path,IntPtr.Zero,0x40,ref iid,out store));
            for(int i=0;i<Definitions.Length;i++)
            {
                cancel.ThrowIfCancellationRequested();var definition=Definitions[i];
                if(PSGetPropertyKeyFromName(definition.Property,out var key)<0)continue;
                PropVariant value=default;
                try
                {
                    if(store.GetValue(ref key,out value)<0||value.Type is 0 or 1)continue;
                    string text=ValueText(ref value);
                    output[i]=definition.Divisor==1?text:decimal.TryParse(text,NumberStyles.Number,CultureInfo.InvariantCulture,out var number)?(number/definition.Divisor).ToString("0.#######",CultureInfo.InvariantCulture):"";
                }
                finally {PropVariantClear(ref value);}
            }
            if(output.All(string.IsNullOrEmpty))throw new IOException("Media metadata unavailable: no readable Windows property handler or no supported media properties");
            return output;
        }
        catch(COMException ex){throw new IOException("Media metadata unavailable: "+ex.Message,ex);}
        finally {if(store is not null)Marshal.FinalReleaseComObject(store);if(initialized>=0)CoUninitialize();}
    }
    private static string ValueText(ref PropVariant value)
    {
        if(value.Type==21)return value.Number.ToString(CultureInfo.InvariantCulture);
        if(value.Type==19)return ((uint)value.Number).ToString(CultureInfo.InvariantCulture);
        if(value.Type==3)return unchecked((int)value.Number).ToString(CultureInfo.InvariantCulture);
        if(value.Type==0x101f)
        {
            if(value.Count>1024||value.Pointer==IntPtr.Zero)return "";
            var items=new List<string>();for(int i=0;i<(int)value.Count;i++){var text=Marshal.PtrToStringUni(Marshal.ReadIntPtr(value.Pointer,i*IntPtr.Size));if(text is not null)items.Add(text);}return string.Join("; ",items);
        }
        IntPtr result=IntPtr.Zero;
        try{return PropVariantToStringAlloc(ref value,out result)>=0?Marshal.PtrToStringUni(result)??"":"";}
        finally {if(result!=IntPtr.Zero)Marshal.FreeCoTaskMem(result);}
    }
    [StructLayout(LayoutKind.Sequential)]private struct PropertyKey{public Guid Format;public uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)]private struct PropVariant{[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public ulong Number;[FieldOffset(8)]public uint Count;[FieldOffset(16)]public IntPtr Pointer;}
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]private interface IPropertyStore
    {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out PropVariant value);
        [PreserveSig]int SetValue(ref PropertyKey key,ref PropVariant value);
        [PreserveSig]int Commit();
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]private static extern int SHGetPropertyStoreFromParsingName(string path,IntPtr context,uint flags,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore store);
    [DllImport("propsys.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]private static extern int PSGetPropertyKeyFromName(string name,out PropertyKey key);
    [DllImport("propsys.dll",ExactSpelling=true)]private static extern int PropVariantToStringAlloc(ref PropVariant value,out IntPtr text);
    [DllImport("ole32.dll",ExactSpelling=true)]private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("ole32.dll",ExactSpelling=true)]private static extern int CoInitializeEx(IntPtr reserved,uint mode);
    [DllImport("ole32.dll",ExactSpelling=true)]private static extern void CoUninitialize();
}
