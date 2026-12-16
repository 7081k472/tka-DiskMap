using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Scanner.Core;
using Scanner.Design;
using Scanner.Controls;
using System.Windows.Media;

namespace Scanner;

public partial class MainWindow
{
    private async Task TestTypographyAsync(string output)
    {
        FavoritePathText? FindPath(DependencyObject root)
        {
            if(root is FavoritePathText found)return found;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var result=FindPath(VisualTreeHelper.GetChild(root,i));if(result is not null)return result;}return null;
        }
        var checks=new List<object>();
        TextScaling.TestScale=1;
        try
        {
            foreach(var profile in FontProfile.Names)
            {
                var options=new SettingsWindow(store){Owner=this};
                _=Dispatcher.BeginInvoke(()=>{options.SelectedFontSize=profile;options.SaveForUiTest();});
                if(options.ShowDialog()!=true)throw new InvalidOperationException("Font option did not save");
                RefreshLanguageUi();UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                double factor=FontProfile.Factor(profile);
                void Check(double actual,double expected,string label){if(Math.Abs(actual-expected)>.02)throw new InvalidOperationException($"Font profile {profile}: {label} {actual} != {expected}");}
                Check(AppHeader.Height,48*factor,"header height");Check(AppHeader.Padding.Left,8*factor,"header padding");Check(HeaderLogo.Width,44*factor,"logo");if(Math.Abs(HeaderLogo.ActualWidth-44*factor)>1||Math.Abs(HeaderLogo.ActualHeight-44*factor)>1||Math.Abs(((LineIcon)SettingsButton.Content).ActualWidth-20*factor)>1)throw new InvalidOperationException("Vector size exceeds DPI rounding tolerance");Check(SettingsButton.Width,Math.Max(24,28*factor),"icon button");Check(BrowseButton.MinHeight,Math.Max(24,30*factor),"button height");Check(BrowseButton.Margin.Bottom,12*factor,"field spacing");
                var favorite=FindPath(FavoritesList)??throw new InvalidOperationException("Favorite path not rendered");
                var lines=favorite.VisiblePath.Split('\n');if(lines.Length!=2||!lines[1].StartsWith("...")||!App.DisplayPath(favorite.Value).EndsWith(lines[1][3..],StringComparison.Ordinal)||favorite.ToolTip is not TextBlock pathTip||pathTip.Text!=App.DisplayPath(favorite.Value)||pathTip.TextWrapping!=TextWrapping.Wrap)throw new InvalidOperationException("Favorite prefix/tail or full-path tooltip failed");
                if(Math.Abs(ScanStatus.TranslatePoint(new Point(0,ScanStatus.ActualHeight/2),VersionButton).Y-VersionButton.ActualHeight/2)>1)throw new InvalidOperationException("Footer is not a single aligned row");
                Check(VersionLabel.FontSize,12*factor,"version");Check(ScanStatus.FontSize,12*factor,"status");Check(DetailsSize.FontSize,20*factor,"size readout");
                var reloaded=new ConfigStore(store.BaseDirectory);reloaded.Load();if(reloaded.Config.FontSize!=profile)throw new InvalidOperationException("Font option persistence failed");
                // Refreshing repeatedly must never multiply an already scaled font.
                ApplyTheme();ApplyTheme();Check(VersionLabel.FontSize,12*factor,"stable refresh");Check(AppHeader.Padding.Left,8*factor,"stable spacing");Check(AppHeader.Height,48*factor,"stable header");
                Chart.HoverAt(Chart.PlotCenter);TextScaling.Apply(Chart.HoverPopupContent);
                var popup=((Border)Chart.HoverPopupContent).Child as StackPanel;
                Check(((TextBlock)popup!.Children[0]).FontSize,14*factor,"hover path");Check(((TextBlock)popup.Children[1]).FontSize,20*factor,"hover size");Chart.ClearHover();
                await SnapshotAsync(Path.Combine(output,"font-"+profile+"-radar.png"));
                SetMapMode(true);await SnapshotAsync(Path.Combine(output,"font-"+profile+"-treemap.png"));SetMapMode(false);
                var settings=new SettingsWindow(store){Owner=this};settings.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(settings.FontSize,14*factor,"new settings window");if(settings.PageCount!=5||settings.PageNeedsScroll||settings.RingSliderWidth<120)throw new InvalidOperationException("Settings default page layout is inefficient");Check(settings.MetricControl.MinHeight,30*factor,"new field height");Check(settings.MetricControl.FontSize,14*factor,"new field text");if(settings.MetricControl.ActualHeight+1<30*factor)throw new InvalidOperationException("New field is clipped");SaveVisual((FrameworkElement)settings.Content,Path.Combine(output,"font-"+profile+"-settings.png"));settings.Close();
                var manual=new ManualWindow(true){Owner=this};manual.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                Check(manual.Reader.Document.FontSize,14*factor,"manual body");Check(manual.Reader.Document.PagePadding.Left,0,"manual page spacing");Check(((Border)manual.Reader.Parent).Padding.Left,16*factor,"manual card spacing");
                Check(manual.Reader.Document.Blocks.OfType<Paragraph>().First(p=>p.FontWeight==FontWeights.SemiBold).FontSize,20*factor,"manual heading");
                SaveVisual((FrameworkElement)manual.Content,Path.Combine(output,"font-"+profile+"-manual.png"));manual.Close();
                var dialog=CarbonDialog.Document(this,"Typography","Sample text");dialog.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(((DockPanel)dialog.Content).Children.OfType<TextBox>().Single().FontSize,12*factor,"document dialog");dialog.Close();
                checks.Add(new{profile,factor,density=true,persisted=true,stable=true,radar=true,treemap=true,hover=true,manual=true,dialogs=true});
            }
            store.Config.FontSize="Compact";TextScaling.TestScale=2;ApplyTheme();if(Math.Abs(VersionLabel.FontSize-21.6)>.02)throw new InvalidOperationException("Windows and app font factors do not combine");
            Texts.Use("de");var german=new ManualWindow(true){Owner=this};german.Show();if(!german.PlainText.Contains("In wenigen Minuten loslegen"))throw new InvalidOperationException("German embedded manual missing");german.Close();Texts.Use("en");
            File.WriteAllText(Path.Combine(output,"typography.json"),System.Text.Json.JsonSerializer.Serialize(new{passed=true,checks,windowsScaleCombination=true,appWideDensity=true,manualLanguages=new[]{"en","de"},fontFamilies=new[]{CarbonTheme.UiFont.Source},roles=new[]{12,14,20}},ConfigStore.JsonOptions));
        }
        finally{TextScaling.TestScale=null;store.Config.FontSize="Medium";store.Config.Language="en";store.Save();RefreshLanguageUi();}
    }
}
