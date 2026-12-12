namespace Scanner.Core;

public enum SizeMetric { Allocated, Logical }

public sealed class ScanNode
{
    private readonly string? rootPath;
    public string Name { get; }
    public bool IsDirectory { get; }
    public ScanNode? Parent { get; internal set; }
    public List<ScanNode> Children { get; } = [];
    public long LogicalBytes { get; internal set; }
    public long AllocatedBytes { get; internal set; }
    public long FileCount { get; internal set; }
    public long FolderCount { get; internal set; }
    public long EstimatedFileCount { get; internal set; }
    public bool IsReparsePoint { get; internal set; }
    public bool Incomplete { get; internal set; }
    public DateTime? ModifiedUtc { get; internal set; }
    public bool Collapsed { get; set; }
    public bool IsRoot => Parent is null;
    public bool IsScanRoot => rootPath is not null;
    public string Kind => IsReparsePoint ? Scanner.Core.Texts.T("Verknüpfung") : IsDirectory ? Scanner.Core.Texts.T("Ordner") : Scanner.Core.Texts.T("Datei");

    public ScanNode(string name, bool directory, ScanNode? parent = null, string? path = null)
    {
        Name = name; IsDirectory = directory; Parent = parent; rootPath = path;
    }

    public string FullPath
    {
        get
        {
            var parts = new Stack<string>(); var current = this;
            while (current.Parent is not null) { parts.Push(current.Name); current = current.Parent; }
            var result = current.rootPath ?? current.Name;
            while (parts.Count > 0) result = Path.Combine(result, parts.Pop());
            return result;
        }
    }

    public long Bytes(SizeMetric metric) => metric == SizeMetric.Allocated ? AllocatedBytes : LogicalBytes;
    public static long Add(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;
    public IEnumerable<ScanNode> Descendants()
    {
        var stack = new Stack<ScanNode>(); stack.Push(this);
        while (stack.TryPop(out var node)) { yield return node; foreach (var child in node.Children) stack.Push(child); }
    }
}

public sealed record ScanIssue(string Path, string Reason);
public sealed record ScanProgress(long Files, long Folders, long LogicalBytes, string CurrentPath);
public sealed record ScanResult(ScanNode Root, List<ScanIssue> Issues, long SkippedLinks, bool Cancelled, TimeSpan Duration);

public static class SizeText
{
    private static readonly string[] Units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];
    public static string Format(long bytes)
    {
        double value = Math.Max(0, bytes); int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1) { value /= 1024; unit++; }
        return $"{value.ToString(unit == 0 ? "N0" : value >= 100 ? "N0" : "N1")} {Units[unit]}";
    }
}
