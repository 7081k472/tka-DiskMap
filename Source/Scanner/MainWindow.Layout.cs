using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;

namespace Scanner;

public partial class MainWindow
{
    private const double DefaultWindowWidth = 1092;
    private const double DefaultWindowHeight = 644;
    private const double DefaultSidebarWidth = 310;
    private const double DefaultDetailsWidth = 286;
    private const double DetailsGap = 12;
    private const double MinPlotWidth = 210;
    private const double MinDetailsWidth = 170;
    private double requestedDetailsWidth = DefaultDetailsWidth;

    private double StartupSidebarWidth { get; set; } = DefaultSidebarWidth;

    private void ApplyStartupLayout()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var monitor = MonitorFromWindow(handle, 2);
        var bounds = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(monitor, ref bounds))
            return;

        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var work = bounds.Work;
        const int inset = 8;
        var availableWidth = Math.Max(1, (work.Right - work.Left - 2 * inset) / dpi.DpiScaleX);
        var availableHeight = Math.Max(1, (work.Bottom - work.Top - 2 * inset) / dpi.DpiScaleY);
        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        Width = Math.Min(DefaultWindowWidth, availableWidth);
        Height = Math.Min(DefaultWindowHeight, availableHeight);
        StartupSidebarWidth = Math.Max(180, DefaultSidebarWidth * Width / DefaultWindowWidth);
        requestedDetailsWidth = DefaultDetailsWidth * Width / DefaultWindowWidth;
        SidebarColumn.Width = new GridLength(StartupSidebarWidth);
        UpdateLayout();
        ArrangeWorkspace(ChartWorkspace.ActualWidth);
        UpdateLayout();

        int windowWidth = (int)Math.Ceiling(Width * dpi.DpiScaleX);
        int windowHeight = (int)Math.Ceiling(Height * dpi.DpiScaleY);
        SetWindowPos(handle, IntPtr.Zero,
            work.Left + (work.Right - work.Left - windowWidth) / 2,
            work.Top + (work.Bottom - work.Top - windowHeight) / 2,
            0, 0, 0x0015); // Move only, preserving z-order and activation.
    }

    private void ArrangeWorkspace(double width)
    {
        if (FolderDetails is null || width <= 0)
            return;

        // A Grid can arrange beyond its slot when its children have minimum widths.
        width = Math.Min(width, DiagramColumn.ActualWidth - DiagramFrame.Padding.Left - DiagramFrame.Padding.Right - DiagramFrame.BorderThickness.Left - DiagramFrame.BorderThickness.Right);
        bool stacked = width < MinPlotWidth + DetailsGap + MinDetailsWidth;
        PlotColumn.MinWidth = stacked ? 0 : MinPlotWidth;
        DetailsColumn.MinWidth = stacked ? 0 : MinDetailsWidth;
        DetailsDividerColumn.Width = new GridLength(stacked ? 0 : DetailsGap);
        DetailsSplitter.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        DetailsColumn.Width = new GridLength(stacked ? 0 :
            Math.Clamp(requestedDetailsWidth, MinDetailsWidth, width - DetailsGap - MinPlotWidth));
        DetailsRow.Height = stacked ? new GridLength(.85, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(FolderDetails, stacked ? 0 : 2);
        Grid.SetRow(FolderDetails, stacked ? 1 : 0);
        UpdateFooterLayout();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }

    private bool StartupBoundsFitMonitor()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var bounds = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(handle, 2), ref bounds)
            && GetWindowRect(handle, out var rect)
            && rect.Left >= bounds.Work.Left && rect.Top >= bounds.Work.Top
            && rect.Right <= bounds.Work.Right && rect.Bottom <= bounds.Work.Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}

