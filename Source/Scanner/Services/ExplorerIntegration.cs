using Microsoft.Win32;

namespace Scanner.Services;

public static class ExplorerIntegration
{
    public const string Verb = "ScannerPortable.Scan";
    private static readonly string[] Classes = ["Directory", "Drive", "Directory\\Background"];
    public static IReadOnlyList<(string Key, string Command)> Plan(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.Contains('"')) throw new ArgumentException(Scanner.Core.Texts.T("Ungültiger Programmpfad."));
        return Classes.Select(kind => ($"Software\\Classes\\{kind}\\shell\\{Verb}",
            $"\"{executable}\" \"{(kind.EndsWith("Background", StringComparison.Ordinal) ? "%V" : "%1")}\\.\"")).ToList();
    }

    public static (bool Enabled, bool CurrentLocation) Status()
    {
        var plan = Plan(Environment.ProcessPath!); bool any = false, all = true;
        foreach (var item in plan)
        {
            using var key = Registry.CurrentUser.OpenSubKey(item.Key + "\\command");
            var command = key?.GetValue("") as string; any |= command is not null; all &= command == item.Command;
        }
        return (any, all);
    }

    public static void Enable()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException(Scanner.Core.Texts.T("Programmpfad nicht verfügbar."));
        EnableIn(Registry.CurrentUser,executable);
        WindowsNative.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void EnableIn(RegistryKey registryRoot,string executable)
    {
        foreach (var item in Plan(executable))
        {
            using var key = registryRoot.CreateSubKey(item.Key, true);
            key.SetValue("", Scanner.Core.Texts.T("Mit tka-DiskMap untersuchen"));
            key.SetValue("Icon", $"\"{executable}\",0");
            key.SetValue("MultiSelectModel", "Single");
            using var command = key.CreateSubKey("command"); command.SetValue("", item.Command);
        }
    }

    public static void Disable()
    {
        DisableIn(Registry.CurrentUser);
        WindowsNative.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }
    internal static void DisableIn(RegistryKey registryRoot)
    {
        foreach(var item in Plan(Environment.ProcessPath!))registryRoot.DeleteSubKeyTree(item.Key,false);
    }
}

