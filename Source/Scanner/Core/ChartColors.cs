namespace Scanner.Core;

public static class ChartColors
{
    public const int Count=9;
    // Clockwise: dark/mid/light cool tones, grays, then warm tones.
    // All descendants retain their top-level branch's exact color.
    public static int Family(int index)=>index/3;
    public static List<RingSegment> Assign(IReadOnlyList<RingSegment> segments)
    {
        var colors=new Dictionary<ScanNode,int>();
        foreach(var ring in segments.GroupBy(s=>s.Depth).OrderBy(g=>g.Key))
        {
            var ordered=ring.OrderBy(s=>s.Start).ToArray();
            for(int i=0;i<ordered.Length;i++)
            {
                var segment=ordered[i];int parent=segment.Node.Parent is { } p&&colors.TryGetValue(p,out var color)?color:-1;
                colors[segment.Node]=parent>=0?parent:segment.ColorIndex%Count;
            }
        }
        return segments.Select(s=>s with{ColorIndex=colors[s.Node]}).ToList();
    }
}
