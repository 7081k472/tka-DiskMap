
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
                .CheckAsync(Version.Parse(BuildInfo.Version),cancel.Token);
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
        var button=new Button{Content=Texts.T("ZIP herunterladen …"),Margin=new Thickness(8,8,0,8),Style=(Style)FindResource("AccentButton")};
        actions.Children.Add(status);
        actions.Children.Add(button);
        DockPanel.SetDock(actions,Dock.Bottom);
        panel.Children.Insert(1,actions);
        using var cancel=new CancellationTokenSource();
        window.Closed+=(_,_)=>cancel.Cancel();
        button.Click+=async(_,_)=>
        {
            var dialog=new SaveFileDialog{FileName=release.FileName,DefaultExt=".zip",Filter="ZIP (*.zip)|*.zip",OverwritePrompt=false};
            if(dialog.ShowDialog(window)!=true)return;
            if(File.Exists(dialog.FileName))
            {
                status.Text=Texts.T("Die Datei existiert bereits. Wähle einen anderen Namen.");
                return;
            }
            button.IsEnabled=false;
            status.Text=Texts.T("Download läuft …");
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                await new GitHubUpdates(UpdateHttp,BuildInfo.GitHubRepository).DownloadAsync(release,dialog.FileName,timeout.Token);
                status.Text=Texts.T("ZIP gespeichert und SHA-256 geprüft.");
            }
            catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
            catch(InvalidDataException){status.Text=Texts.T("Das ZIP stimmt nicht mit der Prüfsumme oder Größe überein.");}
            catch(Exception ex) when(ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
            {status.Text=Texts.T("Download fehlgeschlagen. Prüfe Verbindung und Speicherort.");}
            finally{button.IsEnabled=true;}
        };
        window.ShowDialog();
    }
}

