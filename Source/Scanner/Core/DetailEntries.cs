namespace Scanner.Core;

public static class DetailEntries
{
    // Empty directories are still subfolders: switch to files only if none exist.
    public static bool ShowsFiles(ScanNode folder)=>!folder.Children.Any(n=>n.IsDirectory);
    public static ScanNode[] Sorted(ScanNode folder,SizeMetric metric)
    {
        bool files=ShowsFiles(folder);
        return folder.Children.Where(n=>n.IsDirectory!=files).OrderByDescending(n=>n.Bytes(metric)).ThenBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
