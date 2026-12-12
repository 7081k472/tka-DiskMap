using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Scanner.Core;

public sealed record FileListOptions(bool Csv=true,bool Recursive=true,int? MaximumDepth=null,bool IncludeFolders=false,bool FullPaths=true,bool Size=true,bool Allocated=false,bool Extension=true,bool Modified=true,bool Created=false,bool Accessed=false,bool Attributes=false,bool Sha256=false,bool Media=false);
public sealed record FileListProgress(long Rows,long Hashes,string Path);
public sealed record FileListResult(long Rows,long Hashes,long Issues);

public static class FileListExport
{
    public static string SuggestedName(ScanNode root,FileListOptions options,DateTime localTime)
    {
        string path=root.FullPath.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        string slug=string.Concat(path.Select(c=>char.IsLetterOrDigit(c)||c is '-' or '_'?c:'-')).Trim('-');
        string info=(options.Recursive?(options.MaximumDepth is {} d?"d"+d:"all"):"top")+(options.Sha256?"-sha256":options.Created||options.Accessed||options.Attributes?"-meta":options.Modified||options.Extension||options.Allocated?"-info":options.Size?"-size":"-names")+(options.Media?"-av":"");
        string prefix=localTime.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+"-";string suffix="-"+info+(options.Csv?".csv":".txt");
        int room=60-prefix.Length-suffix.Length;if(slug.Length>room)slug=slug[^room..];if(slug.Length==0)slug="root";
        return prefix+slug+suffix;
    }
    public static IEnumerable<ScanNode> Entries(ScanNode root,FileListOptions options)
    {
        if(!root.IsDirectory){yield return root;yield break;}
        var pending=new Stack<(ScanNode Node,int Depth)>();pending.Push((root,0));
        while(pending.TryPop(out var item))
        {
            if(item.Depth>0&&(!item.Node.IsDirectory||options.IncludeFolders))yield return item.Node;
            if(!item.Node.IsDirectory||item.Node.IsReparsePoint||(!options.Recursive&&item.Depth>=1)||(options.MaximumDepth is {} max&&item.Depth>=max))continue;
            for(int i=item.Node.Children.Count-1;i>=0;i--)pending.Push((item.Node.Children[i],item.Depth+1));
        }
    }
    public static async Task<FileListResult> WriteAsync(string destination,ScanNode root,FileListOptions options,IProgress<FileListProgress>? progress,CancellationToken cancel)
    {
        if(options.MaximumDepth is <1 or >1000)throw new ArgumentOutOfRangeException(nameof(options.MaximumDepth));
        destination=Path.GetFullPath(destination);
        // Never replace an entry from the scan with its own exported listing.
        if(root.Descendants().Any(n=>string.Equals(n.FullPath,destination,StringComparison.OrdinalIgnoreCase)))throw new IOException(Texts.T("Das Exportziel darf keine Datei aus diesem Scan ersetzen."));
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";long rows=0,hashes=0,issues=0;
        var columns=new List<string>{options.FullPaths?"FullPath":"RelativePath","Type"};
        if(options.Size)columns.Add("ScanSizeBytes");if(options.Allocated)columns.AddRange(["ScanAllocatedBytes","AllocationEstimated"]);if(options.Extension)columns.Add("Extension");if(options.Modified)columns.Add("ScanModifiedUtc");
        if(options.Created)columns.Add("CurrentCreatedUtc");if(options.Accessed)columns.Add("CurrentAccessedUtc");if(options.Attributes)columns.Add("CurrentAttributes");
        if(options.Media)columns.AddRange(MediaMetadata.Columns);if(options.Sha256)columns.AddRange(["HashedSizeBytes","HashedModifiedUtc","SHA256"]);columns.Add("Issue");
        try
        {
            await using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
            await using(var writer=new StreamWriter(stream,new UTF8Encoding(true)) {NewLine="\r\n"})
            {
                await writer.WriteLineAsync(Line(columns,options.Csv));
                foreach(var node in Entries(root,options))
                {
                    cancel.ThrowIfCancellationRequested();string path=node.FullPath;string issue=node.Incomplete?"Incomplete scan entry":"";
                    var values=new List<string>{options.FullPaths?path:Path.GetRelativePath(root.IsDirectory?root.FullPath:Path.GetDirectoryName(root.FullPath)!,path),node.IsReparsePoint?"Link":node.IsDirectory?"Folder":"File"};
                    if(options.Size)values.Add(node.LogicalBytes.ToString(CultureInfo.InvariantCulture));if(options.Allocated)values.AddRange([node.AllocatedBytes.ToString(CultureInfo.InvariantCulture),node.EstimatedFileCount>0?"true":"false"]);if(options.Extension)values.Add(node.IsDirectory?"":Path.GetExtension(node.Name));if(options.Modified)values.Add(node.ModifiedUtc?.ToString("O",CultureInfo.InvariantCulture)??"");
                    FileSystemInfo? info=null;
                    if(options.Created||options.Accessed||options.Attributes||options.Sha256||options.Media&&!node.IsDirectory&&MediaMetadata.IsCandidate(path))
                    {
                        try {RejectLinks(path);info=node.IsDirectory?new DirectoryInfo(path):new FileInfo(path);info.Refresh();if(!info.Exists)throw new FileNotFoundException("Entry no longer exists");}
                        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){issue=JoinIssue(issue,ex.Message);info=null;}
                    }
                    if(options.Created)values.Add(info?.CreationTimeUtc.ToString("O",CultureInfo.InvariantCulture)??"");if(options.Accessed)values.Add(info?.LastAccessTimeUtc.ToString("O",CultureInfo.InvariantCulture)??"");if(options.Attributes)values.Add(info?.Attributes.ToString()??"");
                    if(options.Media)
                    {
                        string[] metadata=Enumerable.Repeat("",MediaMetadata.Columns.Count).ToArray();
                        if(!node.IsDirectory&&MediaMetadata.IsCandidate(path)&&info is FileInfo mediaFile&&!node.IsReparsePoint)
                        {
                            try
                            {
                                cancel.ThrowIfCancellationRequested();progress?.Report(new(rows,hashes,path));long length=mediaFile.Length;DateTime modified=mediaFile.LastWriteTimeUtc;
                                var read=MediaMetadata.Read(path,cancel);mediaFile.Refresh();
                                if(!mediaFile.Exists||mediaFile.Length!=length||mediaFile.LastWriteTimeUtc!=modified)throw new IOException("File changed while reading media metadata; values omitted");
                                metadata=read;
                            }
                            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){issue=JoinIssue(issue,ex.Message);}
                        }
                        values.AddRange(metadata);
                    }
                    if(options.Sha256)
                    {
                        string hash="",length="",modified="";
                        if(!node.IsDirectory&&info is FileInfo file&&!node.IsReparsePoint)
                        {
                            try
                            {
                                cancel.ThrowIfCancellationRequested();progress?.Report(new(rows,hashes,path));
                                await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);
                                long before=input.Length;DateTime stamp=file.LastWriteTimeUtc;
                                hash=Convert.ToHexString(await SHA256.HashDataAsync(input,cancel));file.Refresh();
                                if(input.Length!=before||file.Length!=before||file.LastWriteTimeUtc!=stamp)throw new IOException("File changed while hashing; checksum omitted");
                                length=before.ToString(CultureInfo.InvariantCulture);modified=stamp.ToString("O",CultureInfo.InvariantCulture);hashes++;
                            }
                            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){hash="";issue=JoinIssue(issue,ex.Message);}
                        }
                        else if(node.IsReparsePoint)issue=JoinIssue(issue,"Link not followed");
                        values.AddRange([length,modified,hash]);
                    }
                    values.Add(issue);if(issue.Length>0)issues++;await writer.WriteLineAsync(Line(values,options.Csv));rows++;
                    if(rows%100==0)progress?.Report(new(rows,hashes,path));
                }
                cancel.ThrowIfCancellationRequested();await writer.FlushAsync(cancel);
            }
            cancel.ThrowIfCancellationRequested();File.Move(temp,destination,true);progress?.Report(new(rows,hashes,destination));return new(rows,hashes,issues);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }
    private static void RejectLinks(string path)
    {
        for(string? current=path;!string.IsNullOrEmpty(current);current=Path.GetDirectoryName(current))
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("Link not followed");
    }
    private static string JoinIssue(string a,string b)=>a.Length==0?b:a+"; "+b;
    private static string Line(IEnumerable<string> cells,bool csv)=>string.Join(csv?",":"\t",cells.Select(value=>
    {
        if(csv){string trimmed=value.TrimStart();if(trimmed.Length>0&&("=+-@".Contains(trimmed[0])||value[0] is '\t' or '\r' or '\n'))value="'"+value;return "\""+value.Replace("\"","\"\"")+"\"";}
        return value.Replace("\\","\\\\").Replace("\t","\\t").Replace("\r","\\r").Replace("\n","\\n");
    }));
}
