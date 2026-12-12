using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace Scanner.Design;

public sealed class AppLogo : FrameworkElement
{
    private static readonly IReadOnlyDictionary<string,(Geometry Shape,Brush Brush)[]> Shapes =
        new Dictionary<string,(Geometry,Brush)[]>
        {
            ["classic"] = Load("classic"),
            ["quiet"] = Load("quiet")
        };

    private static (Geometry,Brush)[] Load(string variant)
    {
        var uri = new Uri($"pack://application:,,,/Assets/AppLogo-{variant}.svg");
        using var stream = Application.GetResourceStream(uri)!.Stream;
        return XDocument.Load(stream).Root!.Elements().Where(e => e.Name.LocalName == "path")
            .Select(e =>
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)e.Attribute("fill")!));
                brush.Freeze();
                var shape = Geometry.Parse((string)e.Attribute("d")!);
                shape.Freeze();
                return (shape,(Brush)brush);
            }).ToArray();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double preferred = InterfaceDensity.Space(44);
        return new Size(Math.Min(availableSize.Width,preferred),Math.Min(availableSize.Height,preferred));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth, ActualHeight)/256;
        dc.PushTransform(new TranslateTransform((ActualWidth-256*scale)/2,(ActualHeight-256*scale)/2));
        dc.PushTransform(new ScaleTransform(scale,scale));
        foreach (var (shape,brush) in Shapes[CarbonTheme.Variant])
            dc.DrawGeometry(brush,null,shape);
        dc.Pop();dc.Pop();
    }
}
