namespace Scanner.Core;

public static class ScanTree
{
    public static ScanResult Refresh(ScanResult previous, ScanNode target, ScanResult replacement)
    {
        if (!previous.Root.Descendants().Contains(target)) throw new ArgumentException(Scanner.Core.Texts.T("Ordner gehört nicht zum Scan."));
        if (!string.Equals(target.FullPath, replacement.Root.FullPath, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(Scanner.Core.Texts.T("Scanpfad stimmt nicht überein."));
        if (replacement.Cancelled) return previous;
        string path = Path.TrimEndingDirectorySeparator(target.FullPath);
        string prefix = Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
        bool Inside(string candidate) => string.Equals(Path.TrimEndingDirectorySeparator(candidate), path, StringComparison.OrdinalIgnoreCase)
            || candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        var issues = (target==previous.Root?Enumerable.Empty<ScanIssue>():previous.Issues.Where(i => !Inside(i.Path))).Concat(replacement.Issues).ToList();
        target.Children.Clear(); target.Children.AddRange(replacement.Root.Children);
        foreach (var child in target.Children) child.Parent = target;
        target.LogicalBytes = replacement.Root.LogicalBytes; target.AllocatedBytes = replacement.Root.AllocatedBytes;
        target.FileCount = replacement.Root.FileCount; target.FolderCount = replacement.Root.FolderCount;
        target.EstimatedFileCount = replacement.Root.EstimatedFileCount; target.Incomplete = replacement.Root.Incomplete;
        for (var ancestor = target.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            ancestor.LogicalBytes = ancestor.AllocatedBytes = ancestor.FileCount = ancestor.FolderCount = ancestor.EstimatedFileCount = 0;
            ancestor.Incomplete = issues.Any(i => string.Equals(i.Path, ancestor.FullPath, StringComparison.OrdinalIgnoreCase));
            foreach (var child in ancestor.Children)
            {
                ancestor.LogicalBytes = ScanNode.Add(ancestor.LogicalBytes, child.LogicalBytes);
                ancestor.AllocatedBytes = ScanNode.Add(ancestor.AllocatedBytes, child.AllocatedBytes);
                ancestor.FileCount = ScanNode.Add(ancestor.FileCount, child.FileCount);
                ancestor.FolderCount = ScanNode.Add(ancestor.FolderCount, child.FolderCount + (child.IsDirectory ? 1 : 0));
                ancestor.EstimatedFileCount = ScanNode.Add(ancestor.EstimatedFileCount, child.EstimatedFileCount);
                ancestor.Incomplete |= child.Incomplete;
            }
        }
        return new(previous.Root, issues, previous.Root.Descendants().LongCount(n => n.IsDirectory && n.IsReparsePoint), false, replacement.Duration);
    }
}
