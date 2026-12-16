using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public partial class MainWindow
{
    private async Task TestExplorationAsync(string output)
    {
        if(result is null)throw new InvalidOperationException("Missing scan fixture");
        store.Config.Language="en";store.Config.Theme="Light";RefreshLanguageUi();
        if(searchPanel.Visibility!=Visibility.Collapsed||NavigationToolbar.Children.OfType<Button>().Count(b=>b.Visibility==Visibility.Visible)!=3||ViewToolbar.Children.Count!=3)throw new InvalidOperationException("Compact toolbar placement failed");
        if (!FooterActions.Children.Cast<Button>().SequenceEqual(new[] { InstalledAppsButton, EmptyRecycleButton, CollectionButton }) ||
            CollectionButton.IsEnabled || CheckUpdatesButton.Parent != UpdateFooterTools || UpdateFooterTools.Parent != FooterRow)
            throw new InvalidOperationException("Footer action placement or empty collection state failed");
        if (!(FavoritesList.TranslatePoint(new Point(), SidebarScroll).Y < BrowseButton.TranslatePoint(new Point(), SidebarScroll).Y &&
            BrowseButton.TranslatePoint(new Point(), SidebarScroll).Y < DrivesList.TranslatePoint(new Point(), SidebarScroll).Y))
            throw new InvalidOperationException("Choose folder must be between Favorites and Drives");
        if (Grid.GetColumn(FolderDetails) == 2)
        {
            var topLeft = FolderDetails.TranslatePoint(new Point(), DiagramFrame);
            double right = DiagramFrame.ActualWidth - topLeft.X - FolderDetails.ActualWidth;
            double bottom = DiagramFrame.ActualHeight - topLeft.Y - FolderDetails.ActualHeight;
            if (Math.Abs(topLeft.Y - right) > 1 || Math.Abs(bottom - right) > 1)
                throw new InvalidOperationException("The details pane must have equal top, bottom and right insets");
        }
        if (!SystemParameters.HighContrast &&
            FolderDetails.Background is SolidColorBrush detailsFill && Chart.NeutralFill is SolidColorBrush neutralFill &&
            detailsFill.Color.R <= neutralFill.Color.R)
            throw new InvalidOperationException("The details pane must be lighter than the diagram remainder");
        if(explorationButtons.Any(b=>new[]{"Scan speichern","Scan öffnen","Scans vergleichen"}.Contains(b.Label)))throw new InvalidOperationException("Retired archive actions still present");
        searchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(searchPanel.Visibility!=Visibility.Visible)throw new InvalidOperationException("Search icon did not open filters");searchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(searchPanel.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Search icon did not close filters");
        if(ExplorationPanel.Children.Count!=1||searchPanel.Parent!=DiagramToolbar||Grid.GetColumn(searchPanel)!=1||ScanFooter.Children.Count!=1)throw new InvalidOperationException("Redundant path/footer row remains");
        foreach(var theme in new[]{"Light","Dark"})
        {
            store.Config.Theme=theme;ApplyTheme();
            var settingsProbe=new SettingsWindow(store){Owner=this};settingsProbe.Show();
            for(int page=0;page<settingsProbe.PageCount;page++)
            {
                settingsProbe.ShowPageForTest(page);settingsProbe.UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                if(settingsProbe.PageNeedsScroll||!settingsProbe.PageLabelsValid)throw new InvalidOperationException("Default settings page has overflow or invalid labels: "+page);
                SaveVisual((FrameworkElement)settingsProbe.Content,Path.Combine(output,"settings-page-"+page+"-"+theme+".png"));
            }
            settingsProbe.Close();
            var exportWindow=new FileListExportWindow(this,result.Root);exportWindow.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(!exportWindow.SelectedOptions.Recursive||!exportWindow.SelectedOptions.Csv||exportWindow.SelectedOptions.Sha256)throw new InvalidOperationException("Export defaults invalid");
            if(exportWindow.BodyNeedsScroll)throw new InvalidOperationException("Default export dialog unnecessarily scrolls");
            if(exportWindow.DepthEnabled||!exportWindow.DepthAligned||exportWindow.SelectedPreset!=1)throw new InvalidOperationException("Export initial depth or preset state invalid");
            exportWindow.SetScopeForTest(2);if(!exportWindow.DepthEnabled||exportWindow.SelectedOptions.MaximumDepth!=2)throw new InvalidOperationException("Limited depth did not enable input");
            exportWindow.SetScopeForTest(0);if(exportWindow.DepthEnabled)throw new InvalidOperationException("Direct scope left depth enabled");exportWindow.SetScopeForTest(1);
            exportWindow.SetFieldForTest("Audio-/Video-Metadaten",true);if(exportWindow.SelectedPreset!=3||!exportWindow.SelectedOptions.Media||!exportWindow.EffortText.Contains("format",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Manual media choice not Custom or effort missing");
            SaveVisual((FrameworkElement)exportWindow.Content,Path.Combine(output,"export-custom-"+theme+".png"));
            exportWindow.SelectPresetForTest(2);if(exportWindow.SelectedOptions.Media||exportWindow.SelectedOptions.Sha256||!exportWindow.SelectedOptions.Created)throw new InvalidOperationException("Extended preset did not reset custom fields");
            exportWindow.SetFieldForTest("SHA-256-Prüfsummen",true);if(exportWindow.SelectedPreset!=3||!exportWindow.EffortText.Contains("SHA-256"))throw new InvalidOperationException("Manual hash choice not Custom or effort missing");
            exportWindow.SelectPresetForTest(0);if(exportWindow.SelectedOptions.Extension||exportWindow.SelectedOptions.Sha256||!exportWindow.SelectedOptions.Size)throw new InvalidOperationException("Basic preset reset invalid");exportWindow.SelectPresetForTest(1);
            UpdateLayout();SaveVisual((FrameworkElement)exportWindow.Content,Path.Combine(output,"export-options-"+theme+".png"));exportWindow.Close();
        }
        store.Config.Theme="Light";ApplyTheme();
        var original=result;var originalView=view!;
        SetMapMode(true);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
        if(!Chart.IsTreemap||Chart.Tiles.Count==0||mapRefresh.Visibility!=Visibility.Visible||ViewToolbar.Children[2]!=mapRefresh||mapRefresh.Opacity!=.6)throw new InvalidOperationException("Treemap switch failed");
        var tile=Chart.Tiles.First(t=>!t.Remainder);var point=new Point(tile.Bounds.X+tile.Bounds.Width/2,tile.Bounds.Y+Math.Min(10,tile.Bounds.Height/2));
        Chart.HoverAt(point);if(Chart.HoveredNode!=tile.Node||!Chart.HoverPopupOpen||Chart.PopupPath!=tile.Node.FullPath)throw new InvalidOperationException("Treemap hover failed");
        SaveVisual(Chart.HoverPopupContent,Path.Combine(output,"treemap-tooltip.png"));Chart.ClearHover();UpdateFolderDetails(result.Root);
        await SnapshotAsync(Path.Combine(output,"treemap-light.png"));
        store.Config.Theme="Dark";ApplyTheme();await SnapshotAsync(Path.Combine(output,"treemap-dark.png"));store.Config.Theme="Light";ApplyTheme();
        Chart.ActivateAt(point);if(view!=tile.Node)throw new InvalidOperationException("Treemap navigation failed");ShowView(originalView);
        var branch=result.Root.Children.First(n=>n.IsDirectory&&n.Children.Any(c=>c.IsDirectory));UpdateFolderDetails(result.Root);expandedFolders.Add(branch);folderDetailsCache.Clear();UpdateFolderDetails(result.Root);
        if(!FolderDetailsList.Items.Cast<FolderDetail>().Any(r=>r.Depth==1&&r.Node.Parent==branch))throw new InvalidOperationException("Expandable list failed");
        await SnapshotAsync(Path.Combine(output,"expanded-folders.png"));expandedFolders.Clear();folderDetailsCache.Clear();
        double chartHeight=Chart.ActualHeight;SetSearchVisible(true);searchBox.Text="Notes *.txt";minimumBox.Text="0.01";ApplySearch();UpdateLayout();
        if(Math.Abs(Chart.ActualHeight-chartHeight)>1||Math.Abs(searchBox.TranslatePoint(new Point(0,searchBox.ActualHeight/2),UpButton).Y-UpButton.ActualHeight/2)>1||Math.Abs(searchReset.TranslatePoint(new Point(0,searchReset.ActualHeight/2),UpButton).Y-UpButton.ActualHeight/2)>1)throw new InvalidOperationException("Inline filters consumed chart space or are misaligned");
        if(FolderDetailsList.Items.Cast<FolderDetail>().Count()!=1||!FolderDetailsList.Items.Cast<FolderDetail>().Single().Node.Name.Contains("Notes"))throw new InvalidOperationException("Search UI failed");
        await SnapshotAsync(Path.Combine(output,"search-results.png"));searchBox.Clear();minimumBox.Clear();SetSearchVisible(false);ApplySearch();
        string archive=Path.Combine(output,"test-scan.diskmap");ScanArchive.Save(archive,result,capturedAt,scanExact);var loaded=ScanArchive.Load(archive);DisplaySnapshot(loaded);
        if(!archiveView||snapshotLabel.Text.Length==0)throw new InvalidOperationException("Saved scan read-only status failed");
        var beforeCount=collection.Count;AddToCollection(branch);if(collection.Count!=beforeCount)throw new InvalidOperationException("Archive allowed destructive queueing");
        await SnapshotAsync(Path.Combine(output,"saved-scan.png"));
        await StartScanAsync(original.Root.FullPath);if(archiveView)throw new InvalidOperationException("Fresh scan still read-only");
        branch=result!.Root.Children.First(n=>n.Name=="Projects");var nested=branch.Children.First(n=>n.IsDirectory);AddToCollection(nested);AddToCollection(branch);AddToCollection(nested);
        if(collection.Count!=1||collection[0]!=branch||!CollectionButton.IsEnabled)throw new InvalidOperationException("Collector double counted nested entries");
        var collector=new CollectionWindow(this,collection,store.Config.SizeMetric,()=>Task.CompletedTask);collector.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);SaveVisual((FrameworkElement)collector.Content,Path.Combine(output,"collection.png"));collector.Close();collection.Clear();
        if(CollectionButton.IsEnabled)throw new InvalidOperationException("Empty cleanup collection remained enabled");
        try{CollectionWindow.Validate(result.Root);throw new InvalidOperationException("Root delete accepted");}catch(IOException){}
        var file=result.Root.Descendants().First(n=>n.Name=="Notes.txt");var preview=new FileDetailsWindow(this,file);preview.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);if(preview.PreviewKind!="text")throw new InvalidOperationException("Text preview failed");SaveVisual((FrameworkElement)preview.Content,Path.Combine(output,"file-preview.png"));preview.Close();
        var png=Path.Combine(output,"preview-input.png");var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(160,100,96,96,System.Windows.Media.PixelFormats.Pbgra32);var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle(CarbonTheme.Brush("AccentBrush"),null,new Rect(0,0,160,100));bitmap.Render(visual);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using(var image=File.Create(png))encoder.Save(image);var imageNode=new ScanNode("preview-input.png",false,path:png);var imagePreview=new FileDetailsWindow(this,imageNode);imagePreview.Show();if(imagePreview.PreviewKind!="image")throw new InvalidOperationException("Image preview failed");imagePreview.Close();
        var changes=ScanArchive.Compare(loaded.Result.Root,result.Root,store.Config.SizeMetric);if(changes.Count!=0)throw new InvalidOperationException("Identical scan differs");
        store.Config.CacheLastScan=true;await SaveStartupCacheAsync();var cache=ScanArchive.Load(CachePath,store.BaseDirectory);if(cache.Result.Root.FullPath!=result.Root.FullPath)throw new InvalidOperationException("Portable scan cache failed");store.Config.CacheLastScan=false;
        var restoredResult=result;var drivePath=Path.GetPathRoot(result.Root.FullPath)!;result=new(new ScanNode(drivePath,true,path:drivePath),[],0,false,TimeSpan.Zero);if(!StorageBalance().Contains(Texts.T("Speicherbilanz (gesamtes Laufwerk)")))throw new InvalidOperationException("Whole-drive reconciliation missing");result=restoredResult;
        SetMapMode(false);ShowView(result.Root);if(Chart.IsTreemap||mapRefresh.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Radar default restoration failed");
        foreach(var language in Texts.Languages){Texts.Use(language);foreach(var (_,label) in explorationButtons)if(language!="de"&&Texts.T(label)==label&&label!="Radaransicht")throw new InvalidOperationException("Feature translation missing: "+label);}
        Texts.Use(store.Config.Language);RefreshExplorationLanguage();
    }
}
