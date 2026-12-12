using System.IO.Compression;
using System.Text.Json;

namespace Scanner.Core;

public sealed record StoredNode(string Name,bool Directory,int Parent,long Logical,long Allocated,long Files,long Folders,long Estimated,bool Link,bool Incomplete,DateTime? Modified);
public sealed record StoredScan(int Format,DateTimeOffset Captured,string RootPath,bool ExactAllocation,List<StoredNode> Nodes,List<ScanIssue> Issues,long Links,bool Cancelled,double Seconds);
public sealed record ScanSnapshot(ScanResult Result,DateTimeOffset Captured,bool ExactAllocation);
public sealed record ScanChange(string Path,long Before,long After)
{public long Delta=>After-Before;}

public static class ScanArchive
{
    public static void Save(string path,ScanResult result,DateTimeOffset captured,bool exact,string? portableBase=null)
    {
        var nodes=result.Root.Descendants().ToList();var indices=nodes.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i);
        string root=result.Root.FullPath;
        if(portableBase is not null){var relative=Path.GetRelativePath(portableBase,root);if(!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar))root=relative;}
        var data=new StoredScan(1,captured,root,exact,nodes.Select(n=>new StoredNode(n.Name,n.IsDirectory,n.Parent is null?-1:indices[n.Parent],n.LogicalBytes,n.AllocatedBytes,n.FileCount,n.FolderCount,n.EstimatedFileCount,n.IsReparsePoint,n.Incomplete,n.ModifiedUtc)).ToList(),result.Issues,result.SkippedLinks,result.Cancelled,result.Duration.TotalSeconds);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var file=new FileStream(temp,FileMode.CreateNew))using(var zip=new GZipStream(file,CompressionLevel.Fastest))JsonSerializer.Serialize(zip,data);File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static ScanSnapshot Load(string path,string? portableBase=null)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);using var zip=new GZipStream(file,CompressionMode.Decompress);
        using var bytes=new MemoryStream();var buffer=new byte[65536];int read;
        while((read=zip.Read(buffer))>0){if(bytes.Length+read>256L*1024*1024)throw new InvalidDataException("Scan archive exceeds 256 MiB.");bytes.Write(buffer,0,read);}
        bytes.Position=0;var data=JsonSerializer.Deserialize<StoredScan>(bytes)??throw new InvalidDataException("Empty scan archive.");
        if(data.Format!=1||data.Nodes is null||data.Nodes.Count==0||data.Nodes.Count>2000000||data.Issues is null||data.Issues.Any(i=>i is null))throw new InvalidDataException("Unsupported scan archive.");
        string rootPath=Path.GetFullPath(data.RootPath,portableBase??Path.GetDirectoryName(Path.GetFullPath(path))!);
        var nodes=new List<ScanNode>();
        for(int i=0;i<data.Nodes.Count;i++)
        {
            var n=data.Nodes[i];if(n is null)throw new InvalidDataException("Invalid scan node.");
            if(n.Logical<0||n.Allocated<0||n.Files<0||n.Folders<0||n.Estimated<0||(i==0? n.Parent!=-1||!n.Directory:n.Parent<0||n.Parent>=i||!nodes[n.Parent].IsDirectory||string.IsNullOrEmpty(n.Name)||n.Name is "." or ".."||n.Name.IndexOfAny(['\\','/',':'])>=0))throw new InvalidDataException("Invalid scan hierarchy.");
            var parent=i==0?null:nodes[n.Parent];var node=new ScanNode(n.Name,n.Directory,parent,i==0?rootPath:null){LogicalBytes=n.Logical,AllocatedBytes=n.Allocated,FileCount=n.Files,FolderCount=n.Folders,EstimatedFileCount=n.Estimated,IsReparsePoint=n.Link,Incomplete=n.Incomplete,ModifiedUtc=n.Modified};
            nodes.Add(node);parent?.Children.Add(node);
        }
        return new(new(nodes[0],data.Issues,data.Links,data.Cancelled,TimeSpan.FromSeconds(double.IsFinite(data.Seconds)?Math.Clamp(data.Seconds,0,31536000):0)),data.Captured,data.ExactAllocation);
    }
    public static List<ScanChange> Compare(ScanNode before,ScanNode after,SizeMetric metric)
    {
        if(!string.Equals(Path.TrimEndingDirectorySeparator(before.FullPath),Path.TrimEndingDirectorySeparator(after.FullPath),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Texts.T("Vergleich benötigt denselben Startordner."));
        var old=before.Descendants().Where(n=>n.IsDirectory).ToDictionary(n=>n.FullPath,n=>n.Bytes(metric),StringComparer.OrdinalIgnoreCase);
        var current=after.Descendants().Where(n=>n.IsDirectory).ToDictionary(n=>n.FullPath,n=>n.Bytes(metric),StringComparer.OrdinalIgnoreCase);
        return old.Keys.Union(current.Keys,StringComparer.OrdinalIgnoreCase).Select(p=>new ScanChange(p,old.GetValueOrDefault(p),current.GetValueOrDefault(p))).Where(c=>c.Delta!=0).OrderByDescending(c=>Math.Abs((double)c.Delta)).ToList();
    }
}
