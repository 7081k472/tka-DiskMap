using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

internal static class FeatureWindow
{
    internal static DockPanel Setup(Window window,Window owner,string title,double width=700)
    {
        window.Owner=owner;window.Title=Texts.T(title);window.Width=width;window.Height=540;window.MinWidth=460;window.MinHeight=320;window.WindowStartupLocation=WindowStartupLocation.CenterOwner;CarbonTheme.StyleWindow(window);
        var panel=new DockPanel{Margin=new(12)};panel.SetResourceReference(Panel.BackgroundProperty,"BackgroundBrush");window.Content=new Border{Child=panel,Background=CarbonTheme.Brush("BackgroundBrush")};
        var close=new Button{Content=Texts.T("Schließen"),HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,8,0,0),IsCancel=true};close.Click+=(_,_)=>window.Close();DockPanel.SetDock(close,Dock.Bottom);panel.Children.Add(close);return panel;
    }
    internal static TextBlock Note(DockPanel panel,string text)
    {var note=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,8)};DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);return note;}
}

internal sealed class FileDetailsWindow:Window
{
    internal string PreviewKind{get;private set;}="metadata";
    internal FileDetailsWindow(Window owner,ScanNode node)
    {
        var panel=FeatureWindow.Setup(this,owner,"Dateidetails & Vorschau");
        var info=App.DisplayPath(node.FullPath)+"\n"+Texts.T("Dateigröße")+": "+SizeText.Format(node.LogicalBytes)+"\n"+Texts.T("Auf Datenträger")+": "+SizeText.Format(node.AllocatedBytes)+"\n"+Texts.T("Geändert")+": "+(node.ModifiedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm")??"—")+"\n"+Texts.T("Dateityp")+": "+Path.GetExtension(node.Name);
        FeatureWindow.Note(panel,info);
        var host=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};panel.Children.Add(host);
        try
        {
            var file=new FileInfo(node.FullPath);if(!file.Exists||node.IsDirectory||node.IsReparsePoint)throw new IOException(Texts.T("Vorschau nicht verfügbar."));
            string ext=file.Extension.ToLowerInvariant();
            if(new[]{".png",".jpg",".jpeg",".bmp",".gif"}.Contains(ext)&&file.Length<=8*1024*1024)
            {
                var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=640;using(var stream=file.OpenRead()){image.StreamSource=stream;image.EndInit();}image.Freeze();host.Content=new Image{Source=image,Stretch=Stretch.Uniform,MaxHeight=600};PreviewKind="image";
            }
            else if(new[]{".txt",".log",".md",".csv",".json",".xml",".cs",".ini",".yaml",".yml"}.Contains(ext))
            {
                using var stream=file.OpenRead();using var reader=new StreamReader(stream);var chars=new char[65536];int count=reader.ReadBlock(chars,0,chars.Length);string text=new(chars,0,count);
                host.Content=new TextBox{Text=text+(reader.Peek()>=0?"\n\n"+Texts.T("Vorschau gekürzt."):""),IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=CarbonTheme.UiFont,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};PreviewKind="text";
            }
            else host.Content=new TextBlock{Text=Texts.T("Für diesen Dateityp oder diese Bildgröße ist keine eingebettete Vorschau verfügbar."),TextWrapping=TextWrapping.Wrap};
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or NotSupportedException or System.IO.FileFormatException or ArgumentException){host.Content=new TextBlock{Text=Texts.T("Vorschau nicht verfügbar.")+"\n"+ex.Message,TextWrapping=TextWrapping.Wrap};}
    }
}

internal sealed class CollectionWindow:Window
{
    private readonly System.Collections.ObjectModel.ObservableCollection<ScanNode> entries;
    private readonly ListBox list=new(){SelectionMode=SelectionMode.Extended};
    private readonly TextBlock summary;
    private readonly SizeMetric metric;
    private readonly Button delete;
    internal CollectionWindow(Window owner,System.Collections.ObjectModel.ObservableCollection<ScanNode> collection,SizeMetric mode,Func<Task> refresh)
    {
        entries=collection;metric=mode;var panel=FeatureWindow.Setup(this,owner,"Aufräumsammlung",760);
        FeatureWindow.Note(panel,Texts.T("Nur vorgemerkt: Dateien bleiben unverändert, bis du die Sammlung ausdrücklich in den Papierkorb verschiebst. Die Summe ist kein garantierter freigebbarer Speicher."));
        summary=FeatureWindow.Note(panel,"");
        var actions=new WrapPanel{Margin=new(0,0,0,8)};DockPanel.SetDock(actions,Dock.Top);panel.Children.Add(actions);
        var remove=new Button{Content=Texts.T("Aus Sammlung entfernen"),Margin=new(0,0,8,4)};remove.Click+=(_,_)=>{foreach(var row in list.SelectedItems.Cast<CollectionRow>().ToArray())entries.Remove(row.Node);Update();};actions.Children.Add(remove);
        var preview=new Button{Content=Texts.T("Dateidetails & Vorschau"),Margin=new(0,0,8,4)};preview.Click+=(_,_)=>{if(list.SelectedItem is CollectionRow row)new FileDetailsWindow(this,row.Node).ShowDialog();};actions.Children.Add(preview);
        delete=new Button{Content=Texts.T("Sammlung in den Papierkorb verschieben …"),Margin=new(0,0,0,4)};actions.Children.Add(delete);
        delete.Click+=async(_,_)=>
        {
            if(entries.Count==0)return;
            var items=entries.ToArray();
            try{foreach(var item in items)Validate(item);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){CarbonDialog.Show(this,ex.Message,Texts.T("Aufräumsammlung"));return;}
            if(CarbonDialog.Show(this,Texts.F("{0:N0} vorgemerkte Einträge in den Papierkorb verschieben?",items.Length)+"\n\n"+string.Join("\n",items.Take(12).Select(n=>n.FullPath))+(items.Length>12?"\n…":""),Texts.T("Aufräumsammlung"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            delete.IsEnabled=false;var failures=new List<string>();
            foreach(var item in items)
            {
                try
                {
                    Validate(item);
                    await Task.Run(()=>{if(item.IsDirectory)Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(item.FullPath,Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.FullPath,Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);});entries.Remove(item);
                }
                catch(OperationCanceledException){break;}
                catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException){failures.Add(item.FullPath+"\n"+ex.Message);}
            }
            Update();if(failures.Count>0)CarbonDialog.Document(this,Texts.T("Hinweise"),string.Join("\n\n",failures)).ShowDialog();await refresh();
        };
        list.ItemTemplate=(DataTemplate)System.Windows.Markup.XamlReader.Parse("""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel ToolTip="{Binding Label}" Margin="0,0,8,4"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions><TextBlock Text="{Binding Node.Name}" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/><TextBlock Grid.Column="1" Text="{Binding Size}" FontWeight="SemiBold" Margin="8,0,0,0"/></Grid><TextBlock Text="{Binding Label}" TextTrimming="CharacterEllipsis" FontSize="12"/></StackPanel></DataTemplate>""");list.ToolTip=Texts.T("Einträge auswählen, um sie aus der Sammlung zu entfernen oder anzusehen.");panel.Children.Add(list);Update();
    }
    private void Update(){list.ItemsSource=entries.Select(n=>new CollectionRow(n,App.DisplayPath(n.FullPath),SizeText.Format(n.Bytes(metric)))).ToArray();summary.Text=Texts.F("{0:N0} Einträge · {1}",entries.Count,SizeText.Format(entries.Aggregate(0L,(sum,n)=>ScanNode.Add(sum,n.Bytes(metric)))));delete.IsEnabled=entries.Count>0;}
    internal static void Validate(ScanNode node)
    {
        string full=Path.GetFullPath(node.FullPath),root=Path.GetPathRoot(full)!;
        var protectedPaths=new[]{root,Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),AppContext.BaseDirectory};
        if(node.IsScanRoot||node.IsReparsePoint||new[]{Environment.GetFolderPath(Environment.SpecialFolder.Windows),AppContext.BaseDirectory}.Where(p=>!string.IsNullOrEmpty(p)).Any(p=>full.StartsWith(Path.TrimEndingDirectorySeparator(p)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))||protectedPaths.Where(p=>!string.IsNullOrEmpty(p)).Any(p=>string.Equals(Path.TrimEndingDirectorySeparator(p),Path.TrimEndingDirectorySeparator(full),StringComparison.OrdinalIgnoreCase)||p.StartsWith(Path.TrimEndingDirectorySeparator(full)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))throw new IOException(Texts.T("Dieser System- oder Anwendungsordner kann nicht zur Löschung verwendet werden."));
        FileSystemInfo info=node.IsDirectory?new DirectoryInfo(full):new FileInfo(full);
        if(!info.Exists||info.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException(Texts.T("Eintrag fehlt oder wurde seit dem Scan geändert.")+"\n"+full);
        for(var parent=Directory.GetParent(full);parent is not null;parent=parent.Parent)if(parent.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException(Texts.T("Verknüpfte Pfade werden nicht gelöscht."));
        if(!node.IsDirectory&&(((FileInfo)info).Length!=node.LogicalBytes||node.ModifiedUtc is {} modified&&info.LastWriteTimeUtc!=modified))throw new IOException(Texts.T("Datei wurde seit dem Scan geändert. Bitte neu scannen.")+"\n"+full);
    }
    private sealed record CollectionRow(ScanNode Node,string Label,string Size);
}
