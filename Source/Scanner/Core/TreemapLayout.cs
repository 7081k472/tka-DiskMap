namespace Scanner.Core;

public readonly record struct MapRect(double X, double Y, double Width, double Height)
{
    public double Area => Width * Height;
    public bool Contains(double x,double y) => x>=X&&x<X+Width&&y>=Y&&y<Y+Height;
}
public sealed record MapTile(ScanNode Node, MapRect Bounds, int Depth, int ColorIndex, bool Remainder=false, long RemainderBytes=0);

// Balanced binary treemap: bounded recursion for the spatial split, iterative folder traversal.
public static class TreemapLayout
{
    public static List<MapTile> Build(ScanNode root,SizeMetric metric,int levels,string sort,double width,double height,int budget=6000,double headerHeight=20)
    {
        var output=new List<MapTile>();
        if(width<=0||height<=0||root.Bytes(metric)<=0)return output;
        var pending=new Stack<(ScanNode Node,MapRect Bounds,int Depth,int Color)>();
        pending.Push((root,new(0,0,width,height),0,-1));
        while(pending.TryPop(out var item)&&output.Count<budget)
        {
            if(item.Depth>=levels||item.Node.Collapsed)continue;
            var folders=item.Node.Children.Where(n=>n.IsDirectory);
            var sorted=(sort=="Name"?folders.OrderBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase):folders.OrderByDescending(n=>n.Bytes(metric)).ThenBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase)).ToList();
            if(sorted.Count==0&&item.Depth>0)continue;
            var entries=sorted.Select((n,i)=>(Node:n,Bytes:n.Bytes(metric),Color:item.Color<0?i%ChartColors.Count:item.Color,IsRemainder:false)).Where(e=>e.Bytes>0).ToList();
            long direct=item.Node.Children.Where(n=>!n.IsDirectory).Aggregate(0L,(sum,n)=>ScanNode.Add(sum,n.Bytes(metric)));
            if(direct>0)entries.Add((item.Node,direct,-1,true));
            if(entries.Count==0)continue;
            var placed=new List<MapTile>();
            void Split(int first,int count,MapRect bounds)
            {
                if(count==1){var e=entries[first];placed.Add(new(e.Node,bounds,item.Depth+1,e.Color,e.IsRemainder,e.IsRemainder?e.Bytes:0));return;}
                double total=0;for(int i=first;i<first+count;i++)total+=entries[i].Bytes;
                double before=0;int cut=first+1;
                for(int i=first;i<first+count-1;i++){before+=entries[i].Bytes;cut=i+1;if(before>=total/2)break;}
                double share=before/total;
                if(bounds.Width>=bounds.Height){double w=bounds.Width*share;Split(first,cut-first,bounds with{Width=w});Split(cut,first+count-cut,new(bounds.X+w,bounds.Y,bounds.Width-w,bounds.Height));}
                else{double h=bounds.Height*share;Split(first,cut-first,bounds with{Height=h});Split(cut,first+count-cut,new(bounds.X,bounds.Y+h,bounds.Width,bounds.Height-h));}
            }
            Split(0,entries.Count,item.Bounds);
            foreach(var tile in placed)
            {
                if(output.Count>=budget)break;
                output.Add(tile);
                if(!tile.Remainder&&tile.Bounds.Width>28&&tile.Bounds.Height>headerHeight+25)
                {
                    var b=tile.Bounds;
                    pending.Push((tile.Node,new(b.X+2,b.Y+headerHeight,Math.Max(0,b.Width-4),Math.Max(0,b.Height-headerHeight-2)),tile.Depth,tile.ColorIndex));
                }
            }
        }
        return output;
    }
    public static MapTile? Hit(IReadOnlyList<MapTile> tiles,double x,double y)
    {for(int i=tiles.Count-1;i>=0;i--)if(tiles[i].Bounds.Contains(x,y))return tiles[i];return null;}
}
