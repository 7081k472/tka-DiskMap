using System.Globalization;
using System.Text.Json;

namespace Scanner.Core;

public static class Texts
{
    public static readonly string[] Languages = ["en", "de", "es", "pt", "fr"];
    private static readonly Dictionary<string, string[]> Catalog = Load();
    public static string Language { get; private set; } = "en";
    public static IReadOnlyDictionary<string, string[]> Entries => Catalog;
    private static Dictionary<string, string[]> Load()
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream("Scanner.Translations.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    }
    public static void Use(string language)
    {
        Language = Languages.Contains(language) ? language : "en";
        var culture = CultureInfo.GetCultureInfo(Language switch { "de" => "de-DE", "es" => "es-ES", "pt" => "pt-PT", "fr" => "fr-FR", _ => "en-US" });
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
    public static string T(string key)
    {
        if (Language == "de" || key.Length == 0) return key;
        if (!Catalog.TryGetValue(key, out var values))
        {
            System.Diagnostics.Trace.TraceWarning("Missing localization key: {0}", key);
            return key;
        }
        int index=Language switch { "es" => 1, "pt" => 2, "fr" => 3, _ => 0 };
        return index<values.Length&&!string.IsNullOrWhiteSpace(values[index])?values[index]:values[0];
    }
    public static string F(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
}
