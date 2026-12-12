namespace Scanner.Core;

public sealed record RingSegment(ScanNode Node, int Depth, double Start, double End, int ColorIndex);
public sealed record RingRemainder(ScanNode Folder,int Depth,double Start,double End,long Bytes);
public sealed record RingModel(List<RingSegment> Segments, int Levels, bool Limited)
{
    public List<RingRemainder> Remainders {get;init;}=[];
}

public static class RingLayout
{
    public static RingModel Build(ScanNode root, SizeMetric metric, int maxLevels, string sortBy, int budget = 6000)
    {
        maxLevels = Math.Clamp(maxLevels, 1, 12);
        var segments = new List<RingSegment>(); long total = root.Bytes(metric);
        var remainders=new List<RingRemainder>();
        if (total <= 0) return new(segments, 1, false);
        var pending = new Stack<(ScanNode Node, int Depth, double Start, double Span, int Color)>();
        pending.Push((root, 0, 0, Math.Tau, -1)); int deepest = 1; bool limited = false;
        while (pending.TryPop(out var item))
        {
            if (item.Depth >= maxLevels || item.Node.Collapsed) continue;
            var folders=item.Node.Children.Where(x=>x.IsDirectory);
            var children = sortBy == "Name"
                ? folders.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                : folders.OrderByDescending(x => x.Bytes(metric)).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            long parentBytes = item.Node.Bytes(metric); if (parentBytes <= 0) continue;
            double position = item.Start; int index = 0;
            foreach (var child in children)
            {
                double span = item.Span * (child.Bytes(metric) / (double)parentBytes);
                int color = item.Color < 0 ? index : item.Color; index++;
                if (span >= 0.0025 && segments.Count < budget)
                {
                    int depth = item.Depth + 1;
                    segments.Add(new(child, depth, position, Math.Min(item.Start + item.Span, position + span), color));
                    deepest = Math.Max(deepest, depth);
                    if (child.IsDirectory && !child.Collapsed) pending.Push((child, depth, position, span, color));
                }
                else if (span >= 0.0025) limited = true;
                position += span;
            }
            long directBytes=item.Node.Children.Where(x=>!x.IsDirectory).Aggregate(0L,(sum,x)=>ScanNode.Add(sum,x.Bytes(metric)));
            if(directBytes>0)
                remainders.Add(new(item.Node,item.Depth+1,position,Math.Min(item.Start+item.Span,position+item.Span*(directBytes/(double)parentBytes)),directBytes));
        }
        return new(ChartColors.Assign(segments), deepest, limited){Remainders=remainders.Where(x=>x.Depth<=deepest).ToList()};
    }

    public static (double Inner, double Outer) Radius(int depth, int levels)
        => (Math.Sqrt(depth / (double)(levels + 1)), Math.Sqrt((depth + 1d) / (levels + 1)));

    public static ScanNode? Hit(RingModel model, ScanNode root, double relativeRadius, double angle)
    {
        if (relativeRadius < 0 || relativeRadius > 1) return null;
        angle %= Math.Tau; if (angle < 0) angle += Math.Tau;
        if (relativeRadius < Math.Sqrt(1d / (model.Levels + 1))) return root;
        for (int i = model.Segments.Count - 1; i >= 0; i--)
        {
            var segment = model.Segments[i]; var radii = Radius(segment.Depth, model.Levels);
            if (relativeRadius >= radii.Inner && relativeRadius <= radii.Outer && angle >= segment.Start && angle < segment.End)
                return segment.Node;
        }
        return HitRemainder(model,relativeRadius,angle)?.Folder;
    }
    public static RingRemainder? HitRemainder(RingModel model,double relativeRadius,double angle)
    {
        if(relativeRadius<0||relativeRadius>1)return null;
        angle=(angle%Math.Tau+Math.Tau)%Math.Tau;
        return model.Remainders.FirstOrDefault(x=>relativeRadius>=Radius(x.Depth,model.Levels).Inner&&angle>=x.Start&&angle<x.End);
    }
}
