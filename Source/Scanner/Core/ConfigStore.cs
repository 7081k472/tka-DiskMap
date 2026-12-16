using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scanner.Core;

public sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public List<string> Favorites { get; set; } = [];
    public string? StartupFolder { get; set; }
    public bool ScanOnStartup { get; set; }
    public SizeMetric SizeMetric { get; set; } = SizeMetric.Logical;
    public bool CacheLastScan { get; set; }
    public bool ExactAllocation { get; set; }
    public string FontSize {get;set;}="Medium";
    public string Theme { get; set; } = "System";
    public string ColorScheme { get; set; } = "classic";
    public bool CompactSpacing { get; set; }
    public string Language { get; set; } = "en";
    public bool IntroductionSeen { get; set; }
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalSettings { get; set; }
    public string SortBy { get; set; } = "Size";
    public int RingLevels { get; set; } = 5;
    public double WindowWidth { get; set; } = 970;
    public double WindowHeight { get; set; } = 700;
}

public sealed class ConfigStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private JsonObject baseline=JsonSerializer.SerializeToNode(new AppConfig(),JsonOptions)!.AsObject();
    public string FilePath { get; }
    public string BaseDirectory { get; }
    public AppConfig Config { get; private set; } = new();
    public string? LoadError { get; private set; }

    public ConfigStore(string directory, string applicationName = "tka-DiskMap")
    {
        BaseDirectory = Path.GetFullPath(directory);
        FilePath = Path.Combine(BaseDirectory, applicationName + ".json");
    }

    public string ResolvePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, BaseDirectory));

    private string StoredPath(string path)
    {
        var full = ResolvePath(path);
        var relative = Path.GetRelativePath(BaseDirectory, full);
        // Only data belonging to the portable folder moves with the application.
        // External favorites must keep pointing to the original external location.
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full : relative;
    }

    private string ReadConfigText(){using var file=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);using var reader=new StreamReader(file);return reader.ReadToEnd();}
    public void Load()
    {
        LoadError = null;
        try
        {
            if (!File.Exists(FilePath))
            {
                string legacy = Path.Combine(BaseDirectory, "tka-Scn2.json");
                if (!File.Exists(legacy)) legacy = Path.Combine(BaseDirectory, "Scanner.config.json");
                if (!File.Exists(legacy)) return;
                if (Path.GetFileName(legacy) == "tka-Scn2.json") File.Copy(legacy, FilePath, false);
                else File.Move(legacy, FilePath);
            }
            Config = JsonSerializer.Deserialize<AppConfig>(ReadConfigText(), JsonOptions)
                ?? throw new JsonException(Scanner.Core.Texts.T("Leere Konfiguration."));
            Config.Favorites ??= [];
            Config.Favorites = Config.Favorites.Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(ResolvePath)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (!string.IsNullOrWhiteSpace(Config.StartupFolder)) Config.StartupFolder = ResolvePath(Config.StartupFolder);
            else Config.StartupFolder = null;
            Config.FontSize=FontProfile.Validate(Config.FontSize);
            Config.RingLevels = Math.Clamp(Config.RingLevels, 3, 12);
            Config.WindowWidth = double.IsFinite(Config.WindowWidth) ? Math.Clamp(Config.WindowWidth, 680, 3000) : 970;
            Config.WindowHeight = double.IsFinite(Config.WindowHeight) ? Math.Clamp(Config.WindowHeight, 500, 2000) : 700;
            if (!Enum.IsDefined(Config.SizeMetric)) Config.SizeMetric = SizeMetric.Allocated;
            if (Config.Theme is not ("System" or "Light" or "Dark")) Config.Theme = "System";
            if (Config.ColorScheme is not ("quiet" or "classic")) Config.ColorScheme = "classic";
            if (Config.SortBy is not ("Size" or "Name")) Config.SortBy = "Size";
            if (!Texts.Languages.Contains(Config.Language)) Config.Language = "en";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            LoadError = ex.Message; Config = new();
        }
        finally {baseline=JsonSerializer.SerializeToNode(Config,JsonOptions)!.AsObject();}
    }

    public void Save()
    {
        string id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FilePath.ToUpperInvariant())));
        using var gate=new Mutex(false,"Local\\tkaDiskMapConfig_"+id);bool acquired=false;
        try
        {
            try{acquired=gate.WaitOne(TimeSpan.FromSeconds(10));}catch(AbandonedMutexException){acquired=true;}
            if(!acquired)throw new IOException("Configuration is busy in another instance.");
            Directory.CreateDirectory(BaseDirectory);
            var current=JsonSerializer.SerializeToNode(Config,JsonOptions)!.AsObject();var merged=(JsonObject)current.DeepClone();
            if(File.Exists(FilePath)&&LoadError is null)
            {
                var latest=new ConfigStore(BaseDirectory,Path.GetFileNameWithoutExtension(FilePath));latest.Load();
                if(latest.LoadError is not null)throw new IOException(latest.LoadError);
                merged=JsonSerializer.SerializeToNode(latest.Config,JsonOptions)!.AsObject();
                foreach(var property in current)
                {
                    if(JsonNode.DeepEquals(property.Value,baseline[property.Key]))continue;
                    if(property.Key=="Favorites")
                    {
                        var before=baseline["Favorites"]!.AsArray().Select(v=>v!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var now=Config.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);var combined=latest.Config.Favorites.Where(p=>!before.Contains(p)||now.Contains(p)).ToList();
                        foreach(var added in now.Where(p=>!before.Contains(p)))if(!combined.Contains(added,StringComparer.OrdinalIgnoreCase))combined.Add(added);
                        merged["Favorites"]=JsonSerializer.SerializeToNode(combined,JsonOptions);
                    }
                    else merged[property.Key]=property.Value?.DeepClone();
                }
            }
            if(LoadError is not null&&File.Exists(FilePath))File.Copy(FilePath,FilePath+".recovery-"+Guid.NewGuid().ToString("N")+".bak",false);
            var persisted=(JsonObject)merged.DeepClone();var updated=merged.Deserialize<AppConfig>(JsonOptions)!;
            persisted["Favorites"]=JsonSerializer.SerializeToNode(updated.Favorites.Select(StoredPath).ToList(),JsonOptions);
            persisted["StartupFolder"]=updated.StartupFolder is {} startup?StoredPath(startup):null;
            var temp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(temp,persisted.ToJsonString(JsonOptions));File.Move(temp,FilePath,true);Config=updated;baseline=merged;LoadError=null;}
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        finally {if(acquired)gate.ReleaseMutex();}
    }

    public bool AddFavorite(string path)
    {
        var canonical = ResolvePath(path);
        if (Config.Favorites.Any(x => string.Equals(Path.TrimEndingDirectorySeparator(x), canonical, StringComparison.OrdinalIgnoreCase))) return false;
        Config.Favorites.Add(canonical);
        Config.StartupFolder ??= canonical;
        return true;
    }
}

