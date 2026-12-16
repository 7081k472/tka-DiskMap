

namespace Scanner;

internal static class Changelog
{
    internal static string Text
    {
        get
        {
            using var notesStream = typeof(Changelog).Assembly.GetManifestResourceStream("Scanner.ReleaseNotes.json")!;
            var notes = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string[]>>(notesStream)!;
            var heading = BuildInfo.Display + "\n\n" + string.Join("\n", notes[Scanner.Core.Texts.Language].Select(n => "- " + n));
            using var historyStream = typeof(Changelog).Assembly.GetManifestResourceStream("Scanner.ReleaseHistory.json")!;
            var history = System.Text.Json.JsonSerializer.Deserialize<List<ReleaseEntry>>(historyStream)!;
            var previous = string.Join("\n\n\n", history.Select(entry => $"v{entry.Version} {entry.BuildTime.Replace("[", "").Replace("]", "")}\n\n" + string.Join("\n", entry.Notes[Scanner.Core.Texts.Language].Select(n => "- " + n))));
            return string.IsNullOrEmpty(previous) ? heading : heading + "\n\n\n" + previous;
        }
    }
    private sealed record ReleaseEntry(string Version, string BuildTime, Dictionary<string, string[]> Notes);
}
