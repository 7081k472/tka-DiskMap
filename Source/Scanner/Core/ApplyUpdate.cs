using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Scanner.Core;

internal static class ApplyUpdate
{
    internal const string Marker = "tka-DiskMap.installed";
    internal const string Exe = "tka-DiskMap.exe";
    internal const string AppMutex = "tka-DiskMap-Running";
    internal static string StagingRoot => Path.Combine(Path.GetTempPath(), "tka-DiskMap-updates");

    internal static void RemoveFinishedHelpers()
    {
        if (!Directory.Exists(StagingRoot) || (File.GetAttributes(StagingRoot) & FileAttributes.ReparsePoint) != 0) return;
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(StagingRoot))
            {
                if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out _) ||
                    (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 ||
                    Directory.GetLastWriteTimeUtc(dir) > DateTime.UtcNow.AddDays(-7)) continue;
                try
                {
                    if (Directory.EnumerateDirectories(dir).Any()) continue;
                    foreach (string file in Directory.EnumerateFiles(dir)) File.Delete(file);
                    Directory.Delete(dir);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    internal static bool IsInstalled(string root) => File.Exists(Path.Combine(root, Marker));

    internal static bool HasOtherInstance(string executable)
    {
        foreach (var process in Process.GetProcessesByName("tka-DiskMap"))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    if (string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { return true; }
            }
        }
        return false;
    }

    internal static void Schedule(string package, DiskMapRelease release, bool installed, string language)
    {
        string helper = Path.Combine(Path.GetDirectoryName(package)!, Exe);
        File.Copy(Environment.ProcessPath!, helper);
        var start = new ProcessStartInfo(helper) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(helper)! };
        foreach (string arg in new[] { "--apply-update", Environment.ProcessId.ToString(),
            Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks.ToString(), Environment.ProcessPath!, package,
            release.Version.ToString(), Convert.ToHexString(release.Digest), installed ? "installed" : "portable", language })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start the update helper.");
    }

    internal static void Run(string[] args)
    {
        if (args.Length != 9) throw new InvalidDataException("Invalid update request.");
        string executable = Path.GetFullPath(args[3]);
        string package = Path.GetFullPath(args[4]);
        var version = Version.Parse(args[5]);
        string root = Path.GetDirectoryName(executable)!;
        bool installed = args[7] == "installed";
        string helperDirectory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        if (!string.Equals(Path.GetDirectoryName(helperDirectory), StagingRoot, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(Path.GetFileName(helperDirectory), "N", out _))
            throw new InvalidDataException("Unexpected update staging directory.");
        if (!Path.GetFileName(executable).Equals(Exe, StringComparison.OrdinalIgnoreCase) ||
            IsInstalled(root) != installed || Path.GetDirectoryName(package) != AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) ||
            (!Version.TryParse(FileVersionInfo.GetVersionInfo(executable).FileVersion, out var current) || current >= version))
            throw new InvalidDataException("Unexpected update target.");
        using var payload = File.OpenRead(package);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(payload), Convert.FromHexString(args[6])))
            throw new InvalidDataException("The update digest differs.");
        try
        {
            using var parent = Process.GetProcessById(int.Parse(args[1]));
            if (parent.StartTime.ToUniversalTime().Ticks == long.Parse(args[2]) && !parent.WaitForExit(30000))
                throw new IOException("Close DiskMap before updating.");
        }
        catch (ArgumentException) { }
        if (HasOtherInstance(executable)) throw new IOException("Another DiskMap window is open.");

        if (installed)
        {
            var start = new ProcessStartInfo(package) { UseShellExecute = true, Verb = "runas" };
            foreach (var argument in new[] { "/VERYSILENT", "/NORESTART", "/DIR=" + root })
                start.ArgumentList.Add(argument);
            using var setup = Process.Start(start) ?? throw new IOException("Unable to start Setup.");
            setup.WaitForExit();
            if (setup.ExitCode != 0) throw new IOException("Setup did not complete.");
        }
        else ApplyPortable(package, root, version);

        using var reopened = Process.Start(new ProcessStartInfo(executable) { WorkingDirectory = root, UseShellExecute = false });
        payload.Dispose();
        try { File.Delete(package); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void ApplyPortable(string package, string root, Version version)
    {
        string stage = Path.Combine(root, ".diskmap-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var changes = new List<(string Source, string Target, string Backup)>();
        bool preserveBackup = false;
        try
        {
            string incoming = Path.Combine(stage, "incoming");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.OpenRead(package))
            {
                long bytes = 0;
                foreach (var entry in zip.Entries)
                {
                    var path = entry.FullName;
                    if (path is "LICENSE" or "THIRD-PARTY-NOTICES.md" or "Portable/tka-DiskMap.json" ||
                        path is "Notices/netcore-license.txt" or "Notices/netcore-third-party.txt" or "Notices/windowsdesktop-license.txt" or
                        "Source/Scanner/Notices/netcore-license.txt" or "Source/Scanner/Notices/netcore-third-party.txt" or "Source/Scanner/Notices/windowsdesktop-license.txt") continue;
                    bool allowed = path is "Portable/tka-DiskMap.exe" or "Portable/Program/version.json" ||
                        System.Text.RegularExpressions.Regex.IsMatch(path, @"\APortable/Manual/(?:index(?:-[a-z]{2})?\.html|CHANGELOG(?:\.[a-z]{2})?\.txt|media-manifest\.json|images/[a-zA-Z0-9_-]+\.png)\z");
                    if (!allowed || !names.Add(path) || (bytes += entry.Length) > GitHubUpdates.MaxZipBytes)
                        throw new InvalidDataException("Unexpected release ZIP contents.");
                    string dest = Path.Combine(incoming, path["Portable/".Length..]);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest);
                }
            }
            if (!names.Contains("Portable/tka-DiskMap.exe") || !names.Contains("Portable/Program/version.json") ||
                !names.Contains("Portable/Manual/index.html") || !names.Contains("Portable/Manual/index-de.html"))
                throw new InvalidDataException("Incomplete portable update.");
            using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(incoming, "Program", "version.json")));
            if (metadata.RootElement.ValueKind != JsonValueKind.Object ||
                !metadata.RootElement.TryGetProperty("Version", out var value) || value.ValueKind != JsonValueKind.String ||
                value.GetString() != version.ToString() ||
                (!Version.TryParse(FileVersionInfo.GetVersionInfo(Path.Combine(incoming, Exe)).FileVersion, out var payloadVersion) || payloadVersion != version))
                throw new InvalidDataException("Portable package version differs from the release.");

            foreach (string name in new[] { "Manual", "Program", Exe })
            {
                string target = Path.Combine(root, name);
                if (Path.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Update target is a link.");
                string backup = Path.Combine(stage, name);
                if (Path.Exists(target)) Move(target, backup);
                changes.Add((Path.Combine(incoming, name), target, backup));
                Move(changes[^1].Source, target);
            }
        }
        catch
        {
            foreach (var change in changes.AsEnumerable().Reverse())
            {
                try
                {
                    if (!Path.Exists(change.Source) && Path.Exists(change.Target)) Move(change.Target, change.Source);
                    if (Path.Exists(change.Backup)) Move(change.Backup, change.Target);
                }
                catch (IOException) { preserveBackup = true; }
                catch (UnauthorizedAccessException) { preserveBackup = true; }
            }
            throw;
        }
        finally
        {
            if (!preserveBackup)
            {
                try { Directory.Delete(stage, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static void Move(string source, string destination)
    {
        if (Directory.Exists(source)) Directory.Move(source, destination);
        else File.Move(source, destination);
    }
}
