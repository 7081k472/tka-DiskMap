using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public partial class MainWindow
{
    private bool archiveView;
    private DateTimeOffset capturedAt=DateTimeOffset.Now;
    private bool scanExact;
    private readonly HashSet<ScanNode> expandedFolders=[];
    private readonly List<ScanNode> collection=[];
    private readonly TextBox searchBox=new(){MinWidth=0,MinHeight=30,Height=30,Padding=new(6,0,6,0),VerticalContentAlignment=VerticalAlignment.Center};
    private readonly TextBox minimumBox=new(){MinWidth=0,MinHeight=30,Height=30,Padding=new(6,0,6,0),VerticalContentAlignment=VerticalAlignment.Center};
    private readonly Border searchPanel=new(){Margin=new(4,0,4,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
    private readonly TextBlock collectionLabel=new();
    private readonly TextBlock snapshotLabel=new(){FontSize=12,TextWrapping=TextWrapping.Wrap};
    private readonly List<(Button Button,string Label)> explorationButtons=[];
    private readonly List<(TextBlock Text,Control Control,string Label)> filterLabels=[];
    private Button radarButton=null!,mapButton=null!,mapRefresh=null!,collectionButton=null!,searchButton=null!;
    private SearchOptions CurrentSearch=>new(searchBox.Text,SearchOptions.TryMinimumMegabytes(minimumBox.Text,CultureInfo.CurrentCulture,out var bytes)?bytes:0);
    private Button searchReset=null!;
    private readonly ColumnDefinition minimumColumn=new();
    private string CachePath=>Path.Combine(store.BaseDirectory,"Data","last-scan.diskmap");

    private Button FeatureButton(string label,string icon,Action action,bool grouped=true)
    {
        var b=new Button{Style=(Style)FindResource(grouped?"ToolbarIconButton":"IconButton"),Margin=new(4,0,0,0),Content=new LineIcon{Kind=icon,Width=20,Height=20}};
        b.ToolTip=Texts.T(label);AutomationProperties.SetName(b,Texts.T(label));b.Click+=(_,_)=>action();explorationButtons.Add((b,label));return b;
    }
    private void InitializeExploration()
    {
        radarButton=FeatureButton("Radaransicht","radar",()=>SetMapMode(false));mapButton=FeatureButton("Rechteckansicht","treemap",()=>SetMapMode(true));
        mapRefresh=FeatureButton("Aktuellen Ordner neu scannen (F5)","refresh",()=>_=RefreshCurrentAsync());mapRefresh.Visibility=Visibility.Collapsed;
        collectionButton=FeatureButton("Aufräumsammlung","collection",ShowCollection,false);
        searchButton=FeatureButton("Suche & Filter","search",()=>SetSearchVisible(searchPanel.Visibility!=Visibility.Visible));
        NavigationToolbar.Children.Insert(NavigationToolbar.Children.IndexOf(CancelButton),searchButton);
        mapRefresh.Opacity=.6;((LineIcon)mapRefresh.Content).SetResourceReference(LineIcon.StrokeProperty,"MutedBrush");
        foreach(var button in new[]{radarButton,mapButton,mapRefresh})
        {
            button.Style=(Style)FindResource("HeaderIconButton");
            ViewToolbar.Children.Add(button);
        }
        radarButton.Margin=new Thickness(0);
        collectionButton.Style=(Style)FindResource("QuietButton");collectionButton.Margin=new Thickness(0,0,0,4);collectionButton.MinHeight=30;
        var collectionContent=new StackPanel{Orientation=Orientation.Horizontal};
        var collectionIcon=(LineIcon)collectionButton.Content;collectionButton.Content=null;collectionIcon.Margin=new Thickness(0,0,8,0);collectionContent.Children.Add(collectionIcon);collectionContent.Children.Add(collectionLabel);collectionButton.Content=collectionContent;
        SidebarActions.Children.Insert(0,collectionButton);
        var filters=new Grid();filters.ColumnDefinitions.Add(new ColumnDefinition());filters.ColumnDefinitions.Add(minimumColumn);filters.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        void Field(string label,TextBox control,int column)
        {
            var box=new Grid{Margin=new(0,0,4,0)};Grid.SetColumn(box,column);box.Children.Add(control);
            var text=new TextBlock{Text=Texts.T(label),FontSize=12,Margin=new(8,0,4,0),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,IsHitTestVisible=false};
            text.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
            var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));
            var empty=new DataTrigger{Binding=new System.Windows.Data.Binding("Text"){Source=control},Value=""};empty.Setters.Add(new Setter(VisibilityProperty,Visibility.Visible));style.Triggers.Add(empty);text.Style=style;
            box.Children.Add(text);filterLabels.Add((text,control,label));control.ToolTip=Texts.T(label);AutomationProperties.SetName(control,Texts.T(label));filters.Children.Add(box);
        }
        Field("Name, Pfad, Dateiendung",searchBox,0);Field("Mindestgröße (Megabyte)",minimumBox,1);
        searchReset=FeatureButton("Suche zurücksetzen","close",()=>{searchBox.Clear();minimumBox.Clear();},false);searchReset.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(searchReset,2);filters.Children.Add(searchReset);
        searchPanel.Child=filters;Grid.SetColumn(searchPanel,1);DiagramToolbar.Children.Add(searchPanel);
        searchPanel.SizeChanged+=(_,_)=>UpdateSearchLayout();
        searchBox.TextChanged+=(_,_)=>ScheduleSearch();minimumBox.TextChanged+=(_,_)=>ScheduleSearch();
        snapshotLabel.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
        FolderDetailsList.PreviewMouseRightButtonUp+=(_,e)=>{if(FindItem<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is FolderDetail row){ShowNodeMenu(row.Node);e.Handled=true;}};
        
        SetMapMode(false);RefreshExplorationLanguage();
    }
    private void UpdateSearchLayout()
    {
        minimumColumn.Width=new GridLength(Math.Max(40,Math.Min(160,searchPanel.ActualWidth*.43)));
    }
    private void SetSearchVisible(bool visible)
    {
        searchPanel.Visibility=visible?Visibility.Visible:Visibility.Collapsed;TextScaling.Apply(searchPanel);UpdateSearchButton();
        if(visible)_=Dispatcher.BeginInvoke(()=>searchBox.Focus());
    }
    private void UpdateSearchButton()
    {
        bool selected=searchPanel.Visibility==Visibility.Visible||CurrentSearch.Active;
        ((LineIcon)searchButton.Content).IsActive=selected;
        searchButton.SetResourceReference(ForegroundProperty,selected?"AccentTextBrush":"MutedBrush");
        searchButton.SetResourceReference(BackgroundProperty,selected?"AccentSoftBrush":"ClearBrush");
        AutomationProperties.SetItemStatus(searchButton,selected?Texts.T("Ausgewählt"):"");
    }
    private readonly System.Windows.Threading.DispatcherTimer searchTimer=new(){Interval=TimeSpan.FromMilliseconds(180)};
    private void ScheduleSearch(){searchTimer.Stop();searchTimer.Tick-=SearchTick;searchTimer.Tick+=SearchTick;searchTimer.Start();}
    private void SearchTick(object? sender,EventArgs e){searchTimer.Stop();ApplySearch();}
    private void ApplySearch()
    {
        UpdateSearchButton();if(view is null)return;
        minimumBox.SetResourceReference(BorderBrushProperty,SearchOptions.TryMinimumMegabytes(minimumBox.Text,CultureInfo.CurrentCulture,out _)?"BorderBrush":"ErrorBrush");
        var options=CurrentSearch;
        if(!options.Active){Chart.SetSearchMatches(null);if(detailsNode is not null)UpdateFolderDetails(detailsNode);return;}
        var matches=options.Find(view,store.Config.SizeMetric);Chart.SetSearchMatches(matches);
        DetailsHeading.Text=Texts.F("Suchergebnisse: {0:N0}",matches.Count);
        long total=view.Bytes(store.Config.SizeMetric);
        FolderDetailsList.ItemsSource=matches.Select(node=>MakeDetail(node,total,0,true)).ToArray();
        DetailsEmpty.Text=Texts.T("Treffer werden hervorgehoben; Gesamtgrößen bleiben unverändert.");DirectFilesHint.Visibility=Visibility.Collapsed;
    }
    private FolderDetail MakeDetail(ScanNode node,long total,int depth=0,bool search=false)=>new(node,SizeText.Format(node.Bytes(store.Config.SizeMetric)),CarbonTheme.Brush(Chart.ColorKey(node)),total>0?Math.Clamp(node.Bytes(store.Config.SizeMetric)*100d/total,0,100):0){Depth=depth,Expanded=expandedFolders.Contains(node),SearchResult=search};
    private FolderDetail[] TreeDetails(ScanNode folder)
    {
        var rows=new List<FolderDetail>();long total=folder.Bytes(store.Config.SizeMetric);
        var pending=new Stack<(ScanNode Node,int Depth)>();
        void Push(ScanNode n,int depth){foreach(var child in DetailEntries.Sorted(n,store.Config.SizeMetric).Reverse())pending.Push((child,depth));}
        Push(folder,0);
        while(pending.TryPop(out var item)){rows.Add(MakeDetail(item.Node,total,item.Depth));if(expandedFolders.Contains(item.Node)&&item.Depth<64&&!item.Node.IsReparsePoint)Push(item.Node,item.Depth+1);}
        return rows.ToArray();
    }
    private void DetailExpand_Click(object sender,RoutedEventArgs e)
    {
        if(sender is Button{DataContext:FolderDetail row}){if(!expandedFolders.Add(row.Node))expandedFolders.Remove(row.Node);folderDetailsCache.Clear();if(detailsNode is not null)UpdateFolderDetails(detailsNode);e.Handled=true;}
    }
    private void SetMapMode(bool treemap)
    {
        ((LineIcon)radarButton.Content).IsActive=!treemap;
        ((LineIcon)mapButton.Content).IsActive=treemap;
        Chart.SetTreemap(treemap);mapRefresh.Visibility=treemap?Visibility.Visible:Visibility.Collapsed;
        radarButton.SetResourceReference(BackgroundProperty,treemap?"ClearBrush":"SurfaceBrush");mapButton.SetResourceReference(BackgroundProperty,treemap?"SurfaceBrush":"ClearBrush");
        radarButton.SetResourceReference(ForegroundProperty,treemap?"HeaderInkBrush":"AccentTextBrush");
        mapButton.SetResourceReference(ForegroundProperty,treemap?"AccentTextBrush":"HeaderInkBrush");
        AutomationProperties.SetItemStatus(radarButton,Texts.T(treemap?"":"Ausgewählt"));AutomationProperties.SetItemStatus(mapButton,Texts.T(treemap?"Ausgewählt":""));
        if(view is not null)ShowView(view);
    }
    private void RefreshExplorationLanguage()
    {
        foreach(var (button,label) in explorationButtons){button.ToolTip=Texts.T(label);AutomationProperties.SetName(button,Texts.T(label));}
        foreach(var (text,control,label) in filterLabels){text.Text=Texts.T(label);control.ToolTip=Texts.T(label);AutomationProperties.SetName(control,Texts.T(label));}
        collectionLabel.Text=Texts.T("Aufräumsammlung");
        UpdateSearchButton();UpdateSnapshotLabel();
    }
    private void UpdateSnapshotLabel()
    {
        snapshotLabel.Text=archiveView?Texts.F("Gespeicherter Scan · {0} · schreibgeschützt bis zum Neuscan",capturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")):"";
        ScanStatus.Tag=string.Join("\n",new[]{view?.FullPath,snapshotLabel.Text}.Where(text=>!string.IsNullOrEmpty(text)));
    }
    private void DisplaySnapshot(ScanSnapshot snapshot)
    {
        result=snapshot.Result;capturedAt=snapshot.Captured;scanExact=snapshot.ExactAllocation;archiveView=true;lastScanPath=result.Root.FullPath;allDrives=false;history.Clear();expandedFolders.Clear();ShowView(result.Root);UpdateScanSummary();UpdateSnapshotLabel();ScanStatus.Text=Texts.T("Gespeicherter Scan geladen");
    }
    internal async Task StartWithCacheAsync(string path)
    {
        if(store.Config.CacheLastScan&&File.Exists(CachePath))
        {
            try{var cached=await Task.Run(()=>ScanArchive.Load(CachePath,store.BaseDirectory));if(string.Equals(cached.Result.Root.FullPath,store.ResolvePath(path),StringComparison.OrdinalIgnoreCase))DisplaySnapshot(cached);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException){ScanStatus.Text=Texts.T("Gespeicherter Scan konnte nicht geladen werden.");}
        }
        await StartScanAsync(path);
    }
    internal async Task RestoreLastScanAsync()
    {
        try{if(File.Exists(CachePath)){var cached=await Task.Run(()=>ScanArchive.Load(CachePath,store.BaseDirectory));DisplaySnapshot(cached);await StartScanAsync(cached.Result.Root.FullPath);}}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException){ScanStatus.Text=Texts.T("Gespeicherter Scan konnte nicht geladen werden.");}
    }
    private async Task SaveStartupCacheAsync()
    {
        if(!store.Config.CacheLastScan||result is null||result.Cancelled||allDrives||archiveView)return;
        try{Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);await Task.Run(()=>ScanArchive.Save(CachePath,result,capturedAt,scanExact,store.BaseDirectory));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){ScanStatus.Text=Texts.T("Scan beendet · Schnellstart konnte nicht gespeichert werden.");}
    }
    private string StorageBalance()
    {
        if(result is null||!IsDriveRoot(result.Root.FullPath))return "";
        try
        {
            var drive=new DriveInfo(result.Root.FullPath);long used=drive.TotalSize-drive.TotalFreeSpace;long scanned=result.Root.AllocatedBytes;long difference=used-scanned;
            return "\n\n"+Texts.T("Speicherbilanz (gesamtes Laufwerk)")+"\n"+Texts.F("Belegt: {0} · Erfasst auf Datenträger: {1}",SizeText.Format(used),SizeText.Format(scanned))+"\n"+(difference>=0?Texts.F("Nicht zugeordnet: {0}",SizeText.Format(difference)):Texts.F("Erfasste Summe über Laufwerksbelegung: {0}",SizeText.Format(-difference)))+"\n"+Texts.T("Differenzen können durch Zugriffsrechte, Dateisystem-Metadaten, Hardlinks, Schattenkopien und Schätzungen entstehen. Dies ist keine Angabe löschbaren Speichers.");
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){return "";}
    }
    private void AddToCollection(ScanNode node)
    {
        if(archiveView||node.IsScanRoot||IsDriveRoot(node.FullPath))return;
        if(collection.Any(n=>IsSameOrBelow(node.FullPath,n.FullPath)))return;
        collection.RemoveAll(n=>IsSameOrBelow(n.FullPath,node.FullPath));collection.Add(node);
        collectionButton.ToolTip=Texts.F("Aufräumsammlung: {0:N0} Einträge",collection.Count);ScanStatus.Text=Texts.T("Zur Aufräumsammlung hinzugefügt");
    }
    private static bool IsSameOrBelow(string path,string parent)=>string.Equals(path,parent,StringComparison.OrdinalIgnoreCase)||path.StartsWith(Path.TrimEndingDirectorySeparator(parent)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    private void ShowCollection(){if(scanning)return;new CollectionWindow(this,collection,store.Config.SizeMetric,async()=>
    {
        // Re-read only the active scan root after confirmed actions.
        if(lastScanPath is not null)await StartScanAsync(lastScanPath);
    }).ShowDialog();}
    private void ShowFileDetails(ScanNode node)=>new FileDetailsWindow(this,node).ShowDialog();
}
