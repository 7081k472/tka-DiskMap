using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public partial class App : Application
{


    public ConfigStore Store { get; private set; } = null!;
    public bool IsTest { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        EventManager.RegisterClassHandler(typeof(FrameworkElement),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>TextScaling.ApplyElement((DependencyObject)sender)));
        KeyboardTooltips.Register();
        IsTest = e.Args.Contains("--ui-test");
        DispatcherUnhandledException += (_, error) =>
        {
            if(IsTest)
            {
                int outputIndex=Array.IndexOf(e.Args,"--test-output");
                if(outputIndex>=0&&outputIndex+1<e.Args.Length)
                {
                    Directory.CreateDirectory(e.Args[outputIndex+1]);
                    File.WriteAllText(Path.Combine(e.Args[outputIndex+1],"ui-result.json"),System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=error.Exception.ToString()},ConfigStore.JsonOptions));
                }
            }
            else CarbonDialog.Show(Scanner.Core.Texts.T("tka-DiskMap konnte den Vorgang nicht abschließen. Bitte starte die Anwendung erneut."),"tka-DiskMap",MessageBoxButton.OK,MessageBoxImage.Information);
            error.Handled=true;Shutdown(1);
        };
        var testDirectoryIndex = Array.IndexOf(e.Args, "--test-config-dir");
        var configDirectory = IsTest && testDirectoryIndex >= 0 && testDirectoryIndex + 1 < e.Args.Length
            ? e.Args[testDirectoryIndex + 1] : AppContext.BaseDirectory;
        Store = new(configDirectory, Path.GetFileNameWithoutExtension(Environment.ProcessPath!)); Store.Load();
        TextScaling.Profile=Store.Config.FontSize;
        UiLocalization.Apply(Store.Config.Language);
        bool dark=Store.Config.Theme=="Dark";
        if(Store.Config.Theme=="System")
        {
            using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
            dark=key?.GetValue("AppsUseLightTheme") is int value&&value==0;
        }
        InterfaceDensity.Compact=Store.Config.CompactSpacing;
        CarbonTheme.Apply(dark,Store.Config.ColorScheme);
        if(e.Args.Contains("--instance-probe"))Store.Config.IntroductionSeen=true;
        bool testFirstStart = IsTest && e.Args.Contains("--test-first-start");
        if (testFirstStart && e.Args.Contains("--expect-introduction") == Store.Config.IntroductionSeen)
            throw new InvalidOperationException("Unexpected persisted first-start state.");
        if ((!IsTest || testFirstStart) && !Store.Config.IntroductionSeen)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var introduction = new IntroductionWindow(Store);
            if (testFirstStart) _ = Dispatcher.BeginInvoke(() => introduction.Accept());
            introduction.ShowDialog();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
        }
        var window = new MainWindow(Store); MainWindow = window; window.Show();

        if(e.Args.Contains("--instance-probe"))_ = RunInstanceProbeAsync(e.Args,window);
        else if (IsTest) _ = window.RunUiTestAsync(e.Args);
        else
        {
            var path = e.Args.FirstOrDefault(x => !x.StartsWith("--", StringComparison.Ordinal));
            if (path is not null) _ = window.StartWithCacheAsync(path);
            else if (Store.Config.ScanOnStartup && Store.Config.StartupFolder is { } startup) _ = window.StartWithCacheAsync(startup);
            else if(Store.Config.CacheLastScan) _=window.RestoreLastScanAsync();
        }
    }

    private async Task RunInstanceProbeAsync(string[] args,MainWindow window)
    {
        string Arg(string key)=>args[Array.IndexOf(args,key)+1];
        try
        {
            await window.StartScanAsync(Arg("--probe-root"));
            File.WriteAllText(Arg("--probe-output"),System.Text.Json.JsonSerializer.Serialize(new{pid=Environment.ProcessId,root=window.CurrentScanPath},ConfigStore.JsonOptions));
            var deadline=DateTime.UtcNow.AddSeconds(30);while(!File.Exists(Arg("--probe-release"))&&DateTime.UtcNow<deadline)await Task.Delay(100);
        }
        finally {window.Close();}
    }
}
