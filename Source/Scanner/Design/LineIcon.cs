using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace Scanner.Design;

// Both states use the original 24-unit SVG canvas.
public sealed class LineIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(LineIcon), new FrameworkPropertyMetadata("folder", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(LineIcon), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(LineIcon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["radar"] = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 M12,7 A5,5 0 1 0 12,17 A5,5 0 1 0 12,7 M12,12 L19,5",
        ["treemap"] = "M3,3 L21,3 L21,21 L3,21 Z M12,3 L12,21 M12,12 L21,12",
        ["compare"] = "M4,4 L10,4 L10,20 L4,20 Z M14,8 L20,8 L20,20 L14,20 Z",
        ["collection"] = "M3,6 L21,6 L19,20 L5,20 Z M8,6 L10,2 M16,6 L14,2 M12,10 L12,16 M9,13 L15,13",
        ["back"] = "M19,12 L5,12 M11,6 L5,12 L11,18",
        ["up"] = "M12,19 L12,5 M6,11 L12,5 L18,11",
        ["refresh"] = "M20,7 L20,3 M20,7 L16,7 M20,7 A8,8 0 1 0 20,15",
        ["star"] = "M12,3 L14.8,8.8 L21.2,9.7 L16.6,14.2 L17.7,20.6 L12,17.6 L6.3,20.6 L7.4,14.2 L2.8,9.7 L9.2,8.8 Z",
        ["starplus"] = "M9,3 L11.4,8 L17,8.8 L13,12.7 L13.9,18.3 L9,15.7 L4.1,18.3 L5,12.7 L1,8.8 L6.6,8 Z M19,14.5 L19,22 M15.25,18.25 L22.75,18.25",
        ["plus"] = "M12,5 L12,19 M5,12 L19,12",
        ["folder"] = "M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z",
        ["file"] = "M5,3 L14,3 L19,8 L19,21 L5,21 Z M14,3 L14,8 L19,8",
        ["settings"] = "M9,3 L15,3 L16,6 L19,7 L21,10 L19,12 L21,14 L19,17 L16,18 L15,21 L9,21 L8,18 L5,17 L3,14 L5,12 L3,10 L5,7 L8,6 Z M16,12 A4,4 0 1 0 8,12 A4,4 0 1 0 16,12",
        ["computer"] = "M3,4 L21,4 L21,16 L3,16 Z M12,16 L12,20 M8,20 L16,20",
        ["apps"] = "M4,4 L10,4 L10,10 L4,10 Z M14,4 L20,4 L20,10 L14,10 Z M4,14 L10,14 L10,20 L4,20 Z M14,14 L20,14 L20,20 L14,20 Z",
        ["trash"] = "M4,6 L20,6 M9,6 L9,3 L15,3 L15,6 M6,6 L7,21 L17,21 L18,6 M10,10 L10,17 M14,10 L14,17",
        ["close"] = "M6,6 L18,18 M18,6 L6,18",
        ["chevron"] = "M6,9 L12,15 L18,9",
        ["check"] = "M5,12 L10,17 L19,7"
    };
    private static readonly Dictionary<string,string> PaletteNames = new()
    {
        ["plus"]="add",["chevron"]="chevron-down",["up"]="parent-folder",["refresh"]="refresh",["star"]="star-favorite",
        ["folder"]="folder-open",["computer"]="device-monitor",["apps"]="table",["settings"]="settings",["trash"]="trash-clear",["history"]="history",
        ["search"]="search",["exit"]="power-exit",["copy"]="copy",["addfolder"]="folder-plus",["hide"]="eye",["save"]="save",["stop"]="stop"
    };
    private static readonly Dictionary<string,Geometry> Palette = LoadPalette("Scanner.Assets.FunctionIcons.");
    private static readonly Dictionary<string,Geometry> ActivePalette = LoadPalette("Scanner.Assets.FunctionIcons.filled.");
    private static Dictionary<string,Geometry> LoadPalette(string prefix)
    {
        var result = new Dictionary<string,Geometry>();
        foreach (string resource in typeof(LineIcon).Assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(prefix,StringComparison.Ordinal) || !resource.EndsWith(".svg",StringComparison.Ordinal)) continue;
            string name=resource[prefix.Length..^4];
            if (name.Contains('.')) continue;
            using var stream=typeof(LineIcon).Assembly.GetManifestResourceStream(resource)!;
            var path=XDocument.Load(stream).Root!.Elements().Single();
            var geometry=Geometry.Parse("F0 "+(string)path.Attribute("d")!);
            geometry.Freeze();
            result.Add(name,geometry);
        }
        return result;
    }
    internal static IEnumerable<Geometry> PaletteGeometry => Palette.Values;
    internal static IEnumerable<string> PaletteKinds => Palette.Keys;
    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width,InterfaceDensity.Space(20)),Math.Min(availableSize.Height,InterfaceDensity.Space(20)));
    internal static void DrawPaletteIcon(DrawingContext drawing,string kind,Rect bounds,Brush brush)
    {
        var name=PaletteNames.GetValueOrDefault(kind,kind);
        var geometry=Palette[name];
        var source=geometry.Bounds;
        drawing.PushTransform(new TranslateTransform(bounds.X,bounds.Y));
        drawing.PushTransform(new ScaleTransform(bounds.Width/source.Width,bounds.Height/source.Height));
        drawing.PushTransform(new TranslateTransform(-source.X,-source.Y));
        drawing.DrawGeometry(brush,null,geometry);drawing.Pop();drawing.Pop();drawing.Pop();
    }
    protected override void OnRender(DrawingContext drawing)
    {
        var name = PaletteNames.GetValueOrDefault(Kind, Kind);
        if((IsActive?ActivePalette:Palette).TryGetValue(name,out var geometry))
        {
            double fit=Math.Min(ActualWidth,ActualHeight)/24;
            drawing.PushTransform(new TranslateTransform((ActualWidth-24*fit)/2,(ActualHeight-24*fit)/2));
            drawing.PushTransform(new ScaleTransform(fit,fit));
            drawing.DrawGeometry(Stroke,null,geometry);drawing.Pop();drawing.Pop();return;
        }
        double scale = Math.Min(ActualWidth, ActualHeight) / 24;
        drawing.PushTransform(new TranslateTransform((ActualWidth - scale * 24) / 2, (ActualHeight - scale * 24) / 2));
        drawing.PushTransform(new ScaleTransform(scale, scale));
        var pen = new Pen(Stroke, IsActive ? 2.1 : 1.75) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawing.DrawGeometry(null, pen, Geometry.Parse(Paths.GetValueOrDefault(Kind, Paths["folder"])));
        drawing.Pop(); drawing.Pop();
    }
}
