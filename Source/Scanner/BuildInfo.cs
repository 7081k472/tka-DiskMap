using System.Reflection;
using System.Globalization;

namespace Scanner;

internal static class BuildInfo
{
    private static readonly Assembly Assembly = typeof(BuildInfo).Assembly;
    public static string Version => Assembly.GetName().Version?.ToString(4) ?? "?";
    public static string BuildDate => Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildTimestamp")?.Value ?? "?";
    internal static string GitHubRepository => Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "GitHubRepository")?.Value ?? "";
    public static string Display => $"v{Version} {BuildDate}";
}

