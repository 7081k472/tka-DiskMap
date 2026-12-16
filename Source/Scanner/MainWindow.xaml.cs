using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Scanner.Core;
using Scanner.Services;
using Scanner.Design;

namespace Scanner;

public partial class MainWindow : Window
{
    private readonly ConfigStore store;
    private readonly SemaphoreSlim scanGate = new(1, 1);
    private CancellationTokenSource? scanCancellation;
    private ScanResult? result;
    private ScanNode? view;
    private readonly Stack<ScanNode> history = new();
    private bool ready, scanning, closed;
    private int requestId;
    private List<DriveChoice> drives = [];
    private string? lastScanPath;
    private bool allDrives;
    private bool cancelledRefresh;
    private ScanNode? detailsNode;
    private readonly Dictionary<ScanNode, FolderDetail[]> folderDetailsCache = new();
    public MainWindow(ConfigStore config)
    {
        store = config; InitializeComponent(); CarbonTheme.StyleWindow(this); VersionLabel.Text=BuildInfo.Display;
        // Session adjustments never change the next launch's horizontal layout.
        var statusTip=new System.Windows.Data.MultiBinding{StringFormat="{0}\n{1}"};statusTip.Bindings.Add(new System.Windows.Data.Binding("Text"){Source=ScanStatus});statusTip.Bindings.Add(new System.Windows.Data.Binding("Tag"){Source=ScanStatus});System.Windows.Data.BindingOperations.SetBinding(ScanStatus,FrameworkElement.ToolTipProperty,statusTip);
        InitializeExploration();
        ApplyTheme(); RefreshFavorites();
        Chart.Activated += node => { if (node.IsDirectory && !node.IsReparsePoint) Navigate(node); else SelectNode(node); };
        Chart.CenterActivated += async () => await RefreshCurrentAsync();
        Chart.ContextRequested += ShowNodeMenu;
        Chart.Hovered += node =>
        {
            if(node is not null&&!CurrentSearch.Active)UpdateFolderDetails(node);
            DetailsHeader.Background=node is null?Brushes.Transparent:CarbonTheme.Brush("AccentSoftBrush");
        };
        SidebarSplitter.MouseDoubleClick += (_,_)=>SidebarColumn.Width=new GridLength(StartupSidebarWidth);
        SidebarSplitter.PreviewKeyDown += (_,e)=> {if(e.Key==Key.Home){SidebarColumn.Width=new GridLength(StartupSidebarWidth);e.Handled=true;}};
        SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
        SystemParameters.StaticPropertyChanged += SystemParametersChanged;
        FavoritesList.PreviewMouseRightButtonDown += Favorite_RightClick;
        DetailsSplitter.DragCompleted += (_, _) => requestedDetailsWidth = DetailsColumn.Width.Value;
        DetailsSplitter.PreviewKeyUp += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right)
                requestedDetailsWidth = DetailsColumn.Width.Value;
        };
        DetailsSplitter.MouseDoubleClick += (_, _) =>
        {
            requestedDetailsWidth = DefaultDetailsWidth;
            ArrangeWorkspace(ChartWorkspace.ActualWidth);
        };
        SourceInitialized += (_, _) => SetNativeTheme();
        Closing += Window_Closing;
        FooterRow.SizeChanged+=(_,_)=>UpdateFooterLayout();StatusInfoGroup.SizeChanged+=(_,_)=>UpdateFooterLayout();UpdateFooterTools.SizeChanged+=(_,_)=>UpdateFooterLayout();IssuesButton.SizeChanged+=(_,_)=>UpdateFooterLayout();IssuesButton.IsVisibleChanged+=(_,_)=>UpdateFooterLayout();
        Loaded += async (_, _) =>
        {
            ApplyStartupLayout();
            await LoadDrivesAsync();
            if (store.LoadError is not null && !((App)Application.Current).IsTest)
                CarbonDialog.Show(this, Scanner.Core.Texts.T("Die Konfigurationsdatei konnte nicht gelesen werden. Es gelten zunächst die Standardeinstellungen. Die vorhandene Datei wird erst bei einer Einstellungsänderung ersetzt.\n\n") + store.LoadError, Scanner.Core.Texts.T("Konfiguration"), MessageBoxButton.OK, MessageBoxImage.Information);
        };
        ready = true;
    }

    internal string? CurrentScanPath=>result?.Root.FullPath;
    private async Task LoadDrivesAsync()
    {
        drives = App.Current is App { DemoScreenshots: true }
            ? [new DriveChoice(@"C:\", "C: (Example drive)", 512L << 30, 280L << 30, DriveType.Fixed)]
            : await Task.Run(() => DriveInfo.GetDrives().Select(d =>
        {
            try { return d.IsReady ? new DriveChoice(d.RootDirectory.FullName, string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.Name.TrimEnd('\\') : $"{d.Name.TrimEnd('\\')} ({d.VolumeLabel})", d.TotalSize, d.AvailableFreeSpace, d.DriveType) : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }).OfType<DriveChoice>().ToList());
        if (!closed) DrivesList.ItemsSource = drives;
    }

    public async Task StartScanAsync(string path, bool scanAll = false, ScanNode? refreshNode = null)
    {
        int id = ++requestId; scanCancellation?.Cancel();
        await scanGate.WaitAsync();
        if (closed || id != requestId) { scanGate.Release(); return; }
        scanning = true; scanCancellation = new(); var token = scanCancellation.Token;
        CancelButton.Visibility = ScanProgressBar.Visibility = Visibility.Visible;
        BrowseButton.IsEnabled = false;
        FavoriteButton.IsEnabled = false;
        Chart.IsEnabled = false;
        ScanStatus.Text = Texts.T("Ordner werden gelesen …");
        IssuesButton.Visibility = Visibility.Collapsed;
        try
        {
            if (!scanAll) path = store.ResolvePath(path);
            var reporter = new Progress<ScanProgress>(p =>
            {
                if (!closed && id == requestId)
                    ScanStatus.Text = Texts.F("{0:N0} Dateien · {1:N0} Ordner · {2} gelesen", p.Files, p.Folders, SizeText.Format(p.LogicalBytes));
            });
            bool exactAllocation = store.Config.ExactAllocation;
            var scanDrives = drives.ToArray();
            var newResult = await Task.Run(() =>
            {
                if (!scanAll) return new DiskScanner(new WindowsAllocationProvider(exactAllocation)).Scan(path, reporter, token);
                var watch = Stopwatch.StartNew(); var combined = new ScanNode(Scanner.Core.Texts.T("Dieser PC"), true, path: "");
                var issues = new List<ScanIssue>(); long links = 0;
                foreach (var drive in scanDrives.Where(d => d.Type is DriveType.Fixed or DriveType.Removable))
                {
                    if (token.IsCancellationRequested) break;
                    try
                    {
                        var scanned = new DiskScanner(new WindowsAllocationProvider(exactAllocation)).Scan(drive.Path, reporter, token);
                        scanned.Root.Parent = combined; combined.Children.Add(scanned.Root);
                        combined.LogicalBytes = ScanNode.Add(combined.LogicalBytes, scanned.Root.LogicalBytes);
                        combined.AllocatedBytes = ScanNode.Add(combined.AllocatedBytes, scanned.Root.AllocatedBytes);
                        combined.FileCount = ScanNode.Add(combined.FileCount, scanned.Root.FileCount);
                        combined.FolderCount = ScanNode.Add(combined.FolderCount, scanned.Root.FolderCount);
                        combined.EstimatedFileCount += scanned.Root.EstimatedFileCount;
                        combined.Incomplete |= scanned.Root.Incomplete; issues.AddRange(scanned.Issues); links += scanned.SkippedLinks;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { issues.Add(new(drive.Path, ex.Message)); combined.Incomplete = true; }
                }
                combined.Incomplete |= token.IsCancellationRequested;
                return new ScanResult(combined, issues, links, token.IsCancellationRequested, watch.Elapsed);
            });
            if (closed || id != requestId) return;
            if (refreshNode is not null && result is not null)
            {
                if (newResult.Cancelled) { cancelledRefresh=true;UpdateScanSummary();return; }
                result = ScanTree.Refresh(result, refreshNode, newResult);
                ShowView(view ?? refreshNode);
            }
            else
            {
                result = newResult; lastScanPath = scanAll ? null : Path.GetFullPath(path); allDrives = scanAll;
                history.Clear(); ShowView(newResult.Root);
            }
            archiveView=archiveView&&refreshNode is not null&&refreshNode!=result.Root;if(!archiveView)capturedAt=DateTimeOffset.Now;scanExact=exactAllocation;UpdateSnapshotLabel();
            cancelledRefresh=false;UpdateScanSummary();await SaveStartupCacheAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            if (((App)Application.Current).IsTest) throw;
            if (id == requestId && !closed) { ScanStatus.Text = Texts.T("Der Ordner konnte nicht untersucht werden."); ShowError(ex.Message); }
        }
        finally
        {
            if (!closed && id == requestId)
            {
                CancelButton.Visibility = ScanProgressBar.Visibility = Visibility.Collapsed;
                BrowseButton.IsEnabled = true;
                Chart.IsEnabled = true;
                FavoriteButton.IsEnabled = view is not null&&!string.IsNullOrEmpty(view.FullPath);
            }
            scanning = false; scanCancellation.Dispose(); scanCancellation = null; scanGate.Release();
        }
    }

    private void ShowView(ScanNode node)
    {
        view = node;
        folderDetailsCache.Clear();
        UpButton.IsEnabled = node.Parent is not null;
        FavoriteButton.IsEnabled = !string.IsNullOrEmpty(node.FullPath);
        UpdateFavoriteIcon();
        Chart.SelectedNode = null; Chart.SetData(node, store.Config.SizeMetric, store.Config.RingLevels, store.Config.SortBy);

        UpdateFolderDetails(node);ApplySearch();UpdateFooterLayout();UpdateSnapshotLabel();
    }

    private void UpdateFolderDetails(ScanNode node)
    {
        var folder=node.IsDirectory?node:node.Parent;
        if(folder is null)return;
        if(CurrentSearch.Active){detailsNode=folder;ApplySearch();return;}
        detailsNode=folder;
        string fullPath=string.IsNullOrEmpty(folder.FullPath)?Texts.T("Dieser PC"):folder.FullPath;
        DetailsPath.Text=string.IsNullOrEmpty(folder.FullPath)?Texts.T("Dieser PC"):folder.Name;
        DetailsPath.ToolTip=fullPath;
        System.Windows.Automation.AutomationProperties.SetHelpText(DetailsPath,fullPath);
        DetailsSize.Text=SizeText.Format(folder.Bytes(store.Config.SizeMetric));
        DetailsColorMarker.Background=CarbonTheme.Brush(Chart.ColorKey(folder));
        bool files=DetailEntries.ShowsFiles(folder);
        DetailsHeading.Text=Texts.T(files?"Dateien":"Unterordner");
        System.Windows.Automation.AutomationProperties.SetName(FolderDetailsList,DetailsHeading.Text);
        if(!folderDetailsCache.TryGetValue(folder,out var rows))
        {
            long total=folder.Bytes(store.Config.SizeMetric);
            rows=TreeDetails(folder);
            folderDetailsCache[folder]=rows;
        }
        FolderDetailsList.ItemsSource=rows;
        DetailsEmpty.Text=Texts.T(rows.Length==0?"Ordner ist leer":files?"Enter oder Doppelklick für Dateiaktionen":"Enter oder Doppelklick zum Öffnen");
        DetailsEmpty.Visibility=Visibility.Visible;
        long directBytes=folder.Children.Where(n=>!n.IsDirectory).Aggregate(0L,(sum,n)=>ScanNode.Add(sum,n.Bytes(store.Config.SizeMetric)));
        DirectFilesHint.Text=Texts.F("Dateien direkt im Ordner: {0}",SizeText.Format(directBytes));
        DirectFilesHint.Visibility=!files&&directBytes>0?Visibility.Visible:Visibility.Collapsed;
    }
    private void DetailRow_Enter(object sender,MouseEventArgs e)=>HighlightDetail(sender);
    private void DetailRow_Leave(object sender,MouseEventArgs e)=>Chart.HighlightLinked(null);
    private void DetailRow_Focus(object sender,KeyboardFocusChangedEventArgs e)=>HighlightDetail(sender);
    private void DetailRow_Blur(object sender,KeyboardFocusChangedEventArgs e)=>Chart.HighlightLinked(null);
    private void HighlightDetail(object sender)
    {
        if(sender is ListBoxItem{DataContext:FolderDetail row})Chart.HighlightLinked(row.Node.IsDirectory?row.Node:null);
    }
    private void FolderDetails_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if(FindItem<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is FolderDetail row)ActivateDetail(row.Node);
    }
    private void FolderDetails_KeyDown(object sender, KeyEventArgs e)
    {
        if(e.Key is Key.Right or Key.Left && FolderDetailsList.SelectedItem is FolderDetail expandable && expandable.Node.IsDirectory){if(e.Key==Key.Right)expandedFolders.Add(expandable.Node);else expandedFolders.Remove(expandable.Node);folderDetailsCache.Clear();if(detailsNode is not null)UpdateFolderDetails(detailsNode);e.Handled=true;}
        else if(e.Key==Key.Enter&&FolderDetailsList.SelectedItem is FolderDetail row){ActivateDetail(row.Node);e.Handled=true;}
        else if((e.Key==Key.Apps||e.Key==Key.F10&&Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))&&FolderDetailsList.SelectedItem is FolderDetail selected){ShowNodeMenu(selected.Node);e.Handled=true;}
        else if(e.Key==Key.Back&&view?.Parent is { } parent){Navigate(parent);e.Handled=true;}
    }
    private void ActivateDetail(ScanNode node)
    {
        if(node.IsDirectory){if(!node.IsReparsePoint)Navigate(node);}
        else ShowNodeMenu(node);
    }
    private void ChartWorkspace_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeWorkspace(e.NewSize.Width);
    private void UpdateFooterLayout()
    {
        if(FooterRow is null||FooterRow.ActualWidth<=0)return;
        double width=FooterRow.ActualWidth;
        UpdateFooterTools.MaxWidth=Math.Max(1,width-FooterActions.ActualWidth-InterfaceDensity.Space(36));
        VersionLabel.MaxWidth=Math.Max(100,width*.45);InformationLabel.MaxWidth=Math.Max(70,width*.3);
        double info=IssuesButton.Visibility==Visibility.Visible?IssuesButton.ActualWidth:0;
        ScanStatus.MaxWidth=Math.Max(0,FooterStatusColumn.ActualWidth-info-InterfaceDensity.Space(32));
        VersionButton.ToolTip=BuildInfo.Display+"\n"+Texts.T("Changelog anzeigen");
    }
    private void SystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(()=> {if(!closed)ApplyTheme();});
    private void SystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(SystemParameters.HighContrast))Dispatcher.BeginInvoke(()=> {if(!closed)ApplyTheme();});
    }

    private void Navigate(ScanNode node)
    {
        if (scanning || view == node) return;
        if (view is not null) { if (history.Count >= 64) { var keep = history.Reverse().Skip(1).ToArray(); history.Clear(); foreach (var old in keep) history.Push(old); } history.Push(view); }
        ShowView(node);
    }

    private void SelectNode(ScanNode node)
    {
        Chart.SelectedNode = node; Chart.InvalidateVisual();
    }
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Texts.T("Ordner untersuchen"), Multiselect = false };
        if (dialog.ShowDialog(this) == true) _ = StartScanAsync(dialog.FolderName);
    }
    
    private Task RefreshCurrentAsync() => !scanning && view is { IsDirectory: true, IsReparsePoint: false } node
        ? StartScanAsync(node.FullPath,scanAll:string.IsNullOrEmpty(node.FullPath),refreshNode:node) : Task.CompletedTask;
    private void Cancel_Click(object sender, RoutedEventArgs e) { scanCancellation?.Cancel(); ScanStatus.Text = Scanner.Core.Texts.T("Abbruch wird angefordert …"); }
    private void Back_Click(object sender, RoutedEventArgs e) { if (!scanning && history.TryPop(out var node)) ShowView(node); }
    private void Manual_Click(object sender, RoutedEventArgs e) => new ManualWindow { Owner=this }.ShowDialog();
    private void Up_Click(object sender, RoutedEventArgs e) { if (view?.Parent is { } parent) Navigate(parent); }
    private void Favorite_Selected(object sender, SelectionChangedEventArgs e) { if (ready && FavoritesList.SelectedItem is FavoriteChoice favorite) { _ = StartScanAsync(favorite.Path); FavoritesList.SelectedItem = null; } }
    private void Drive_Selected(object sender, SelectionChangedEventArgs e) { if (ready && DrivesList.SelectedItem is DriveChoice drive) { _ = StartScanAsync(drive.Path); DrivesList.SelectedItem = null; } }
    private static T? FindItem<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null) { if (current is T item) return item; current = VisualTreeHelper.GetParent(current); } return null;
    }

    private static string MenuIcon(string title)
    {
        foreach(var entry in new[]{("Pfad kopieren","copy"),("Als Favorit speichern","star"),("Diesen Ordner neu untersuchen","refresh"),("Unterordner wieder einblenden","hide"),("Unterordner im Diagramm ausblenden","hide"),("Datei öffnen","file")})
            if(title==entry.Item1||title==Texts.T(entry.Item1))return entry.Item2;
        return title.Contains("löschen")||title.Contains("Papierkorb")?"trash":"folder";
    }
    private void ShowNodeMenu(ScanNode node)
    {
        if (scanning) return;
        var menu = new ContextMenu();
        void Add(string title, Action action, bool enabled = true) { var item = new MenuItem { Header = Texts.T(title), ToolTip=Texts.T(title), Icon=new LineIcon{Kind=MenuIcon(title),Width=16,Height=16}, IsEnabled = enabled, Tag = title.StartsWith("Dauerhaft löschen", StringComparison.Ordinal) || title.StartsWith("In den Papierkorb", StringComparison.Ordinal) ? "Danger" : null }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        bool physical = !string.IsNullOrEmpty(node.FullPath);
        if (node.IsDirectory) Add(Scanner.Core.Texts.T("Im Diagramm öffnen"), () => Navigate(node), !node.IsReparsePoint && node != view);
        Add(Scanner.Core.Texts.T("Im Explorer öffnen"), () => OpenPath(node.IsDirectory ? node.FullPath : Path.GetDirectoryName(node.FullPath)!), physical);
        if (!node.IsDirectory) Add(Scanner.Core.Texts.T("Datei öffnen"), () => OpenPath(node.FullPath));
        Add(Scanner.Core.Texts.T("Pfad kopieren"), () => Clipboard.SetText(node.FullPath), physical);
        if (node.IsDirectory)
        {
            Add(Scanner.Core.Texts.T("Als Favorit speichern"), () => AddFavorite(node.FullPath), physical);
            Add(Scanner.Core.Texts.T("Diesen Ordner neu untersuchen"), () => _ = StartScanAsync(node.FullPath, refreshNode: node), physical && !node.IsReparsePoint);
            Add(node.Collapsed ? Scanner.Core.Texts.T("Unterordner wieder einblenden") : Scanner.Core.Texts.T("Unterordner im Diagramm ausblenden"), () => { node.Collapsed = !node.Collapsed; if (view is not null) Chart.SetData(view,store.Config.SizeMetric,store.Config.RingLevels,store.Config.SortBy); }, node.Children.Count > 0);
        }
        Add("Dateiliste exportieren",()=>new FileListExportWindow(this,node){Owner=this}.ShowDialog(),physical&&!scanning);
        Add("Dateidetails & Vorschau",()=>ShowFileDetails(node),!node.IsDirectory);
        Add("Zur Aufräumsammlung hinzufügen",()=>AddToCollection(node),!archiveView&&!node.IsScanRoot&&!IsDriveRoot(node.FullPath));
        menu.Items.Add(new Separator());
        bool removable = !archiveView && physical && !node.IsScanRoot && node.Parent is not null && !IsDriveRoot(node.FullPath);
        Add("In den Papierkorb verschieben …", () => _ = DeleteNodeAsync(node, false), removable);
        Add("Dauerhaft löschen …", () => _ = DeleteNodeAsync(node, true), removable);
        menu.PlacementTarget = Chart; menu.IsOpen = true;
    }

    private static bool IsDriveRoot(string path) => string.Equals(Path.TrimEndingDirectorySeparator(path), Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path) ?? ""), StringComparison.OrdinalIgnoreCase);
    private void OpenPath(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { ShowError(ex.Message); } }
    private async Task DeleteNodeAsync(ScanNode node, bool permanent)
    {
        if (scanning || archiveView || node.IsScanRoot || IsDriveRoot(node.FullPath)) return;
        try{CollectionWindow.Validate(node);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){ShowError(ex.Message);return;}
        var title = permanent ? Scanner.Core.Texts.T("Dauerhaft löschen") : Scanner.Core.Texts.T("In den Papierkorb verschieben");
        if (CarbonDialog.Show(this, $"{node.FullPath}\n\n{(permanent ? Scanner.Core.Texts.T("Dieses Element endgültig löschen?") : Scanner.Core.Texts.T("Dieses Element in den Papierkorb verschieben?"))}", title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            await Task.Run(() =>
            {
                var recycle = permanent ? Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently : Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin;
                if (node.IsDirectory) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(node.FullPath, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, recycle, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
                else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(node.FullPath, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, recycle, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
            });
            if (allDrives) await StartScanAsync("", true); else if (lastScanPath is not null) await StartScanAsync(lastScanPath);
        }
        catch (OperationCanceledException) { ScanStatus.Text = Texts.T("Aktion abgebrochen."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException or NotSupportedException or System.Security.SecurityException) { ShowError(ex.Message); }
    }
    private async void EmptyRecycle_Click(object sender, RoutedEventArgs e)
    {
        if (CarbonDialog.Show(this,Texts.T("Papierkorb auf allen Laufwerken leeren? Die darin enthaltenen Dateien werden endgültig gelöscht."),Texts.T("Papierkorb leeren"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        var hwnd=new WindowInteropHelper(this).Handle;
        int status=await Task.Run(()=>WindowsNative.SHEmptyRecycleBinW(hwnd,null,0));
        if(status<0) { ScanStatus.Text=Scanner.Core.Texts.T("Papierkorb wurde nicht geleert."); return; }
        if(result is not null) { if(allDrives)await StartScanAsync("",true);else if(lastScanPath is not null)await StartScanAsync(lastScanPath); }
    }
    private void InstalledApps_Click(object sender,RoutedEventArgs e)=>OpenPath("ms-settings:appsfeatures");

    private void UpdateFavoriteIcon()
    {
        var icon=(LineIcon)FavoriteButton.Content;
        icon.IsActive=view is not null && store.Config.Favorites.Any(path=>string.Equals(store.ResolvePath(path),view.FullPath,StringComparison.OrdinalIgnoreCase));
        if(icon.IsActive)icon.SetResourceReference(LineIcon.StrokeProperty,"OrangeBrush");
        else icon.ClearValue(LineIcon.StrokeProperty);
    }
    private void RefreshFavorites()
    {
        UpdateFavoriteIcon();
        FavoritesList.ItemsSource = store.Config.Favorites.Select(p => new FavoriteChoice(p)).ToList();
        FavoritesEmpty.Visibility = store.Config.Favorites.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void AddFavoriteFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Scanner.Core.Texts.T("Favoritenordner festlegen") };
        if (dialog.ShowDialog(this) == true) AddFavorite(dialog.FolderName);
    }
    private void FavoriteCurrent_Click(object sender, RoutedEventArgs e) { if (view is not null && !string.IsNullOrEmpty(view.FullPath)) AddFavorite(view.FullPath); }
    private void AddFavorite(string path) { if (store.AddFavorite(path)) { bool saved=SaveConfig(); RefreshFavorites(); ScanStatus.Text = saved?Scanner.Core.Texts.T("Favorit gespeichert."):Scanner.Core.Texts.T("Favorit nur für diese Sitzung hinzugefügt · Konfiguration nicht gespeichert"); } }
    private void Favorite_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (FindItem<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is not FavoriteChoice favorite) return;
        var menu = new ContextMenu(); var remove = new MenuItem { Header = Scanner.Core.Texts.T("Favorit entfernen") };
        remove.Click += (_, _) => { store.Config.Favorites.Remove(favorite.Path); if (store.Config.StartupFolder == favorite.Path) store.Config.StartupFolder = null; SaveConfig(); RefreshFavorites(); };
        var start = new MenuItem { Header = Scanner.Core.Texts.T("Als Startordner festlegen") }; start.Click += (_, _) => { store.Config.StartupFolder = favorite.Path; SaveConfig(); ScanStatus.Text = Scanner.Core.Texts.T("Startordner gespeichert."); };
        menu.Items.Add(start); menu.Items.Add(remove); menu.PlacementTarget = FavoritesList; menu.IsOpen = true; e.Handled = true;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (new SettingsWindow(store) { Owner = this }.ShowDialog() == true)
        {
            RefreshLanguageUi();
        }
    }
    private void RefreshLanguageUi()
    {
            var selected=Chart.SelectedNode;var detail=detailsNode;var selectedDetail=(FolderDetailsList.SelectedItem as FolderDetail)?.Node;
            UiLocalization.Apply(store.Config.Language);RefreshExplorationLanguage();
            ApplyTheme(); RefreshFavorites();
            DrivesList.ItemsSource = null; DrivesList.ItemsSource = drives;
            VersionLabel.Text = BuildInfo.Display;
            if(scanning)ScanStatus.Text=Texts.T("Ordner werden gelesen …");else if(result is null)ScanStatus.Text=Texts.T("Bereit");else UpdateScanSummary();
            if (view is not null) ShowView(view);
            Chart.SelectedNode=selected;
            if(detail is not null)UpdateFolderDetails(detail);
            if(selectedDetail is not null)FolderDetailsList.SelectedItem=FolderDetailsList.Items.Cast<FolderDetail>().FirstOrDefault(row=>row.Node==selectedDetail);
    }
    private void Issues_Click(object sender, RoutedEventArgs e)
    {
        if (result is null) return;
        CreateInformationWindow().ShowDialog();
    }
    private void UpdateScanSummary()
    {
        if(result is null)return;
        ScanStatus.Text=Texts.T(result.Cancelled||cancelledRefresh?"Aktion abgebrochen.":"Scan beendet");
        InformationLabel.Text=Texts.T("Mehr Informationen");IssuesButton.Visibility=Visibility.Visible;UpdateFooterLayout();
    }
    private string ScanInformation()
    {
        if(result is null)return "";
        var lines=new List<string>{Texts.T(cancelledRefresh?"Abgebrochen · bisherige Ansicht bleibt bestehen":result.Cancelled?"Abgebrochen · Teilergebnis":result.Root.Incomplete?"Scan beendet · unvollständiges Ergebnis":"Scan abgeschlossen"),
            Texts.F("Dateien: {0:N0} · Ordner: {1:N0}",result.Root.FileCount,result.Root.FolderCount),
            Texts.F("Dauer: {0:N1} s",result.Duration.TotalSeconds),
            Texts.F("Nicht verfolgte Verknüpfungen: {0:N0}",result.SkippedLinks),
            Texts.F("Geschätzte Datenträgerbelegung bei {0:N0} Dateien",result.Root.EstimatedFileCount),
            Texts.F("Hinweise ({0:N0})",result.Issues.Count)};
        if(archiveView)lines.Insert(0,snapshotLabel.Text);
        lines.AddRange(result.Issues.Select(i=>i.Path+"\n"+i.Reason));return string.Join("\n\n",lines)+StorageBalance();
    }
    private Window CreateInformationWindow()=>CarbonDialog.Document(this,Texts.T("Mehr Informationen"),ScanInformation());
    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5) { _ = RefreshCurrentAsync(); e.Handled = true; }
        else if(e.Key==Key.Space&&!scanning&&FolderDetailsList.IsKeyboardFocusWithin&&FolderDetailsList.SelectedItem is FolderDetail detail){ShowFileDetails(detail.Node);e.Handled=true;}
        else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)&&e.Key==Key.F){SetSearchVisible(true);e.Handled=true;}
        else if(e.Key==Key.Escape&&!scanning&&searchPanel.Visibility==Visibility.Visible){SetSearchVisible(false);searchButton.Focus();e.Handled=true;}
        else if (e.Key == Key.Escape && scanning) { Cancel_Click(this, new()); e.Handled = true; }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && e.SystemKey == Key.Left) { Back_Click(this,new());e.Handled=true; }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && e.SystemKey == Key.Up) { Up_Click(this,new());e.Handled=true; }
    }
    private bool SaveConfig()
    {
        try { store.Save(); return true; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError(Scanner.Core.Texts.T("Einstellungen konnten nicht neben der EXE gespeichert werden. Der Programmordner muss beschreibbar sein.\n\n")+ex.Message); return false; }
    }
    private void ShowError(string message) { if (!((App)Application.Current).IsTest) CarbonDialog.Show(this,message,"tka-DiskMap",MessageBoxButton.OK,MessageBoxImage.Information); }
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        closed = true;updateCheck?.Cancel(); searchTimer.Stop();scanCancellation?.Cancel();
        SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= SystemParametersChanged;
        // Startup dimensions are fixed; preserve existing configuration values.
        if (store.LoadError is null) try { store.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* An explicit settings change already reports persistence failures. */ }
    }

    public void ApplyTheme()
    {
        TextScaling.Profile=store.Config.FontSize;
        bool dark=store.Config.Theme=="Dark";
        if(store.Config.Theme=="System")
        {
            using var key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
            dark=key?.GetValue("AppsUseLightTheme") is int value&&value==0;
        }
        InterfaceDensity.Compact=store.Config.CompactSpacing;
        CarbonTheme.Apply(dark,store.Config.ColorScheme);
        folderDetailsCache.Clear();if(detailsNode is { } folder)UpdateFolderDetails(folder);
        HeaderLogo.InvalidateVisual();Chart.InvalidateVisual(); SetNativeTheme();
        if(ChartWorkspace.ActualWidth>0)ArrangeWorkspace(ChartWorkspace.ActualWidth);
    }
    private void SetNativeTheme()
    {
        CarbonTheme.SetNativeTheme(this);
    }

    private void Changelog_Click(object sender, RoutedEventArgs e) => new ChangelogWindow(this).ShowDialog();

    public async Task RunUiTestAsync(string[] args)
    {
        string Argument(string key){int i=Array.IndexOf(args,key);return i>=0&&i+1<args.Length?args[i+1]:throw new ArgumentException("Missing "+key);}
        var output=Argument("--test-output");Directory.CreateDirectory(output);
        try
        {
            foreach (string code in Texts.Languages)
            {
                var introduction = new IntroductionWindow(store, persist: false) { Owner = this };
                introduction.SelectedLanguage = code; introduction.Show(); introduction.UpdateLayout();
                SaveVisual((FrameworkElement)introduction.Content, Path.Combine(output, "introduction-" + code + ".png"));
                introduction.Close();
            }
            var firstStart = new IntroductionWindow(store) { Owner = this };
            _ = Dispatcher.BeginInvoke(() => { firstStart.SelectedLanguage = "de"; firstStart.Accept(); });
            if (firstStart.ShowDialog() != true) throw new InvalidOperationException("Introduction acceptance failed");
            var introductionReload = new ConfigStore(store.BaseDirectory); introductionReload.Load();
            if (!introductionReload.Config.IntroductionSeen || introductionReload.Config.Language != "de") throw new InvalidOperationException("First-start state was not persisted");
            store.Config.Language = "en"; store.Save(); RefreshLanguageUi();
            await LoadDrivesAsync(); await StartScanAsync(Argument("--scan-path"));
            if(result is null||result.Root.FileCount==0)throw new InvalidOperationException($"UI scan produced no files: {Argument("--scan-path")}; closed={closed}; request={requestId}; result={result?.Root.FileCount}; status={ScanStatus.Text}");
            AddFavorite(result.Root.FullPath);
            var reload=new ConfigStore(Path.GetDirectoryName(store.FilePath)!);reload.Load();
            if(!reload.Config.Favorites.Contains(result.Root.FullPath))throw new InvalidOperationException("Favorite was not persisted");
            double startupWidth=Width,sidebar=StartupSidebarWidth;
            if (!StartupBoundsFitMonitor() || Width > DefaultWindowWidth || Height > DefaultWindowHeight || Math.Abs(SidebarColumn.ActualWidth-sidebar)>1)
                throw new InvalidOperationException("Startup bounds or sidebar incorrect");
            if (Math.Abs(startupWidth-DefaultWindowWidth)<1 && Math.Abs(DetailsColumn.ActualWidth-DefaultDetailsWidth)>1)
                throw new InvalidOperationException("Reference detail width not restored");
            foreach (var splitter in new[]{SidebarSplitter,DetailsSplitter}.Where(s=>s.IsVisible))
            {
                var line = (Border)splitter.Template.FindName("SplitterLine",splitter);
                if (line.Width != 1 || splitter.ActualWidth < 8)
                    throw new InvalidOperationException("Splitter line or hit area has the wrong width");
            }
            double originalDetailsWidth = DetailsColumn.ActualWidth;
            if (DetailsSplitter.Visibility == Visibility.Visible)
            {
                double originalPlotWidth = PlotColumn.ActualWidth;
                DetailsSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
                DetailsSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(-20,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
                DetailsSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(-20,0,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
                UpdateLayout();
                if (Math.Abs(DetailsColumn.ActualWidth-originalDetailsWidth-20)>1 || Math.Abs(PlotColumn.ActualWidth-originalPlotWidth+20)>1)
                    throw new InvalidOperationException("Detail splitter did not resize both panes");
                requestedDetailsWidth=originalDetailsWidth;ArrangeWorkspace(ChartWorkspace.ActualWidth);UpdateLayout();
            }
            double originalHeight=Height,rightWidth=DiagramColumn.ActualWidth;
            Width=startupWidth+200;UpdateLayout();
            if(Math.Abs(SidebarColumn.ActualWidth-sidebar)>.1||Math.Abs(DiagramColumn.ActualWidth-rightWidth-200)>.1||Height!=originalHeight)throw new InvalidOperationException("Resize changed sidebar or height");
            SidebarSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
            SidebarSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(80,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
            SidebarSplitter.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(80,0,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});UpdateLayout();
            if(Math.Abs(SidebarColumn.ActualWidth-sidebar-80)>.1)throw new InvalidOperationException("Splitter drag failed");
            Width=startupWidth+100;UpdateLayout();if(Math.Abs(SidebarColumn.ActualWidth-sidebar-80)>.1)throw new InvalidOperationException("Adjusted sidebar resized");
            var startupConfig=new ConfigStore(store.BaseDirectory);startupConfig.Load();startupConfig.Config.WindowWidth=1700;startupConfig.Config.WindowHeight=550;
            var restart=new MainWindow(startupConfig);restart.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(Math.Abs(restart.Width-startupWidth)>1||Math.Abs(restart.Height-originalHeight)>1||Math.Abs(restart.SidebarColumn.ActualWidth-sidebar)>1||Math.Abs(restart.DetailsColumn.ActualWidth-originalDetailsWidth)>1)throw new InvalidOperationException("Restart restored stale layout");restart.Close();
            Width=startupWidth;SidebarColumn.Width=new GridLength(sidebar);DiagramColumn.Width=new GridLength(1,GridUnitType.Star);UpdateLayout();
            if (IssuesButton.FontWeight != FontWeights.Normal || Math.Abs(IssuesButton.TranslatePoint(new Point(0,IssuesButton.ActualHeight/2), ScanStatus).Y-ScanStatus.ActualHeight/2)>1 || Math.Abs(IssuesButton.TranslatePoint(new Point(0,IssuesButton.ActualHeight/2), VersionButton).Y-VersionButton.ActualHeight/2) > 1 || IssuesButton.TranslatePoint(new Point(IssuesButton.ActualWidth,0), VersionButton).X > .1) throw new InvalidOperationException("Further information placement/weight failed");
            if(FindName("BackButton") is not null||FindName("RescanButton") is not null)throw new InvalidOperationException("Removed toolbar buttons still exist");
            var sizing=new List<object>();double startupRadius=0,largerRadius=0;
            foreach(int width in new[]{(int)startupWidth-80,(int)startupWidth,(int)startupWidth+100,(int)startupWidth+200})
            {
                Width=width;UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                if(Math.Abs(Chart.PlotCenter.X-Chart.ActualWidth/2)>.1)throw new InvalidOperationException("Chart is not centered when widening");
                sizing.Add(new{width,chartWidth=Chart.ActualWidth,chartHeight=Chart.ActualHeight,centerX=Chart.PlotCenter.X,diameter=Chart.OuterRadius*2,sidebarWidth=SidebarColumn.ActualWidth});
                if(width==(int)startupWidth)startupRadius=Chart.OuterRadius;if(width==(int)startupWidth+200)largerRadius=Chart.OuterRadius;
                await SnapshotAsync(Path.Combine(output,"sizing-"+width+".png"));
            }
            File.WriteAllText(Path.Combine(output,"sizing.json"),System.Text.Json.JsonSerializer.Serialize(sizing,ConfigStore.JsonOptions));
            if(largerRadius+1<startupRadius)throw new InvalidOperationException("Chart shrinks when widening");
            if(startupWidth==DefaultWindowWidth && originalHeight==DefaultWindowHeight &&
                (startupRadius<largerRadius*.95 || Math.Abs(sidebar-DefaultSidebarWidth)>1 ||
                 Math.Abs(originalDetailsWidth-DefaultDetailsWidth)>1))
                throw new InvalidOperationException("Startup columns or reference radar proportions differ");
            Width=startupWidth;UpdateLayout();

            if(UpdateAvailableButton.Visibility!=Visibility.Collapsed || !CheckUpdatesButton.IsVisible)throw new InvalidOperationException("Update footer actions are initially incorrect");
            SetAvailableUpdate(new DiskMapRelease(new Version(9,0,0,0),"","",new Uri("https://github.com"),1,[]));
            UpdateLayout();
            if(!UpdateAvailableButton.IsVisible||UpdateFooterTools.Children.IndexOf(UpdateAvailableButton)>=UpdateFooterTools.Children.IndexOf(VersionButton))throw new InvalidOperationException("Update notice is not beside the build label");
            SetAvailableUpdate(null);
            bool versionClickOpened = false;
            _ = Dispatcher.BeginInvoke(() => {
                var changes = OwnedWindows.OfType<ChangelogWindow>().Single();
                versionClickOpened = changes.BuildHeading == BuildInfo.Display;
                changes.Close();
            });
            VersionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!Changelog.Text.StartsWith(BuildInfo.Display+"\n\n- ",StringComparison.Ordinal) || Changelog.Text.Contains('\r'))throw new InvalidOperationException("Changelog format mismatch");
            if (!versionClickOpened || !BuildInfo.Display.StartsWith("v")) throw new InvalidOperationException("Version click/lowercase prefix failed");
            if (AppHeader.ActualHeight != 48 || HeaderLogo.ActualWidth != 44 || HeaderLogo.ActualHeight != 44 || LogoButton.ActualWidth != 44 || LogoButton.Padding != new Thickness(0) || SettingsButton.ActualWidth != 28 || SettingsButton.Padding != new Thickness(5,4,5,4)) throw new InvalidOperationException("Header dimensions failed");
            if (Math.Abs(SettingsButton.ActualHeight-26)>1 || Math.Abs(UpButton.ActualHeight-26)>1 ||
                Math.Abs(((Border)GlobalActions.Parent).ActualHeight-30)>1 || Math.Abs(BrowseButton.ActualHeight-30)>1)
                throw new InvalidOperationException("Toolbar or action violates design dimensions");
            var frame=(Border)SettingsButton.Template.FindName("Frame",SettingsButton);
            if(FolderDetails.TranslatePoint(new Point(),ChartWorkspace).Y+20>=Chart.TranslatePoint(new Point(),ChartWorkspace).Y)
                throw new InvalidOperationException("The details pane did not gain space above the chart");
            if(GlobalActions.Children.Count!=3||GlobalActions.Children[0]!=ViewToolbar||GlobalActions.Children[2]!=SettingsButton||FindName("HistoryButton") is not null||FindName("ExitButton") is not null||frame.BorderThickness!=new Thickness(0)||((LineIcon)SettingsButton.Content).ActualWidth!=20||((LineIcon)UpButton.Content).ActualWidth!=20)throw new InvalidOperationException("Icon size/frame or simplified header failed");
            foreach(var geometry in LineIcon.PaletteGeometry) if(geometry.Bounds.IsEmpty || !double.IsFinite(geometry.Bounds.Width)) throw new InvalidOperationException("Invalid palette geometry");
            if (LineIcon.PaletteKinds.Count() != 73 || LineIcon.PaletteGeometry.Any(g => g.Bounds.Left < 0 || g.Bounds.Top < 0 || g.Bounds.Right > 24 || g.Bounds.Bottom > 24)) throw new InvalidOperationException("Palette canvas or count mismatch");
            var palettePreview = new WrapPanel { Width = 720, Background = Brushes.White };
            foreach (var kind in LineIcon.PaletteKinds.Order())
            {
                var cell = new StackPanel { Width = 180, Height = 80 };
                var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 8, 0, 6) };
                foreach (int size in new[] { 16, 24, 32 }) icons.Children.Add(new LineIcon { Kind = kind, Width = size, Height = size, Stroke = Brushes.Black, Margin = new Thickness(5, 0, 5, 0) });
                cell.Children.Add(icons); cell.Children.Add(new TextBlock { Text = kind, Foreground = Brushes.Black, Margin = new Thickness(12, 0, 0, 0) }); palettePreview.Children.Add(cell);
            }
            palettePreview.Measure(new Size(720, 1520)); palettePreview.Arrange(new Rect(0, 0, 720, 1520));
            SaveVisual(palettePreview, Path.Combine(output, "palette-v3.png"));
            var manualSources=new List<string>();
            foreach(var embeddedOnly in new[]{false,true})
            {
                var manual=new ManualWindow(embeddedOnly){Owner=this};manualSources.Add(manual.ContentSource);manual.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                if(manual.HtmlContent.Contains("product-box",StringComparison.OrdinalIgnoreCase)||manual.ImageCount<6 || manual.SectionCount<5 || !manual.PlainText.Contains(BuildInfo.Display)) throw new InvalidOperationException("Manual content/assets missing");
                SaveVisual((FrameworkElement)manual.Content,Path.Combine(output,embeddedOnly?"manual-embedded.png":"manual-native.png"));
                if(SystemParameters.WheelScrollLines>0 && Keyboard.Modifiers==ModifierKeys.None)
                {
                    var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,0,-120){RoutedEvent=UIElement.PreviewMouseWheelEvent};
                    manual.Reader.RaiseEvent(wheel);
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                    if(!wheel.Handled||manual.ScrollOffset<=0.0)throw new InvalidOperationException("Manual wheel scrolling failed");
                }
                manual.ScrollToEnd();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                SaveVisual((FrameworkElement)manual.Content,Path.Combine(output,embeddedOnly?"manual-embedded-end.png":"manual-native-end.png"));manual.Close();
            }
            if(BuildInfo.Display.Contains('[')||BuildInfo.Display.Contains(']'))throw new InvalidOperationException("Build label still contains timezone brackets");
            var captionChecks = new List<object>();
            var scanBeforeTheme=result;var viewBeforeTheme=view;var historyBeforeTheme=history.Count;
            foreach(string scheme in new[]{"classic","quiet"})foreach(string appearance in new[]{"Light","Dark"})
            {
                store.Config.ColorScheme=scheme;store.Config.Theme=appearance;ApplyTheme();
                CheckDesignContrast();
                UpdateFolderDetails(result.Root);
                var rows=FolderDetailsList.Items.Cast<FolderDetail>().ToArray();
                if(rows.Length!=3||rows[0].Name!="Photos"||!rows.Select(r=>r.Node.Bytes(store.Config.SizeMetric)).SequenceEqual(rows.Select(r=>r.Node.Bytes(store.Config.SizeMetric)).OrderDescending()))throw new InvalidOperationException("Folder details sort/count failed");
                if(result!=scanBeforeTheme||view!=viewBeforeTheme||history.Count!=historyBeforeTheme||store.Config.Theme!=appearance)throw new InvalidOperationException("Schema change lost scan/navigation/theme");
                await SnapshotAsync(Path.Combine(output,"schema-"+scheme+"-"+appearance+".png"));
                if(FolderDetailsList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem firstRow)
                {
                    var peer=System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(firstRow);
                    if(peer is null||peer.GetName()!=rows[0].AccessibleName)throw new InvalidOperationException("Folder row automation name failed");
                    var displayedRows = FolderDetailsList.Items.Cast<FolderDetail>().ToArray();
                    if (displayedRows.Any(row => row.Fill is not SolidColorBrush fill ||
                        fill.Color != CarbonTheme.Brush(Chart.ColorKey(row.Node)).Color ||
                        Math.Abs(row.SharePercent - row.Node.Bytes(store.Config.SizeMetric) * 100d / result.Root.Bytes(store.Config.SizeMetric)) > 1e-8))
                        throw new InvalidOperationException("List colors/size bars do not match diagram data");
                    var context=detailsNode;var source=FolderDetailsList.ItemsSource;
                    firstRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
                    if(Chart.LinkedHighlightedNode!=rows[0].Node||detailsNode!=context||FolderDetailsList.ItemsSource!=source)throw new InvalidOperationException("List hover failed or changed folder context");
                    await SnapshotAsync(Path.Combine(output,"list-hover-"+scheme+"-"+appearance+".png"));
                    firstRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
                    if(Chart.LinkedHighlightedNode is not null)throw new InvalidOperationException("List hover cleanup failed");
                }
                long direct=result.Root.Children.Where(n=>!n.IsDirectory).Aggregate(0L,(sum,n)=>ScanNode.Add(sum,n.Bytes(store.Config.SizeMetric)));
                if(DirectFilesHint.Visibility!=Visibility.Visible||!DirectFilesHint.Text.Contains(SizeText.Format(direct)))throw new InvalidOperationException("Direct-file summary missing");
            }
            store.Config.ColorScheme="quiet";ApplyTheme();
            foreach(string scheme in new[]{"classic","quiet"})
            {
                string appearance=store.Config.Theme;
                var schemeSettings=new SettingsWindow(store){Owner=this};
                _=Dispatcher.BeginInvoke(()=>{schemeSettings.SelectedColorScheme=scheme;schemeSettings.SaveForUiTest();});
                if(schemeSettings.ShowDialog()!=true)throw new InvalidOperationException("Scheme settings save failed");
                RefreshLanguageUi();reload.Load();
                if(reload.Config.ColorScheme!=scheme||store.Config.Theme!=appearance||CarbonTheme.Variant!=scheme)throw new InvalidOperationException("Scheme settings persistence/live application failed");
            }
            Width=680;UpdateLayout();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(Grid.GetRow(FolderDetails)!=1)throw new InvalidOperationException("Narrow folder details are inaccessible");
            await SnapshotAsync(Path.Combine(output,"minimum-window.png"));
            Width=startupWidth;UpdateLayout();
            TextScaling.TestScale=2;ApplyTheme();UpdateLayout();
            await SnapshotAsync(Path.Combine(output,"text-200-percent.png"));
            if(VersionLabel.FontSize<24||ScanStatus.FontSize<24)throw new InvalidOperationException("Windows text scaling not applied");
            TextScaling.TestScale=null;ApplyTheme();UpdateLayout();
            if(Chart.CurrentPath!=result.Root.FullPath)throw new InvalidOperationException("Center path failed");
            store.Config.Theme="Light";ApplyTheme();await SnapshotAsync(Path.Combine(output,"light.png"));
            store.Config.Theme="Dark";ApplyTheme();await SnapshotAsync(Path.Combine(output,"dark.png"));
            // Render the complete palette on several folder-only levels.
            var paletteRoot = new ScanNode("Palette preview", true, path: @"C:\Palette preview") { LogicalBytes=9216, AllocatedBytes=9216, FileCount=9, FolderCount=18 };
            for(int i=0;i<9;i++)
            {
                var branch = new ScanNode("Folder "+(i+1), true, paletteRoot) { LogicalBytes=1024, AllocatedBytes=1024, FileCount=1 };
                branch.Children.Add(new ScanNode("Nested", true, branch) { LogicalBytes=1024, AllocatedBytes=1024, FileCount=1 });
                paletteRoot.Children.Add(branch);
            }
            foreach(string scheme in new[]{"classic","quiet"})foreach(string theme in new[]{"Light","Dark"})
            {
                store.Config.ColorScheme=scheme;store.Config.Theme=theme;ApplyTheme();Chart.SetData(paletteRoot,store.Config.SizeMetric,5,"Name");folderDetailsCache.Clear();UpdateFolderDetails(paletteRoot);
                foreach(var branch in paletteRoot.Children)
                    if(Chart.ColorKey(branch)!=Chart.ColorKey(branch.Children[0]))throw new InvalidOperationException("Descendant does not retain branch color");
                for(int group=0;group<3;group++)
                {
                    double previous=-1;
                    for(int tone=0;tone<3;tone++)
                    {
                        var color=CarbonTheme.Brush("Chart"+(group*3+tone+1)+"Brush").Color;
                        double lightness=.2126*color.ScR+.7152*color.ScG+.0722*color.ScB;
                        if(lightness<=previous)throw new InvalidOperationException("Tonal palette is not dark-to-light");previous=lightness;
                    }
                }
                await SnapshotAsync(Path.Combine(output,"diagram-palette-"+store.Config.ColorScheme+"-"+theme+".png"));
            }
            store.Config.ColorScheme="quiet";ApplyTheme();
            Chart.SetData(view ?? result.Root,store.Config.SizeMetric,store.Config.RingLevels,store.Config.SortBy);folderDetailsCache.Clear();UpdateFolderDetails(view ?? result.Root);
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(Math.Abs(Chart.CenterReloadBounds.Width/(Chart.InnerRadius*2)-.8)>1e-6||Scanner.Controls.SunburstControl.ReloadOpacity>.06)throw new InvalidOperationException("Reload watermark size/opacity mismatch");
            var savedResult=result;bool savedIncomplete=result.Root.Incomplete;result.Root.Incomplete=true;
            result=new(result.Root,[new(result.Root.FullPath,"Example unreadable item")],7,false,result.Duration);UpdateScanSummary();
            if(ScanStatus.Text!=Texts.T("Scan beendet")||InformationLabel.Text!=Texts.T("Mehr Informationen")||!ScanInformation().Contains("Example unreadable item")||!ScanInformation().Contains(Texts.T("Scan beendet · unvollständiges Ergebnis")))throw new InvalidOperationException("Detailed scan information missing or prominent");
            var info=CreateInformationWindow();info.Show();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);SaveVisual((FrameworkElement)info.Content,Path.Combine(output,"further-information.png"));info.Close();
            result=savedResult;result.Root.Incomplete=savedIncomplete;UpdateScanSummary();
            foreach(string theme in new[]{"Light","Dark"})
            {
                store.Config.Theme=theme;ApplyTheme();
                int captionResult = WindowsNative.DwmGetWindowAttribute(new WindowInteropHelper(this).Handle,35,out int captionColor,4);
                var captionBrush=CarbonTheme.Brush("HeaderBrush").Color; int expectedCaption=captionBrush.R|(captionBrush.G<<8)|(captionBrush.B<<16);
                if (captionResult == 0 && captionColor != expectedCaption) throw new InvalidOperationException("Native caption color mismatch");
                captionChecks.Add(new {theme,supported=captionResult==0,actualColor=captionColor});
                if(AppHeader.Background!=Application.Current.Resources["HeaderBrush"])throw new InvalidOperationException("Header token mismatch");
                if (System.Windows.Automation.AutomationProperties.GetName(SettingsButton) != Texts.T("Einstellungen") || !BrowseButton.Focusable || !SettingsButton.Focusable) throw new InvalidOperationException("Header accessibility failed");
                foreach(var button in new[]{UpButton,FavoriteButton,LogoButton,SettingsButton})
                {
                    var tooltip=new ToolTip{Content=button.ToolTip,PlacementTarget=button,IsOpen=true};
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                    if(tooltip.FontFamily.Source!=CarbonTheme.UiFont.Source||tooltip.Foreground!=Application.Current.Resources["TextBrush"]||tooltip.Background!=Application.Current.Resources["SurfaceBrush"])throw new InvalidOperationException("Tooltip font/theme failed");
                    SaveVisual(tooltip,Path.Combine(output,$"tooltip-{theme}-{button.Name}.png"));tooltip.IsOpen=false;
                }
            }
            var ring=RingLayout.Build(result.Root,store.Config.SizeMetric,store.Config.RingLevels,store.Config.SortBy);
            foreach(var segment in new[]{ring.Segments.First(s=>s.Depth==1),ring.Segments.First(s=>s.Depth>1)})
            {
                var bounds=RingLayout.Radius(segment.Depth,ring.Levels);double angle=(segment.Start+segment.End)/2;
                double r=(bounds.Inner+bounds.Outer)/2*(Math.Min(Chart.ActualWidth,Chart.ActualHeight)/2-5);
                Chart.HoverAt(new Point(Chart.PlotCenter.X+Math.Sin(angle)*r,Chart.PlotCenter.Y-Math.Cos(angle)*r));
                if(detailsNode!=(segment.Node.IsDirectory?segment.Node:segment.Node.Parent))throw new InvalidOperationException("Hover details did not follow folder");
                if(DetailsColorMarker.Background!=CarbonTheme.Brush(Chart.ColorKey(detailsNode!))||DetailsHeader.Background!=CarbonTheme.Brush("AccentSoftBrush"))throw new InvalidOperationException("Chart hover is not linked to the list header");
                if(Chart.HoveredNode!=segment.Node||!Chart.HoverPopupOpen||Chart.PopupPath!=segment.Node.FullPath||Chart.PopupSize!=SizeText.Format(segment.Node.Bytes(store.Config.SizeMetric)))throw new InvalidOperationException("Diagram hover routing/popup failed");
                await SnapshotAsync(Path.Combine(output,$"highlight-depth-{segment.Depth}.png"));
                SaveVisual(Chart.HoverPopupContent,Path.Combine(output,$"popup-depth-{segment.Depth}.png"));
                Chart.ClearHover();
                if(Chart.HoverPopupOpen)throw new InvalidOperationException("Popup cleanup failed");
            }
            UpdateFolderDetails(result.Root);
            var firstDetail=FolderDetailsList.Items.Cast<FolderDetail>().First();FolderDetailsList.SelectedItem=firstDetail;
            int requestBeforeList=requestId;
            FolderDetailsList.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(FolderDetailsList),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            if(view!=firstDetail.Node||requestId!=requestBeforeList||FolderDetailsList.Items.Count!=1||DetailsHeading.Text!=Texts.T("Dateien")||FolderDetailsList.Items.Cast<FolderDetail>().Any(x=>x.Node.IsDirectory))throw new InvalidOperationException("Folder list keyboard navigation/file fallback failed");
            await SnapshotAsync(Path.Combine(output,"leaf-files.png"));
            Back_Click(this,new());
            Chart.Focus();Chart.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(Chart),0,Key.Right){RoutedEvent=Keyboard.KeyDownEvent});
            if(Chart.SelectedNode is null||detailsNode!=(Chart.SelectedNode.IsDirectory?Chart.SelectedNode:Chart.SelectedNode.Parent))throw new InvalidOperationException("Chart keyboard selection did not update details");
            Chart.SelectedNode=null;Chart.ClearHover();
            var folder=result.Root.Children.First(n=>n.IsDirectory);Navigate(folder);
            if(view!=folder||history.Count==0)throw new InvalidOperationException("Folder navigation failed");
            var originalRoot=result.Root;int historyCount=history.Count;

            int priorRequest=requestId;
            Chart.ActivateAt(new Point(Chart.PlotCenter.X,Chart.PlotCenter.Y));
            await scanGate.WaitAsync();scanGate.Release();
            if(requestId!=priorRequest+1)throw new InvalidOperationException("Center did not rescan");
            if(view!=folder||result.Root!=originalRoot||history.Count!=historyCount||Chart.CurrentPath!=folder.FullPath||!UpButton.IsEnabled)throw new InvalidOperationException("Current-folder rescan lost view/history/parent");
            Back_Click(this,new());if(view!=result.Root)throw new InvalidOperationException("Back navigation failed");
            foreach(string theme in new[]{"Light","Dark"})
            {
                store.Config.Theme=theme;ApplyTheme();
                foreach(var token in CarbonTheme.Tokens)
                {
                    var expected=(Color)ColorConverter.ConvertFromString(theme=="Dark"?token.Dark:token.Light);
                    if(((SolidColorBrush)Application.Current.Resources[token.Key]).Color!=expected)throw new InvalidOperationException("Carbon token mismatch: "+token.Key);
                }
                var preview=new SettingsWindow(store){Owner=this};preview.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                SaveVisual((FrameworkElement)preview.Content,Path.Combine(output,"settings-"+theme+".png"));
                if (preview.MetricControl.Background != CarbonTheme.Brush("ToolGroupBrush") ||
                    preview.MetricControl.BorderBrush is not SolidColorBrush fieldStroke || fieldStroke.Color.A != 0 ||
                    Math.Abs(preview.MetricControl.ActualHeight-30)>1)
                    throw new InvalidOperationException("Dropdown does not use the D1 field style");
                preview.MetricControl.IsDropDownOpen=true;
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                var dropdown=(System.Windows.Controls.Primitives.Popup)preview.MetricControl.Template.FindName("PART_Popup",preview.MetricControl);
                SaveVisual((FrameworkElement)dropdown.Child,Path.Combine(output,"dropdown-"+theme+".png"));
                preview.MetricControl.IsDropDownOpen=false;
                preview.ShowPageForTest(4);
                preview.ScrollSettingsToEnd();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                SaveVisual((FrameworkElement)preview.Content,Path.Combine(output,"settings-about-"+theme+".png"));
                if(!Changelog.Text.Contains("v0.11.13.1 ",StringComparison.Ordinal) || Changelog.Text.Contains("PRECISION CARBON FLAT V2",StringComparison.Ordinal))throw new InvalidOperationException("Changelog contains incorrect release history");
                var changes=preview.CreateChangelogWindow();changes.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                SaveVisual((FrameworkElement)changes.Content,Path.Combine(output,"changelog-"+theme+".png"));changes.Close();preview.Close();
                var menu=new ContextMenu{PlacementTarget=Chart};menu.Items.Add(new MenuItem{Header=Scanner.Core.Texts.T("Pfad kopieren")});menu.Items.Add(new MenuItem{Header=Scanner.Core.Texts.T("Dauerhaft löschen …"),IsEnabled=false});menu.IsOpen=true;
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                SaveVisual(menu,Path.Combine(output,"context-menu-"+theme+".png"));menu.IsOpen=false;
            }
            var logo=new Image{Source=Icon,Width=128,Height=128};logo.Measure(new Size(128,128));logo.Arrange(new Rect(0,0,128,128));
            SaveVisual(logo,Path.Combine(output,"app-logo.png"));
            foreach (int dpi in new[] { 96, 144, 192 })
            {
                var vectorLogo = new Scanner.Design.AppLogo { Width = 48, Height = 48 }; vectorLogo.Measure(new Size(48,48)); vectorLogo.Arrange(new Rect(0,0,48,48));
                var bitmap = new RenderTargetBitmap(dpi/2, dpi/2, dpi, dpi, PixelFormats.Pbgra32); bitmap.Render(vectorLogo);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var logoFile = File.Create(Path.Combine(output,"logo-"+dpi+"dpi.png")); encoder.Save(logoFile);
            }
            var settings=new SettingsWindow(store){Owner=this};settings.Show();
            if(settings.SelectedMetric!=store.Config.SizeMetric||settings.Background!=Application.Current.Resources["BackgroundBrush"])throw new InvalidOperationException("Settings metric/background failed");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var settingsVisual=(FrameworkElement)settings.Content;
            var rendered=new DrawingVisual();using(var drawing=rendered.RenderOpen())drawing.DrawRectangle(new VisualBrush(settingsVisual),null,new Rect(0,0,settingsVisual.ActualWidth,settingsVisual.ActualHeight));
            var settingsBitmap=new RenderTargetBitmap((int)Math.Ceiling(settingsVisual.ActualWidth),(int)Math.Ceiling(settingsVisual.ActualHeight),96,96,PixelFormats.Pbgra32);settingsBitmap.Render(rendered);
            var settingsEncoder=new PngBitmapEncoder();settingsEncoder.Frames.Add(BitmapFrame.Create(settingsBitmap));using(var file=File.Create(Path.Combine(output,"settings.png")))settingsEncoder.Save(file);
            settings.Close();
            var spacingSettings=new SettingsWindow(store){Owner=this};spacingSettings.Show();
            double fontBefore=VersionLabel.FontSize, headerBefore=AppHeader.Height, gapBefore=BrowseButton.Margin.Bottom;
            spacingSettings.SelectedCompactSpacing=true;UpdateLayout();
            if(!InterfaceDensity.Compact||BrowseButton.Margin.Bottom>=gapBefore||VersionLabel.FontSize!=fontBefore||AppHeader.Height!=headerBefore)throw new InvalidOperationException("Compact spacing preview changed the wrong dimensions");
            spacingSettings.Close();
            if(InterfaceDensity.Compact||BrowseButton.Margin.Bottom!=gapBefore)throw new InvalidOperationException("Discarded spacing preview persisted");
            var saveSettings=new SettingsWindow(store){Owner=this};
            _=Dispatcher.BeginInvoke(()=>{saveSettings.SelectedMetric=SizeMetric.Allocated;saveSettings.SaveForUiTest();});
            if(saveSettings.ShowDialog()!=true||store.Config.SizeMetric!=SizeMetric.Allocated)throw new InvalidOperationException("Settings save failed");
            reload.Load();if(reload.Config.SizeMetric!=SizeMetric.Allocated)throw new InvalidOperationException("Metric persistence failed");
            store.Config.ColorScheme="classic";store.Config.Theme="Light";ApplyTheme();
            foreach (string language in Texts.Languages)
            {
                var languageSettings = new SettingsWindow(store) { Owner = this };
                _ = Dispatcher.BeginInvoke(() => { languageSettings.SelectedLanguage = language; languageSettings.SaveForUiTest(); });
                if (languageSettings.ShowDialog() != true) throw new InvalidOperationException("Language save failed");
                RefreshLanguageUi(); reload.Load();
                if (reload.Config.Language != language || System.Windows.Automation.AutomationProperties.GetName(BrowseButton) != Texts.T("Ordner auswählen") || (string)UpButton.ToolTip != Texts.T("Übergeordneter Ordner (Alt+Oben)")) throw new InvalidOperationException("Language persistence or live UI failed: " + language);
                var translatedSettings = new SettingsWindow(store) { Owner = this }; translatedSettings.Show();
                await Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
                if (translatedSettings.Title != Texts.T("tka-DiskMap · Einstellungen")) throw new InvalidOperationException("Settings translation failed");
                SaveVisual((FrameworkElement)translatedSettings.Content, Path.Combine(output, "settings-" + language + ".png"));
                translatedSettings.Close();

                if (language != "de" && Changelog.Text.Contains("- Englisch als Standardsprache")) throw new InvalidOperationException("History translation failed");
                await RefreshCurrentAsync();
                if (!ScanStatus.Text.StartsWith(Texts.T("Scan beendet"))) throw new InvalidOperationException("Scan status translation failed: " + language);
                await SnapshotAsync(Path.Combine(output, "language-" + language + ".png"));
                string manualName=language=="en"?"index.html":$"index-{language}.html";
                if(typeof(ManualWindow).Assembly.GetManifestResourceNames().Any(name=>name.EndsWith(manualName,StringComparison.Ordinal)))
                {
                    var localizedManual=new ManualWindow(true){Owner=this};
                    if(!localizedManual.HtmlContent.Contains($"lang=\"{language}\"",StringComparison.Ordinal) || localizedManual.SectionCount<5)
                        throw new InvalidOperationException("Embedded manual translation failed: "+language);
                    localizedManual.Close();
                }
            }
            store.Config.Language = "en"; store.Save(); RefreshLanguageUi();
            store.Config.ColorScheme="classic";ApplyTheme();
            await TestExplorationAsync(output);
            await TestTypographyAsync(output);
            if(FolderDetails.BorderThickness!=new Thickness(0)||FolderDetails.Background!=CarbonTheme.Brush("FolderDetailsBrush")||Chart.NeutralFill!=CarbonTheme.Brush("DiagramNeutralBrush"))throw new InvalidOperationException("Detail column gray surface or border failed");
            File.WriteAllText(Path.Combine(output,"ui-result.json"),System.Text.Json.JsonSerializer.Serialize(new{passed=true,singleRowFooter=true,twoLineFavoritePaths=true,redundantPathRowRemoved=true,treemapRefreshAdjacent=true,appWideFontProfiles=true,unifiedTypography=true,bilingualTaskManual=true,treemap=true,expandableFolders=true,scanSearch=true,scanArchive=true,scanArchiveActionsRemoved=true,collection=true,textPreview=true,portableCache=true,renamedProduct=true,scanRoot=result.Root.FullPath,files=result.Root.FileCount,folders=result.Root.FolderCount,issues=result.Issues.Count,favorites=reload.Config.Favorites.Count,drives=drives.Count,navigation=true,currentFolderRescan=true,metrics=true,hoverFolderDetails=true,detailsSortedBySize=true,schemesPreserveScan=true,folderOnlyRings=true,leafFileList=true,responsiveChartSizing=true,schemeSettingsPersistence=true,keyboardFolderNavigation=true,textScaling200=true,narrowDetails=true,hoverPopup=true,tooltipsBothThemes=true,carbonTokensBothThemes=true,changelogBothThemes=true,settingsRendered=true,settingsSaved=true,languages=Texts.Languages,languageSwitchAndPersistence=true,headerDimensions=true,headerAccessibility=true,centerRescan=true,subtleReloadWatermark=true,compactScanInformation=true,startupWidth, startupHeight=originalHeight,startupSidebarWidth=sidebar,startupDetailsWidth=originalDetailsWidth,splitterDrag=true,resizeKeepsSidebar=true,restartResetsWidths=true,informationInVersionRow=true,versionClickChangelog=true,centeredChart=true,linkedListHighlight=true,proportionalBars=true,directFileSummary=true,chartColorCount=9,orderedTonalPalette=true,inheritedBranchColors=true,iconSize=20,iconButtonSize=28,iconBorder=0,nativeManual=true,embeddedManual=true,manualSources,svgPalette=true,nativeCaption=captionChecks,vectorLogoDpi=new[]{96,144,192},version=BuildInfo.Display},ConfigStore.JsonOptions));
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(output,"ui-result.json"),System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.ToString()},ConfigStore.JsonOptions));Environment.ExitCode=1;}
        Application.Current.Shutdown(Environment.ExitCode);
    }
    private async Task SnapshotAsync(string path)
    {
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);UpdateLayout();
        var visual=(FrameworkElement)Content;
        double dpi=ManualCapture(path)?192:96;
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth*dpi/96),(int)Math.Ceiling(visual.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
    private static bool ManualCapture(string path) => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^(schema-classic-(Light|Dark)|introduction-(en|de|es|pt|fr)|settings-(en|de|es|pt|fr)|language-(en|de|es|pt|fr)|treemap-(light|dark)|search-results|collection|file-preview|export-options-Light)\.png$");
    private static void SaveVisual(FrameworkElement visual,string path)
    {
        visual.UpdateLayout();
        var rendered=new DrawingVisual();using(var drawing=rendered.RenderOpen())drawing.DrawRectangle(new VisualBrush(visual),null,new Rect(0,0,visual.ActualWidth,visual.ActualHeight));
        double dpi=ManualCapture(path)?192:96;
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth*dpi/96),(int)Math.Ceiling(visual.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);bitmap.Render(rendered);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
}

public sealed record FavoriteChoice(string Path)
{
    public string Name => Path.Length == 0 ? Scanner.Core.Texts.T("Kein Startordner") : System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path)) is { Length: > 0 } name ? name : Path;
    public string DisplayPath => Path;
}
public sealed record FolderDetail(ScanNode Node,string Size,Brush Fill,double SharePercent)
{
    public int Depth {get;init;}
    public bool Expanded {get;init;}
    public bool SearchResult {get;init;}
    public string DisplayName=>Node.Name;
    public Thickness RowMargin=>new(InterfaceDensity.Space(Math.Min(Depth,12)*12),0,InterfaceDensity.Space(8),0);
    public string ExpandSymbol=>Expanded?"▾":"▸";
    public Visibility ExpandVisibility=>Node.IsDirectory&&Node.Children.Count>0&&!Node.IsReparsePoint&&!SearchResult?Visibility.Visible:Visibility.Collapsed;
    public string ExpandTooltip=>Texts.T(Expanded?"Unterordner zuklappen":"Unterordner aufklappen");
    public string Name=>Node.Name;
    public string Path=>Node.FullPath;
    public string ShareText=>SharePercent.ToString("0.#",CultureInfo.CurrentCulture)+" %";
    public string AccessibleName=>Name+" · "+Size+" · "+ShareText;
    public string Tooltip=>Path+"\n"+Size+" · "+ShareText;
    public override string ToString()=>AccessibleName;
}
public sealed record DriveChoice(string Path,string Name,long Total,long Free,DriveType Type)
{
    public double UsedPercent=>Total==0?0:(Total-Free)*100d/Total;
    public string Description=>Texts.F("{0} frei von {1}", SizeText.Format(Free), SizeText.Format(Total));
}




