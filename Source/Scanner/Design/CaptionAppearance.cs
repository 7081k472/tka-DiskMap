using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Scanner.Design;

internal static class CaptionAppearance
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Options { public uint Flags; public uint Mask; }

    [DllImport("uxtheme.dll")]
    private static extern int SetWindowThemeAttribute(IntPtr window,int attribute,ref Options options,uint size);

    internal static void HideIcon(IntPtr handle)
    {
        // Hide the glyph and its non-client slot while leaving the Window.Icon for the taskbar.
        const uint noDrawIcon = 0x2;
        const uint noSysMenu = 0x4;
        var options = new Options { Flags=noDrawIcon|noSysMenu,Mask=noDrawIcon|noSysMenu };
        try { SetWindowThemeAttribute(handle,1,ref options,(uint)Marshal.SizeOf<Options>()); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }
}
