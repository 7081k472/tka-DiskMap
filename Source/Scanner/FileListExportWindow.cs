using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

internal sealed class FileListExportWindow:Window
{
    private readonly ScanNode node;
    private readonly ComboBox format=new(){SelectedIndex=0,MinWidth=150};
    private readonly ComboBox scope=new(){SelectedIndex=1,MinWidth=180};
    private readonly TextBox depth=new(){Text="2",Width=64,IsEnabled=false,IsReadOnly=true,IsTabStop=false,Focusable=false,HorizontalAlignment=HorizontalAlignment.Left};
    private readonly ComboBox preset=new(){SelectedIndex=1};
    private readonly TextBlock effort=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,10)};
    private Grid depthRow=null!;
    private bool updatingPreset;
    private readonly Dictionary<string,CheckBox> fields=[];
    private readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,0),Visibility=Visibility.Collapsed};
    private readonly Button export=new(){Margin=new(0,0,8,0)};
    private readonly Button cancel=new();
    private readonly StackPanel options=new();
    private readonly ScrollViewer bodyScroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    internal bool BodyNeedsScroll=>bodyScroll.ComputedVerticalScrollBarVisibility==Visibility.Visible;
    private CancellationTokenSource? cancellation;
    private bool busy;
    internal FileListOptions SelectedOptions=>new(format.SelectedIndex==0,scope.SelectedIndex!=0,scope.SelectedIndex==2?int.Parse(depth.Text,CultureInfo.InvariantCulture):null,On("Ordner einschließen"),On("Vollständige Pfade"),On("Dateigröße"),On("Auf Datenträger"),On("Dateiendung"),On("Geändert"),On("Erstellt"),On("Letzter Zugriff"),On("Dateiattribute"),On("SHA-256-Prüfsummen"),On("Audio-/Video-Metadaten"));
    private bool On(string field)=>fields[field].IsChecked==true;
    internal FileListExportWindow(Window owner,ScanNode selected)
    {
        node=selected;Owner=owner;Title=Texts.T("Dateiliste exportieren");Width=580;Height=600;MinWidth=480;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;CarbonTheme.StyleWindow(this);
        var root=new DockPanel{Margin=new(12)};root.SetResourceReference(Panel.BackgroundProperty,"BackgroundBrush");Content=root;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
        export.Content=Texts.T("Exportieren …");cancel.Content=Texts.T("Abbrechen");actions.Children.Add(export);actions.Children.Add(cancel);
        DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        bodyScroll.Content=options;root.Children.Add(bodyScroll);options.Margin=new Thickness(0,0,4,0);
        options.Children.Add(new TextBlock{Text=App.DisplayPath(node.FullPath),TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=36,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,8),ToolTip=node.FullPath});
        format.Items.Add("CSV (UTF-8)");format.Items.Add(Texts.T("Textdatei (UTF-8)"));Row("Format",format);
        foreach(string value in new[]{"Nur direkte Einträge","Alle Unterordner","Begrenzte Tiefe"})scope.Items.Add(Texts.T(value));Row("Umfang",scope);depthRow=Row("Maximale Tiefe",depth);scope.SelectionChanged+=(_,_)=>UpdateDepth();
        foreach(string value in new[]{"Basis: Pfad und Größe · sehr schnell","Standard: Endung und Änderungsdatum · schnell","Erweitert: Dateimetadaten · zusätzlicher Dateizugriff","Benutzerdefiniert"})preset.Items.Add(Texts.T(value));Row("Informationsumfang",preset);effort.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");options.Children.Add(effort);
        var fieldsGrid=new Grid{Margin=new(0,2,0,0)};fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition());fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        options.Children.Add(new TextBlock{Text=Texts.T("Exportierte Angaben"),FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,6)});options.Children.Add(fieldsGrid);int fieldIndex=0;
        foreach(string name in new[]{"Vollständige Pfade","Dateigröße","Auf Datenträger","Dateiendung","Geändert","Erstellt","Letzter Zugriff","Dateiattribute","Ordner einschließen","Audio-/Video-Metadaten","SHA-256-Prüfsummen"})
        {
            var field=new CheckBox{Content=Texts.T(name),ToolTip=Texts.T(name),IsChecked=name is "Vollständige Pfade" or "Dateigröße" or "Dateiendung" or "Geändert",Margin=new(0,0,0,6)};System.Windows.Automation.AutomationProperties.SetName(field,Texts.T(name));int row=fieldIndex/2;if(row>=fieldsGrid.RowDefinitions.Count)fieldsGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Grid.SetRow(field,row);Grid.SetColumn(field,fieldIndex%2);field.Margin=new Thickness(0,0,8,0);fields[name]=field;fieldsGrid.Children.Add(field);fieldIndex++;field.Checked+=(_,_)=>ManualFieldsChanged();field.Unchecked+=(_,_)=>ManualFieldsChanged();
        }
        preset.SelectionChanged+=(_,_)=>{if(!updatingPreset&&preset.SelectedIndex<3)ApplyPreset();};UpdateDepth();UpdateEffort();
        fields["Audio-/Video-Metadaten"].ToolTip=Texts.T("Verfügbare Windows-Medienmetadaten: Laufzeit, Videoauflösung und Bildrate, Bitraten, Abtastrate, Kanäle und Titelangaben. Formatabhängig; kann Cloud-Dateien herunterladen.");
        var details=new Expander{Header=Texts.T("Weitere Informationen"),Margin=new(0,6,0,0),IsExpanded=false};
        details.Content=new TextBlock{Text=Texts.T("Größen und Änderungsdatum stammen aus dem Scan. Erweiterte Metadaten werden aktuell gelesen. SHA-256 liest den gesamten Dateiinhalt und kann Cloud-Dateien herunterladen. Links werden nicht verfolgt. Gleiche SHA-256-Werte kennzeichnen identische Inhalte; es wird nichts gelöscht."),TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,0)};options.Children.Add(details);
        fields["SHA-256-Prüfsummen"].ToolTip=Texts.T("SHA-256 liest den gesamten Dateiinhalt und kann Cloud-Dateien herunterladen.");
        if(node.Incomplete){status.Visibility=Visibility.Visible;status.Text=Texts.T("Unvollständiger Scan: Nur erfasste Einträge werden exportiert.");}
        export.Click+=async(_,_)=>await ExportAsync();cancel.Click+=(_,_)=>{if(busy)cancellation?.Cancel();else Close();};Closing+=OnClosing;
    }
    private Grid Row(string label,Control input)
    {
        var grid=new Grid{Margin=new(0,0,0,6)};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(130)});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.Children.Add(new TextBlock{Text=Texts.T(label),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});Grid.SetColumn(input,1);grid.Children.Add(input);input.ToolTip=Texts.T(label);System.Windows.Automation.AutomationProperties.SetName(input,Texts.T(label));options.Children.Add(grid);return grid;
    }
    private void UpdateDepth()
    {
        bool enabled=scope.SelectedIndex==2;depth.IsEnabled=enabled;depth.IsReadOnly=!enabled;depth.IsTabStop=enabled;depth.Focusable=enabled;depthRow.Opacity=enabled?1:.45;
        depth.Cursor=enabled?System.Windows.Input.Cursors.IBeam:System.Windows.Input.Cursors.Arrow;
        depth.ToolTip=Texts.T(enabled?"Maximale Tiefe":"Erst Begrenzte Tiefe unter Umfang auswählen.");ToolTipService.SetShowOnDisabled(depth,true);
    }
    private void ApplyPreset()
    {
        int index=preset.SelectedIndex;updatingPreset=true;
        try
        {
            foreach(var pair in fields)pair.Value.IsChecked=pair.Key is "Vollständige Pfade" or "Dateigröße"||index>=1&&(pair.Key is "Dateiendung" or "Geändert")||index>=2&&(pair.Key is "Auf Datenträger" or "Erstellt" or "Letzter Zugriff" or "Dateiattribute");
        }
        finally {updatingPreset=false;}UpdateEffort();
    }
    private void ManualFieldsChanged()
    {
        if(updatingPreset)return;updatingPreset=true;try{preset.SelectedIndex=3;}finally{updatingPreset=false;}UpdateEffort();
    }
    private void UpdateEffort()
    {
        if(fields.Count<11)return;
        string key=On("SHA-256-Prüfsummen")?"Aufwand: hoch. SHA-256 liest den gesamten Dateiinhalt; große Bestände können deutlich länger dauern.":On("Audio-/Video-Metadaten")?"Aufwand: erhöht. Windows liest Medienmetadaten je Audio-/Videodatei; Dauer und Verfügbarkeit hängen vom Format ab.":On("Erstellt")||On("Letzter Zugriff")||On("Dateiattribute")?"Aufwand: zusätzlich ein Metadatenzugriff pro Eintrag; auf Netzlaufwerken gegebenenfalls langsamer.":"Aufwand: gering. Verwendet vorhandene Scandaten; hauptsächlich Schreibzeit für die Liste.";
        effort.Text=Texts.T(key)+" "+Texts.T("Die tatsächliche Dauer hängt von Anzahl, Dateigrößen und Datenträger ab.");
    }
    internal void SetScopeForTest(int index)=>scope.SelectedIndex=index;
    internal void SelectPresetForTest(int index)=>preset.SelectedIndex=index;
    internal void SetFieldForTest(string key,bool value)=>fields[key].IsChecked=value;
    internal int SelectedPreset=>preset.SelectedIndex;
    internal bool DepthEnabled=>depth.IsEnabled&&!depth.IsReadOnly&&depth.IsTabStop&&depth.Focusable;
    internal bool DepthAligned=>depth.HorizontalAlignment==HorizontalAlignment.Left&&Math.Abs(depth.TranslatePoint(new Point(),scope).X)<1;
    internal string EffortText=>effort.Text;
    private async Task ExportAsync()
    {
        if(scope.SelectedIndex==2&&(!int.TryParse(depth.Text,out int n)||n<1||n>1000)){status.Visibility=Visibility.Visible;status.Text=Texts.T("Bitte eine Tiefe zwischen 1 und 1000 eingeben.");return;}
        var selected=SelectedOptions;
        var picker=new SaveFileDialog{Title=Texts.T("Dateiliste speichern"),Filter=selected.Csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",DefaultExt=selected.Csv?".csv":".txt",AddExtension=true,OverwritePrompt=true,FileName=FileListExport.SuggestedName(node,selected,DateTime.Now)};
        if(picker.ShowDialog(this)!=true)return;
        status.Visibility=Visibility.Visible;busy=true;options.IsEnabled=false;export.IsEnabled=false;cancellation=new();
        var progress=new Progress<FileListProgress>(p=>status.Text=Texts.F("Export: {0:N0} Einträge · {1:N0} Prüfsummen\n{2}",p.Rows,p.Hashes,p.Path));
        try
        {
            var result=await Task.Run(()=>FileListExport.WriteAsync(picker.FileName,node,selected,progress,cancellation.Token));
            status.Text=Texts.F("Exportiert: {0:N0} Einträge · {1:N0} Prüfsummen · {2:N0} Hinweise\n{3}",result.Rows,result.Hashes,result.Issues,picker.FileName);
        }
        catch(OperationCanceledException){status.Text=Texts.T("Export abgebrochen. Die Zieldatei wurde nicht verändert.");}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){status.Text=Texts.T("Export fehlgeschlagen.")+"\n"+ex.Message;}
        finally{busy=false;options.IsEnabled=true;export.IsEnabled=true;cancellation.Dispose();cancellation=null;}
    }
    private void OnClosing(object? sender,CancelEventArgs e){if(busy){e.Cancel=true;cancellation?.Cancel();}}
}
