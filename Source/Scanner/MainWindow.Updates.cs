
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public partial class MainWindow
{
    private static readonly HttpClient UpdateHttp=CreateUpdateHttp();
    private DiskMapRelease? availableUpdate;
    private CancellationTokenSource? updateCheck;

    private static HttpClient CreateUpdateHttp()
    {
        var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(30)};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("tka-DiskMap/"+BuildInfo.Version);
        return client;
    }

    private async void CheckUpdates_Click(object sender,RoutedEventArgs args)
    {
        if(updateCheck is not null)return;
        if(!GitHubUpdates.IsRepository(BuildInfo.GitHubRepository))
        {
            ShowUpdateMessage("Für diesen Build ist noch kein GitHub-Repository hinterlegt.");
            return;
        }

        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        updateCheck=cancel;
        CheckUpdatesButton.IsEnabled=false;
        try
        {
            var update=await new GitHubUpdates(UpdateHttp,BuildInfo.GitHubRepository)
                .CheckAsync(Version.Parse(BuildInfo.Version),cancel.Token,ApplyUpdate.IsInstalled(AppContext.BaseDirectory));
            if(closed)return;
            SetAvailableUpdate(update);
            if(update is null)ShowUpdateMessage("Auf GitHub ist keine neuere stabile Version verfügbar.");
        }
        catch(OperationCanceledException) when(closed){}
        catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException)
        {
            if(!closed)ShowUpdateMessage("Die Update-Prüfung ist fehlgeschlagen. Prüfe die Internetverbindung und versuche es erneut.");
        }
        finally
        {
            updateCheck=null;
            CheckUpdatesButton.IsEnabled=true;
        }
    }

    private void SetAvailableUpdate(DiskMapRelease? release)
    {
        availableUpdate=release;
        UpdateAvailableButton.Visibility=release is null?Visibility.Collapsed:Visibility.Visible;
        if(release is null)return;
        string label=Texts.F("Update verfügbar · v{0}",release.Version);
        UpdateAvailableButton.ToolTip=label;
        System.Windows.Automation.AutomationProperties.SetName(UpdateAvailableButton,label);
    }

    private void ShowUpdateMessage(string key)=>CarbonDialog.Show(this,Texts.T(key),Texts.T("Updates"));

    private void UpdateAvailable_Click(object sender,RoutedEventArgs args)
    {
        if(availableUpdate is not {} release)return;
        var title=Texts.F("Update verfügbar · v{0}",release.Version);
        var window=CarbonDialog.Document(this,title,release.Notes);
        var panel=(DockPanel)window.Content;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var status=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,MaxWidth=340};
        bool installed = ApplyUpdate.IsInstalled(AppContext.BaseDirectory);
        bool legacy = !installed && !release.FileName.EndsWith("-Portable-x64.zip", StringComparison.Ordinal);
        var button=new Button{Content=Texts.T(legacy ? "ZIP herunterladen …" : "Herunterladen und installieren …"),Margin=new Thickness(8,8,0,8),Style=(Style)FindResource("AccentButton")};
        actions.Children.Add(status);
        actions.Children.Add(button);
        DockPanel.SetDock(actions,Dock.Bottom);
        panel.Children.Insert(1,actions);
        using var cancel=new CancellationTokenSource();
        window.Closed+=(_,_)=>cancel.Cancel();
        button.Click+=async(_,_) =>
        {
            string target;
            string? stage = null;
            bool handedOff = false;
            if (legacy)
            {
                var dialog = new SaveFileDialog { FileName = release.FileName, DefaultExt = ".zip", Filter = "ZIP (*.zip)|*.zip", OverwritePrompt = false };
                if (dialog.ShowDialog(window) != true) return;
                target = dialog.FileName;
                if (File.Exists(target))
                {
                    status.Text = Texts.T("Die Datei existiert bereits. Wähle einen anderen Namen.");
                    return;
                }
            }
            else
            {
                if (ApplyUpdate.HasOtherInstance(Environment.ProcessPath!))
                {
                    status.Text = Texts.T("Schließe zuerst alle anderen DiskMap-Fenster.");
                    return;
                }
                if (CarbonDialog.Show(window, Texts.T("DiskMap wird für das Update geschlossen und anschließend neu geöffnet."),
                    title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                stage = Path.Combine(ApplyUpdate.StagingRoot, Guid.NewGuid().ToString("N"));
                target = Path.Combine(stage, release.FileName);
            }
            button.IsEnabled = false;
            status.Text = Texts.T("Download läuft …");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                if (stage is not null) Directory.CreateDirectory(stage);
                await new GitHubUpdates(UpdateHttp,BuildInfo.GitHubRepository).DownloadAsync(release,target,timeout.Token);
                if (legacy)
                {
                    status.Text = Texts.T("ZIP gespeichert und SHA-256 geprüft.");
                    return;
                }
                if (ApplyUpdate.HasOtherInstance(Environment.ProcessPath!))
                {
                    status.Text = Texts.T("Schließe zuerst alle anderen DiskMap-Fenster.");
                    return;
                }
                ApplyUpdate.Schedule(target, release, installed, Texts.Language);
                handedOff = true;
                window.Close();
                Application.Current.Shutdown();
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            catch (InvalidDataException) { status.Text = Texts.T("Die Download-Datei stimmt nicht mit der Prüfsumme oder Größe überein."); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception)
            { status.Text = Texts.T("Das Update konnte nicht installiert werden."); }
            finally
            {
                if (stage is not null && !handedOff)
                {
                    try { Directory.Delete(stage, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                button.IsEnabled = true;
            }
        };
        window.ShowDialog();
    }
}

