namespace Scanner.Core;

public sealed record SearchOptions(string Query,long MinimumBytes=0,string Extension="")
{
    public bool Matches(ScanNode n,SizeMetric metric)=>n.Bytes(metric)>=MinimumBytes&&(string.IsNullOrWhiteSpace(Query)||Query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).All(term=>term.StartsWith("*.",StringComparison.Ordinal)?!n.IsDirectory&&n.Name.EndsWith(term[1..],StringComparison.OrdinalIgnoreCase):n.FullPath.Contains(term,StringComparison.CurrentCultureIgnoreCase)))&&(string.IsNullOrWhiteSpace(Extension)||!n.IsDirectory&&string.Equals(Path.GetExtension(n.Name),"."+Extension.Trim().TrimStart('.'),StringComparison.OrdinalIgnoreCase));
    public static bool TryMinimumMegabytes(string text,System.Globalization.CultureInfo culture,out long bytes)
    {
        bytes=0;if(string.IsNullOrWhiteSpace(text))return true;
        if(!decimal.TryParse(text,System.Globalization.NumberStyles.AllowDecimalPoint|System.Globalization.NumberStyles.AllowLeadingWhite|System.Globalization.NumberStyles.AllowTrailingWhite,culture,out var mb)||mb<0)return false;
        bytes=mb>=long.MaxValue/1000000m?long.MaxValue:(long)(mb*1000000m);return true;
    }
    public bool Active=>!string.IsNullOrWhiteSpace(Query)||MinimumBytes>0||!string.IsNullOrWhiteSpace(Extension);
    public List<ScanNode> Find(ScanNode root,SizeMetric metric)=>root.Descendants().Where(n=>n!=root&&Matches(n,metric)).OrderByDescending(n=>n.Bytes(metric)).ThenBy(n=>n.FullPath,StringComparer.CurrentCultureIgnoreCase).ToList();
}
