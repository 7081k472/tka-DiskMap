using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Scanner.Core;

namespace Scanner.Services;

public sealed class WindowsAllocationProvider(bool exact = true) : IAllocationProvider
{
    private readonly Dictionary<string, long> clusters = new(StringComparer.OrdinalIgnoreCase);
    public (long Bytes, bool Estimated) Read(string path, long logicalBytes) => Read(path, logicalBytes, FileAttributes.Normal);
    public (long Bytes, bool Estimated) Read(string path, long logicalBytes, FileAttributes attributes)
    {
        if (exact || (attributes & (FileAttributes.Compressed | FileAttributes.SparseFile | FileAttributes.ReparsePoint)) != 0)
        {
        // Metadata-only handle. No file contents are read and cloud placeholders are not recalled.
        using var handle = WindowsNative.CreateFileW(WindowsNative.LongPath(path), 0, 7, IntPtr.Zero, 3, 0x00300000, IntPtr.Zero);
        if (!handle.IsInvalid && WindowsNative.GetFileInformationByHandleEx(handle, 1, out var info, (uint)Marshal.SizeOf<WindowsNative.FileStandardInfo>()))
            return (info.AllocationSize, false);
        }
        var root = Path.GetPathRoot(path) ?? path;
        if (!clusters.TryGetValue(root, out var cluster))
        {
            cluster = WindowsNative.GetDiskFreeSpaceW(root, out var sectors, out var bytes, out _, out _)
                ? (long)sectors * bytes : 4096;
            clusters[root] = Math.Max(1, cluster);
        }
        return (logicalBytes == 0 ? 0 : ScanNode.Add(logicalBytes, cluster - 1) / cluster * cluster, true);
    }
}

public static class WindowsNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct FileStandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass, out FileStandardInfo info, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetDiskFreeSpaceW(string root, out uint sectors, out uint bytes, out uint free, out uint total);
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHEmptyRecycleBinW(IntPtr window, string? root, uint flags);
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

    public static string LongPath(string path) => path.StartsWith("\\\\?\\", StringComparison.Ordinal) ? path :
        path.StartsWith("\\\\", StringComparison.Ordinal) ? "\\\\?\\UNC\\" + path[2..] : "\\\\?\\" + path;
}
