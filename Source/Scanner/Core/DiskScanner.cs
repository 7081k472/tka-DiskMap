using System.Diagnostics;

namespace Scanner.Core;

public interface IAllocationProvider
{
    (long Bytes, bool Estimated) Read(string path, long logicalBytes);
    (long Bytes, bool Estimated) Read(string path, long logicalBytes, FileAttributes attributes) => Read(path, logicalBytes);
}

public sealed class DiskScanner(IAllocationProvider allocation)
{
    public ScanResult Scan(string path, IProgress<ScanProgress>? progress, CancellationToken cancellation)
    {
        path = Path.GetFullPath(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(Scanner.Core.Texts.T("Der Ordner ist nicht verfügbar: ") + path);
        var watch = Stopwatch.StartNew();
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var root = new ScanNode(string.IsNullOrEmpty(name) ? path : name, true, path: path);
        var nodes = new List<ScanNode> { root };
        var pending = new Stack<(ScanNode Node, string Path)>(); pending.Push((root, path));
        var issues = new List<ScanIssue>(); long files = 0, folders = 0, logicalTotal = 0, links = 0;
        var lastProgress = TimeSpan.Zero; bool cancelled = false;
        var options = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };
        while (pending.TryPop(out var entry))
        {
            if (cancellation.IsCancellationRequested) { cancelled = true; break; }
            try
            {
                foreach (var info in new DirectoryInfo(entry.Path).EnumerateFileSystemInfos("*", options))
                {
                    if (cancellation.IsCancellationRequested) { cancelled = true; break; }
                    ScanNode? node=null;
                    try
                    {
                        var attributes = info.Attributes;
                        bool directory = (attributes & FileAttributes.Directory) != 0;
                        node = new ScanNode(info.Name, directory, entry.Node)
                        { IsReparsePoint = (attributes & FileAttributes.ReparsePoint) != 0, ModifiedUtc = info.LastWriteTimeUtc };
                        entry.Node.Children.Add(node); nodes.Add(node);
                        if (directory)
                        {
                            folders++;
                            if (node.IsReparsePoint) { links++; node.Incomplete = true; }
                            else pending.Push((node, info.FullName));
                        }
                        else
                        {
                            node.LogicalBytes = Math.Max(0, ((FileInfo)info).Length);
                            var size = allocation.Read(info.FullName, node.LogicalBytes, attributes);
                            node.AllocatedBytes = Math.Max(0, size.Bytes);
                            node.EstimatedFileCount = size.Estimated ? 1 : 0;
                            node.FileCount = 1; files++; logicalTotal = ScanNode.Add(logicalTotal, node.LogicalBytes);
                        }
                    }
                    catch (Exception ex) when (IsFileError(ex)) { issues.Add(new(info.FullName, ex.Message)); entry.Node.Incomplete = true; if(node is not null)node.Incomplete=true; }
                    if (watch.Elapsed - lastProgress > TimeSpan.FromMilliseconds(150))
                    {
                        progress?.Report(new(files, folders, logicalTotal, entry.Path)); lastProgress = watch.Elapsed;
                    }
                }
            }
            catch (Exception ex) when (IsFileError(ex)) { issues.Add(new(entry.Path, ex.Message)); entry.Node.Incomplete = true; }
            if (cancelled) break;
        }
        // Reverse creation order is a postorder because parents are always created before children.
        for (int i = nodes.Count - 1; i > 0; i--)
        {
            var node = nodes[i]; var parent = node.Parent!;
            parent.LogicalBytes = ScanNode.Add(parent.LogicalBytes, node.LogicalBytes);
            parent.AllocatedBytes = ScanNode.Add(parent.AllocatedBytes, node.AllocatedBytes);
            parent.FileCount = ScanNode.Add(parent.FileCount, node.FileCount);
            parent.FolderCount = ScanNode.Add(parent.FolderCount, node.FolderCount + (node.IsDirectory ? 1 : 0));
            parent.EstimatedFileCount = ScanNode.Add(parent.EstimatedFileCount, node.EstimatedFileCount);
            parent.Incomplete |= node.Incomplete;
        }
        root.Incomplete |= cancelled;
        progress?.Report(new(files, folders, logicalTotal, path));
        return new(root, issues, links, cancelled, watch.Elapsed);
    }

    private static bool IsFileError(Exception exception) => exception is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
