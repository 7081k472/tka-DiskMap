using System.Windows.Media;
using Scanner.Design;

namespace Scanner;

public partial class MainWindow
{
    private static void CheckDesignContrast()
    {
        Color ColorFor(string key) => CarbonTheme.Brush(key).Color;
        void Require(string foreground, Color background, double minimum)
        {
            double ratio = CarbonTheme.Contrast(ColorFor(foreground), background);
            if (ratio < minimum)
                throw new InvalidOperationException($"Design contrast {foreground}: {ratio:F2} < {minimum} ({CarbonTheme.Variant}, dark={CarbonTheme.IsDark})");
        }
        foreach (var surface in new[]{"BackgroundBrush","SurfaceBrush","SurfaceAltBrush","ActiveBrush"})
        {
            Require("TextBrush",ColorFor(surface),4.5);
            Require("MutedBrush",ColorFor(surface),4.5);
            Require("AccentTextBrush",ColorFor(surface),4.5);
            Require("AccentBrush",ColorFor(surface),3);
            Require("MutedBrush",CarbonTheme.Composite(ColorFor("ToolGroupBrush"),ColorFor(surface)),3);
        }
        Require("OnBrandBrush",ColorFor("BrandBrush"),4.5);
        Require("OnBrandBrush",ColorFor("BrandHoverBrush"),4.5);
        Require("AccentTextBrush",ColorFor("AccentSoftBrush"),4.5);
        Require("OnAccentBrush",ColorFor("AccentBrush"),4.5);
        Require("ControlBorderBrush",ColorFor("SurfaceAltBrush"),3);
        var logoPrimary = CarbonTheme.LogoColor("primary");
        var logoAccent = CarbonTheme.LogoColor("accent");
        if (logoPrimary != ColorFor("BrandBrush") || CarbonTheme.LogoBackgrounds.Any(background =>
            CarbonTheme.Contrast(logoPrimary,background) < 3 || CarbonTheme.Contrast(logoAccent,background) < 3))
            throw new InvalidOperationException("Logo and primary action color contract failed");
        var header=CarbonTheme.Composite(ColorFor("HeaderGroupBrush"),ColorFor("HeaderBrush"));
        Require("HeaderInkBrush",header,4.5);
        Require("HeaderInkBrush",CarbonTheme.Composite(ColorFor("HeaderHoverBrush"),header),4.5);
        Require("HeaderInkBrush",CarbonTheme.Composite(ColorFor("HeaderPressedBrush"),header),4.5);
    }
}
