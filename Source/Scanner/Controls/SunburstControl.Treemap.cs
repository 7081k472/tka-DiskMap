using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Scanner.Core;
using Scanner.Design;

namespace Scanner.Controls;

public sealed partial class SunburstControl
{
    private List<MapTile> tiles=[];
    internal bool IsTreemap {get;private set;}
    internal IReadOnlyList<MapTile> Tiles=>tiles;
    private HashSet<ScanNode>? searchMatches;
    internal void SetSearchMatches(IEnumerable<ScanNode>? matches)
    {
        searchMatches=matches is null?null:new(matches);
        if(searchMatches is not null)foreach(var node in searchMatches.ToArray())for(var p=node.Parent;p is not null;p=p.Parent)searchMatches.Add(p);
        InvalidateVisual();
    }
    private bool IsSearchMatch(ScanNode node)=>searchMatches is null||searchMatches.Contains(node);
    internal void SetTreemap(bool value){IsTreemap=value;ClearHover();InvalidateVisual();}
    private void RenderTreemap(DrawingContext dc)
    {
        if(root is null){Text(dc,Texts.T("Wähle einen Ordner oder ein Laufwerk"),14,Brush("MutedBrush"),ActualHeight/2,ActualWidth);return;}
        tiles=TreemapLayout.Build(root,metric,levels,sortBy,ActualWidth,ActualHeight,headerHeight:Math.Max(InterfaceDensity.Space(20),TextScaling.Size(12)*1.5+InterfaceDensity.Space(4)));
        var top=(sortBy=="Name"?root.Children.Where(n=>n.IsDirectory).OrderBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase):root.Children.Where(n=>n.IsDirectory).OrderByDescending(n=>n.Bytes(metric)).ThenBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase)).ToList();
        colorIndices.Clear();for(int i=0;i<top.Count;i++)foreach(var n in top[i].Descendants())if(n.IsDirectory)colorIndices[n]=i%ChartColors.Count;
        foreach(var tile in tiles)
        {
            var b=tile.Bounds;var rect=new Rect(b.X,b.Y,b.Width,b.Height);
            dc.PushOpacity(IsSearchMatch(tile.Node)?1:.18);
            var fill=tile.Remainder?NeutralFill:Brush(Palette[tile.ColorIndex%Palette.Length]);
            dc.DrawRectangle(fill,new Pen(Brush("SurfaceBrush"),1),rect);
            if(b.Width>54&&b.Height>TextScaling.Size(12)+8)
            {
                string label=tile.Remainder?Texts.F("Dateien direkt im Ordner: {0}",SizeText.Format(tile.RemainderBytes)):tile.Node.Name+" · "+SizeText.Format(tile.Node.Bytes(metric));
                Color c=fill is SolidColorBrush solid?solid.Color:Colors.Gray;
                Brush textBrush=.2126*c.R+.7152*c.G+.0722*c.B>145?Brushes.Black:Brushes.White;
                if(tile.Remainder)textBrush=Brush("TextBrush");
                var text=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(CarbonTheme.UiFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),TextScaling.Size(12),textBrush,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=Math.Max(1,b.Width-8),MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
                dc.PushClip(new RectangleGeometry(rect));dc.DrawText(text,new(b.X+4,b.Y+3));dc.Pop();
            }
            dc.Pop();
        }
        var highlighted=hovered??linkedHighlight??SelectedNode;
        foreach(var tile in tiles.Where(t=>t.Node==highlighted))
        {var b=tile.Bounds;if(b.Width>2&&b.Height>2)dc.DrawRectangle(null,new Pen(Brush("TextBrush"),2),new(b.X+1,b.Y+1,b.Width-2,b.Height-2));}
        if(tiles.Count==0)Text(dc,Texts.T("Keine Belegung in dieser Ansicht"),14,Brush("MutedBrush"),ActualHeight/2,ActualWidth);
    }
    private void HoverTreemap(Point point)
    {
        if(root is null||!IsEnabled)return;
        var tile=TreemapLayout.Hit(tiles,point.X,point.Y);var hit=tile?.Node;
        if(hovered!=hit){hovered=hit;hoveredRemainder=null;Hovered?.Invoke(hit);InvalidateVisual();}
        Cursor=hit is not null&&!tile!.Remainder?Cursors.Hand:Cursors.Arrow;
        if(tile is not null)
        {
            popupPath.Text=tile.Node.FullPath;popupSize.Text=SizeText.Format(tile.Remainder?tile.RemainderBytes:tile.Node.Bytes(metric));
            popupAction.Text=Texts.T("Dateien direkt im Ordner");popupAction.Visibility=tile.Remainder?Visibility.Visible:Visibility.Collapsed;
            double width=Math.Max(160,Math.Min(320,ActualWidth-16));((Border)hoverPopup.Child).MaxWidth=width;
            hoverPopup.HorizontalOffset=Math.Clamp(point.X+16,0,Math.Max(0,ActualWidth-width-8));hoverPopup.VerticalOffset=point.Y+20;
        }
        TextScaling.Apply(hoverPopup.Child);hoverPopup.IsOpen=tile is not null;
    }
    private void ActivateTreemap(Point point,MouseButton button)
    {
        if(!IsEnabled)return;var tile=TreemapLayout.Hit(tiles,point.X,point.Y);if(tile is null)return;
        Focus();SelectedNode=tile.Node;
        if(button==MouseButton.Right)ContextRequested?.Invoke(tile.Node);
        else if(button==MouseButton.Left&&!tile.Remainder)Activated?.Invoke(tile.Node);
    }
}
