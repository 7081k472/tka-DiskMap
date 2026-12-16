using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Scanner.Core;
using Scanner.Design;

namespace Scanner.Controls;

public sealed partial class SunburstControl : FrameworkElement
{
    public static readonly DependencyProperty NeutralFillProperty=DependencyProperty.Register(nameof(NeutralFill),typeof(Brush),typeof(SunburstControl),new FrameworkPropertyMetadata(Brushes.LightGray,FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush NeutralFill {get=>(Brush)GetValue(NeutralFillProperty);set=>SetValue(NeutralFillProperty,value);}
    private ScanNode? root;
    private RingModel model = new([], 1, false);
    private ScanNode? hovered;
    private RingRemainder? hoveredRemainder;
    private ScanNode? linkedHighlight;
    private Dictionary<ScanNode,int> colorIndices=[];
    private Point center;
    private double radius;
    private SizeMetric metric = SizeMetric.Allocated;
    private int levels = 5;
    private string sortBy = "Size";
    private readonly Popup hoverPopup = new() { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative, IsHitTestVisible = false };
    private readonly TextBlock popupPath = new() { FontSize = 13, FontFamily = CarbonTheme.UiFont, FontWeight = FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock popupSize = new() { FontSize = 24, FontFamily = CarbonTheme.UiFont, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock popupAction = new() {FontSize=12,Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
    internal Rect CenterReloadBounds {get;private set;}
    internal const double ReloadOpacity=.055;
    internal double InnerRadius => radius/Math.Sqrt(model.Levels+1);
    internal Point PlotCenter => center;
    internal double OuterRadius=>radius;
    internal FrameworkElement HoverPopupContent => (FrameworkElement)hoverPopup.Child;
    internal ScanNode? HoveredNode => hovered;
    internal bool HoverPopupOpen => hoverPopup.IsOpen;
    public event Action<ScanNode?>? Hovered;
    public event Action<ScanNode>? Activated;
    public event Action<ScanNode>? ContextRequested;
    public event Action? CenterActivated;
    public ScanNode? SelectedNode { get; set; }
    public bool Limited => model.Limited;
    private static readonly string[] Palette = Enumerable.Range(1,ChartColors.Count).Select(i=>"Chart"+i+"Brush").ToArray();
    internal ScanNode? LinkedHighlightedNode=>linkedHighlight;
    internal string ColorKey(ScanNode node)=>!node.Collapsed&&colorIndices.TryGetValue(node,out var index)?Palette[index]:"MutedBrush";
    internal void HighlightLinked(ScanNode? node){linkedHighlight=node;InvalidateVisual();}

    public SunburstControl()
    {
        Focusable = true; ClipToBounds = true;
        var content = new StackPanel(); content.Children.Add(popupPath); content.Children.Add(popupSize);content.Children.Add(popupAction);
        var frame = new Border { Child = content, Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), MaxWidth = 460 };
        frame.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        popupPath.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        popupSize.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        popupAction.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
        TextScaling.Apply(frame);hoverPopup.Child = frame; hoverPopup.PlacementTarget = this;
        Unloaded += (_, _) => hoverPopup.IsOpen = false;
        IsEnabledChanged += (_, _) => { if (!IsEnabled) ClearHover(); };
    }
    public void SetData(ScanNode? node, SizeMetric mode, int maxLevels, string sort)
    {
        root = node; metric = mode; levels = maxLevels; sortBy = sort;
        ClearHover(); model = node is null ? new([],1,false) : RingLayout.Build(node,mode,maxLevels,sort);
        colorIndices=model.Segments.ToDictionary(s=>s.Node,s=>s.ColorIndex);linkedHighlight=null;
        InvalidateVisual();
    }
    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brush("SurfaceBrush"), null, new Rect(RenderSize));
        center = new(ActualWidth / 2, ActualHeight / 2);
        radius = Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - InterfaceDensity.Space(5));
        if (IsTreemap) { RenderTreemap(dc); return; }
        if (radius < 20) return;
        if (root is null)
        {
            DrawEmpty(dc); return;
        }
        dc.DrawEllipse(NeutralFill, null, center, radius, radius);
        foreach(var rest in model.Remainders)
            dc.DrawGeometry(NeutralFill,new Pen(Brush("BorderBrush"),1),Sector(center,RingLayout.Radius(rest.Depth,model.Levels).Inner*radius,radius,rest.Start,rest.End));
        foreach (var segment in model.Segments.OrderByDescending(x => x.Depth))
        {
            var bounds = RingLayout.Radius(segment.Depth, model.Levels);
            Brush fill = segment.Node.Collapsed ? Brush("MutedBrush") : Brush(Palette[segment.ColorIndex % Palette.Length]);
            var geometry = Sector(center, bounds.Inner*radius, bounds.Outer*radius, segment.Start, segment.End);
            var pen = new Pen(Brush("SurfaceBrush"), 1.0);
            dc.PushOpacity(IsSearchMatch(segment.Node)?1:.18);
            dc.DrawGeometry(fill, pen, geometry);dc.Pop();
        }
        double inner = radius / Math.Sqrt(model.Levels+1);
        dc.DrawEllipse(Brush("SurfaceBrush"), new Pen(Brush("BorderBrush"),1), center, inner-1, inner-1);
        double size=inner*1.6;
        CenterReloadBounds=new Rect(center.X-size/2,center.Y-size/2,size,size);
        dc.PushClip(new EllipseGeometry(center,inner-1,inner-1));dc.PushOpacity(ReloadOpacity);
        LineIcon.DrawPaletteIcon(dc,"refresh",CenterReloadBounds,Brush("TextBrush"));
        dc.Pop();dc.Pop();
        dc.PushClip(new EllipseGeometry(center,inner-2,inner-2));
        DrawCenterPath(dc, string.IsNullOrEmpty(root.FullPath) ? Scanner.Core.Texts.T("Dieser PC") : App.DisplayPath(root.FullPath), inner);
        Text(dc, SizeText.Format(root.Bytes(metric)), 24, Brush("TextBrush"), center.Y, inner*1.9, FontWeights.SemiBold);
        Text(dc, Texts.F("{0:N0} Dateien", root.FileCount), 12, Brush("MutedBrush"), center.Y+TextScaling.Size(24)+InterfaceDensity.Space(8), inner*1.8);
        dc.Pop();
        if (root.Bytes(metric)==0) Text(dc,Scanner.Core.Texts.T("Keine Belegung in dieser Ansicht"),12,Brush("MutedBrush"),center.Y+inner+InterfaceDensity.Space(28),radius*1.8);
        // Draw the highlight last so adjacent rings and the center cannot cover its contour.
        var highlighted = hoveredRemainder is null?hovered ?? linkedHighlight ?? SelectedNode:null;
        foreach (var segment in model.Segments.Where(s => s.Node == highlighted))
        {
            var bounds = RingLayout.Radius(segment.Depth, model.Levels);
            var geometry = Sector(center, bounds.Inner * radius, bounds.Outer * radius, segment.Start, segment.End);
            dc.DrawGeometry(null, new Pen(Brush("TextBrush"), 1.75) { LineJoin = PenLineJoin.Round }, geometry);
        }
        if (highlighted == root) dc.DrawEllipse(null, new Pen(Brush("TextBrush"), 1.75), center, inner - 1, inner - 1);
        if(hoveredRemainder is { } remainder)
            dc.DrawGeometry(null,new Pen(Brush("TextBrush"),1.75),Sector(center,RingLayout.Radius(remainder.Depth,model.Levels).Inner*radius,radius,remainder.Start,remainder.End));
    }

    internal string CurrentPath => root?.FullPath ?? "";
    internal string PopupPath => popupPath.Text;
    internal string PopupSize => popupSize.Text;
    private void DrawCenterPath(DrawingContext dc, string path, double inner)
    {
        double width=Math.Max(1,inner*1.35), gap=InterfaceDensity.Space(8);
        FormattedText Make(double size) => new(path, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(CarbonTheme.UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), TextScaling.Size(size), Brush("MutedBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth = width, TextAlignment = TextAlignment.Center };
        double fontSize = 12; var text = Make(fontSize);
        text.Trimming=TextTrimming.CharacterEllipsis;
        text.MaxTextHeight=Math.Max(TextScaling.Size(fontSize)*1.25,.70*inner-gap);
        dc.DrawText(text, new Point(center.X - width / 2, center.Y - text.Height - gap));
    }

    private void DrawEmpty(DrawingContext dc)
    {
        var colors = new[]{ Brush("SurfaceAltBrush"), Brush("ActiveBrush"), Brush("StrongBorderBrush") };
        for(int i=0;i<3;i++) dc.DrawGeometry(colors[i],new Pen(Brush("SurfaceBrush"),3),Sector(center,radius*.49,radius*.73,i*Math.Tau/3,(i+1)*Math.Tau/3-.03));
        Text(dc,Scanner.Core.Texts.T("Speicher verstehen"),20,Brush("TextBrush"),center.Y-InterfaceDensity.Space(25),radius*1.4,FontWeights.SemiBold);
        Text(dc,Scanner.Core.Texts.T("Wähle einen Ordner oder ein Laufwerk"),13,Brush("MutedBrush"),center.Y+InterfaceDensity.Space(11),radius*1.8);
    }

    private void Text(DrawingContext dc,string value,double size,Brush brush,double y,double width,FontWeight? weight=null)
    {
        var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(CarbonTheme.UiFont,FontStyles.Normal,weight??FontWeights.Normal,FontStretches.Normal),TextScaling.Size(size),brush,VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth=Math.Max(1,width),MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Center };
        dc.DrawText(text,new Point(center.X-width/2,y));
    }
    public static StreamGeometry Sector(Point center,double inner,double outer,double start,double end)
    {
        var geometry=new StreamGeometry();
        Point At(double r,double angle)=>new(center.X+Math.Sin(angle)*r,center.Y-Math.Cos(angle)*r);
        using(var context=geometry.Open())
        {
            context.BeginFigure(At(outer,start),true,true);
            if(end-start>=Math.Tau-1e-6)
            {
                context.ArcTo(At(outer,start+Math.PI),new(outer,outer),0,false,SweepDirection.Clockwise,true,false);
                context.ArcTo(At(outer,start),new(outer,outer),0,false,SweepDirection.Clockwise,true,false);
                context.LineTo(At(inner,start),true,false);
                context.ArcTo(At(inner,start+Math.PI),new(inner,inner),0,false,SweepDirection.Counterclockwise,true,false);
                context.ArcTo(At(inner,start),new(inner,inner),0,false,SweepDirection.Counterclockwise,true,false);
            }
            else
            {
                context.ArcTo(At(outer,end),new(outer,outer),0,end-start>Math.PI,SweepDirection.Clockwise,true,false);
                context.LineTo(At(inner,end),true,false);
                context.ArcTo(At(inner,start),new(inner,inner),0,end-start>Math.PI,SweepDirection.Counterclockwise,true,false);
            }
        }
        geometry.Freeze(); return geometry;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); if(Application.Current is Scanner.App{IsTest:true})return;HoverAt(e.GetPosition(this));
    }
    internal void HoverAt(Point point)
    {
        if(IsTreemap){HoverTreemap(point);return;}
        if(root is null||radius<=0||!IsEnabled)return;
        double dx=point.X-center.X,dy=point.Y-center.Y;
        var hit=RingLayout.Hit(model,root,Math.Sqrt(dx*dx+dy*dy)/radius,Math.Atan2(dx,-dy));
        var remainder=RingLayout.HitRemainder(model,Math.Sqrt(dx*dx+dy*dy)/radius,Math.Atan2(dx,-dy));
        if(hit!=hovered||remainder!=hoveredRemainder)
        {
            hovered=hit;hoveredRemainder=remainder;Cursor=hit?.IsDirectory==true&&(hit!=root||remainder is null)?Cursors.Hand:Cursors.Arrow;
            if(hit is not null)
            {
                popupPath.Text = string.IsNullOrEmpty(hit.FullPath) ? Scanner.Core.Texts.T("Dieser PC") : hit.FullPath;
                popupSize.Text = SizeText.Format(remainder?.Bytes??hit.Bytes(metric));
                popupAction.Text=Texts.T(remainder is null?"Aktuellen Ordner neu scannen (F5)":"Dateien direkt im Ordner");
                popupAction.Visibility=remainder is not null||hit==root&&!hit.IsReparsePoint?Visibility.Visible:Visibility.Collapsed;
            }
            Hovered?.Invoke(hit);InvalidateVisual();
        }
        double popupWidth=Math.Max(160,Math.Min(320,ActualWidth-16)); ((Border)hoverPopup.Child).MaxWidth=popupWidth;
        hoverPopup.HorizontalOffset = Math.Clamp(point.X+16,0,Math.Max(0,ActualWidth-popupWidth-8)); hoverPopup.VerticalOffset = point.Y + 20;
        TextScaling.Apply(hoverPopup.Child);hoverPopup.IsOpen = hit is not null;
    }
    internal void ClearHover(){hovered=null;hoveredRemainder=null;hoverPopup.IsOpen=false;Hovered?.Invoke(null);InvalidateVisual();}
    internal void ActivateAt(Point point,MouseButton button=MouseButton.Left)
    {
        if(IsTreemap){ActivateTreemap(point,button);return;}
        if(!IsEnabled||root is null||radius<=0)return;
        double dx=point.X-center.X,dy=point.Y-center.Y;
        var hit=RingLayout.Hit(model,root,Math.Sqrt(dx*dx+dy*dy)/radius,Math.Atan2(dx,-dy));
        if(hit is null)return;
        if(button==MouseButton.Right)ContextRequested?.Invoke(hit);
        else if(button==MouseButton.Left){Focus();if(hit==root){if(Math.Sqrt(dx*dx+dy*dy)<InnerRadius)CenterActivated?.Invoke();}else Activated?.Invoke(hit);}
    }
    protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);if(Application.Current is not Scanner.App{IsTest:true})ClearHover();}
    protected override void OnMouseUp(MouseButtonEventArgs e){base.OnMouseUp(e);ActivateAt(e.GetPosition(this),e.ChangedButton);}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);if(!IsEnabled||root is null)return;
        if(e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var nodes=(IsTreemap?tiles.Where(t=>!t.Remainder).Select(t=>t.Node):model.Segments.Select(s=>s.Node)).Distinct().Prepend(root).ToArray();
            int index=Array.IndexOf(nodes,SelectedNode??root),step=e.Key is Key.Left or Key.Up?-1:1;
            SelectedNode=nodes[(index+step+nodes.Length)%nodes.Length];hovered=SelectedNode;hoveredRemainder=null;hoverPopup.IsOpen=false;Hovered?.Invoke(SelectedNode);InvalidateVisual();e.Handled=true;
        }
        else if(e.Key is Key.Enter or Key.Space){if(SelectedNode is { } selected&&selected!=root)Activated?.Invoke(selected);else CenterActivated?.Invoke();e.Handled=true;}
        else if(e.Key==Key.F10&&Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){ContextRequested?.Invoke(SelectedNode??root);e.Handled=true;}
    }
}




