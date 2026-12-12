using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Scanner.Core;
using Scanner.Services;
using Scanner.Design;

namespace Scanner;

public sealed partial class SettingsWindow : Window
{
    private readonly ConfigStore store;
    private readonly List<string> favorites;
    private readonly ListBox favoritesBox = new() { MaxHeight = 120, FontFamily = CarbonTheme.UiFont, FontSize = 12 };
    private readonly ComboBox startup = new() { Margin = new(0, 8, 0, 0) };
    private readonly CheckBox autoScan = new() { Content = Scanner.Core.Texts.T("Startordner beim Öffnen automatisch untersuchen") };
    private readonly CheckBox cacheLastScan = new() { Content=Texts.T("Letzten Scan für Schnellstart speichern und beim Start aktualisieren") };
    private readonly CheckBox exactAllocation = new() { Content = Scanner.Core.Texts.T("Datenträgerbelegung exakt erfassen (langsamer)") };
    private readonly ComboBox metric = new() { Margin = new(0, 4, 0, 0) };
    private readonly ComboBox sort = new() { Margin = new(0, 4, 0, 0) };
    private readonly ComboBox fontSize = new() {Margin=new(0,4,0,0)};
    internal string SelectedFontSize {get=>(string)((ComboBoxItem)fontSize.SelectedItem).Tag;set=>fontSize.SelectedItem=fontSize.Items.Cast<ComboBoxItem>().Single(i=>(string)i.Tag==value);}
    private readonly ComboBox theme = new() { Margin = new(0, 8, 0, 0) };
    private readonly ComboBox colorScheme = new() { Margin = new(0, 8, 0, 0) };
    internal string SelectedColorScheme { get => (string)((ComboBoxItem)colorScheme.SelectedItem).Tag; set => colorScheme.SelectedItem=colorScheme.Items.Cast<ComboBoxItem>().Single(i=>(string)i.Tag==value); }
    private readonly ComboBox spacing = new();
    internal bool SelectedCompactSpacing { get=>spacing.SelectedIndex==1; set=>spacing.SelectedIndex=value?1:0; }
    private readonly ComboBox language = new() { Margin = new(0, 4, 0, 0) };
    internal string SelectedLanguage { get => (string)((ComboBoxItem)language.SelectedItem).Tag; set => language.SelectedItem = language.Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == value); }
    private readonly Slider levels = new() { Minimum = 3, Maximum = 12, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new(0, 12, 0, 0) };
    private readonly TextBlock integrationStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 8) };
    private readonly Button install = new() { Margin = new(0, 0, 8, 0) };
    private readonly Button remove = new() { Content = Scanner.Core.Texts.T("Entfernen") };
    internal SizeMetric SelectedMetric
    {
        get => (SizeMetric)((ComboBoxItem)metric.SelectedItem).Tag;
        set => metric.SelectedIndex = value == SizeMetric.Logical ? 0 : 1;
    }
    internal void SaveForUiTest() => Save_Click(this, new RoutedEventArgs());

    public SettingsWindow(ConfigStore config)
    {
        store = config; favorites = [..store.Config.Favorites];
        Title = Scanner.Core.Texts.T("tka-DiskMap · Einstellungen"); Width = 740; Height = Math.Max(480,600*FontProfile.Factor(store.Config.FontSize)); MinWidth = 620; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "BackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        CarbonTheme.StyleWindow(this);
        var root = new DockPanel { Margin = new Thickness(16) };
        var frame = new Border { Child = root }; frame.SetResourceReference(Border.BackgroundProperty,"BackgroundBrush"); Content = frame;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 16, 0, 0) };
        var cancel = new Button { Content = Scanner.Core.Texts.T("Abbrechen"), IsCancel = true, Margin = new(0, 0, 8, 0) };
        var save = new Button { Content = Scanner.Core.Texts.T("Anwenden"), IsDefault = true, Style = (Style)FindResource("AccentButton") };
        SetButtonIcon(save,"save");SetButtonIcon(cancel,"close");
        save.Click += Save_Click; footer.Children.Add(cancel); footer.Children.Add(save);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var content = new StackPanel { Margin=new Thickness(0,0,12,0) }; root.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Text(content, Scanner.Core.Texts.T("Einstellungen"), 20, true);
        Hint(content, Texts.F("Einstellungen bleiben in {0} neben dem Programm.", Path.GetFileName(store.FilePath)));
        Text(content, Texts.T("Sprache"), 13, margin: new(0, 12, 0, 0));
        foreach (var item in new[] { ("en", "English"), ("de", "Deutsch"), ("es", "Español"), ("pt", "Português"), ("fr", "Français") })
            language.Items.Add(new ComboBoxItem { Tag = item.Item1, Content = item.Item1=="en"?item.Item2+" "+Texts.T("(Standard)"):item.Item2 });
        SelectedLanguage = store.Config.Language; content.Children.Add(language);
        Hint(content, Texts.T("Die Sprache wird beim Speichern sofort übernommen."));
        Text(content,Texts.T("Kompaktheit der gesamten App"),13);
        foreach(var (name,label) in new[]{("UltraCompact","Ultrakompakt · sehr klein (80 %)"),("Compact","Kompakt · klein (90 %)"),("Medium","Medium · Standard (100 %)"),("Large","Groß (120 %)")})fontSize.Items.Add(new ComboBoxItem{Tag=name,Content=Texts.T(label)});
        SelectedFontSize=store.Config.FontSize;content.Children.Add(fontSize);System.Windows.Automation.AutomationProperties.SetName(fontSize,Texts.T("Kompaktheit der gesamten App"));
        Hint(content,Texts.T("Passt Schrift, Innenabstände, Zwischenräume und Bedienelemente in der gesamten App an. Windows-Textvergrößerung wirkt zusätzlich auf die Schrift."));

        Hint(content, "Ordner innerhalb des Programmordners werden relativ gespeichert und wandern beim Verschieben mit. Externe Favoriten behalten ihren Zielpfad.");
        Section(content, "Favoriten & Startordner");
        favoritesBox.ItemsSource = favorites.ToArray(); content.Children.Add(favoritesBox);
        var favoriteActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 12) };
        var add = new Button { Content = Scanner.Core.Texts.T("Ordner hinzufügen"), Margin = new(0, 0, 8, 0) };
        add.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = Scanner.Core.Texts.T("Favoritenordner festlegen") };
            if (dialog.ShowDialog(this) != true) return;
            if (!favorites.Contains(dialog.FolderName, StringComparer.OrdinalIgnoreCase)) favorites.Add(dialog.FolderName);
            RefreshChoices();
        };
        var delete = new Button { Content = Scanner.Core.Texts.T("Entfernen") }; delete.Click += (_, _) => { if (favoritesBox.SelectedItem is string path) { favorites.Remove(path); RefreshChoices(); } };
        SetButtonIcon(add,"addfolder");SetButtonIcon(delete,"trash");SetButtonIcon(remove,"trash");
        favoriteActions.Children.Add(add); favoriteActions.Children.Add(delete); content.Children.Add(favoriteActions);
        Text(content, Scanner.Core.Texts.T("Startordner"), 13); content.Children.Add(startup);
        RefreshChoices(); startup.SelectedValue = store.Config.StartupFolder ?? "";
        autoScan.IsChecked = store.Config.ScanOnStartup; content.Children.Add(autoScan);
        cacheLastScan.IsChecked=store.Config.CacheLastScan;content.Children.Add(cacheLastScan);Hint(content,Texts.T("Optionaler Scan-Cache unter Data neben der EXE. Enthält Dateinamen und Größen. Ältere Ergebnisse bleiben bis zur Aktualisierung schreibgeschützt."));
        Section(content, Scanner.Core.Texts.T("Scan")); exactAllocation.IsChecked=store.Config.ExactAllocation; content.Children.Add(exactAllocation); Hint(content, Scanner.Core.Texts.T("Schneller Scan: Dateigrößen exakt, normale Dateien ohne zusätzlichen Handle. Datenträgerbelegung wird auf Cluster gerundet und als Schätzung gekennzeichnet. Komprimierte Dateien, Sparse-Dateien und Dateiverknüpfungen werden weiterhin genau abgefragt. Die Auswahl gilt ab dem nächsten Scan."));
        Section(content, Scanner.Core.Texts.T("Darstellung"));
        Text(content, Scanner.Core.Texts.T("Größenart im Diagramm"), 13);
        metric.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Dateigröße"), Tag = SizeMetric.Logical });
        metric.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Auf Datenträger"), Tag = SizeMetric.Allocated });
        metric.SelectedIndex = store.Config.SizeMetric == SizeMetric.Logical ? 0 : 1; content.Children.Add(metric);
        Text(content, Scanner.Core.Texts.T("Sortierung der Segmente"), 13, margin: new(0, 12, 0, 0));
        sort.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Größe"), Tag = "Size" }); sort.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Name"), Tag = "Name" });
        sort.SelectedIndex=store.Config.SortBy=="Name"?1:0;content.Children.Add(sort);
        Text(content, Scanner.Core.Texts.T("Farbschema"), 13, margin: new(0, 12, 0, 0));
        colorScheme.Items.Add(new ComboBoxItem{Content=Texts.T("A · Orange / Blau (Standard)"),Tag="classic"});
        colorScheme.Items.Add(new ComboBoxItem{Content=Texts.T("B · Petrol / Amber"),Tag="quiet"});
        SelectedColorScheme=store.Config.ColorScheme;content.Children.Add(colorScheme);
        Text(content,Texts.T("Erscheinungsbild"),13,margin:new(0,12,0,0));
        theme.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Windows-Einstellung (Standard)"), Tag = "System" });
        theme.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Hell"), Tag = "Light" });
        theme.Items.Add(new ComboBoxItem { Content = Scanner.Core.Texts.T("Dunkel"), Tag = "Dark" });
        theme.SelectedItem = theme.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == store.Config.Theme); content.Children.Add(theme);
        Text(content,Texts.T("Abstände"),14);
        spacing.Items.Add(new ComboBoxItem{Content=Texts.T("Normal (Standard)")});
        spacing.Items.Add(new ComboBoxItem{Content=Texts.T("Kompakt")});
        SelectedCompactSpacing=store.Config.CompactSpacing;content.Children.Add(spacing);
        System.Windows.Automation.AutomationProperties.SetName(spacing,Texts.T("Abstände"));
        Text(content, Scanner.Core.Texts.T("Sichtbare Ringebenen"), 13, margin: new(0, 16, 0, 0));
        levels.Value = store.Config.RingLevels; content.Children.Add(levels);
        var levelLabel = new TextBlock { FontFamily = CarbonTheme.UiFont, Text = Texts.F("{0} Ebenen", store.Config.RingLevels), Margin = new(0, 4, 0, 0) };
        levels.ValueChanged += (_, _) => levelLabel.Text = Texts.F("{0} Ebenen", (int)levels.Value); content.Children.Add(levelLabel);
        Hint(content, Scanner.Core.Texts.T("Der Scan behält sämtliche erfassten Einträge. Das Diagramm begrenzt nur die sichtbaren Ebenen und sehr kleine Segmente."));
        Section(content, Scanner.Core.Texts.T("Explorer-Integration"));
        Hint(content, Scanner.Core.Texts.T("„Mit tka-DiskMap untersuchen“ für Ordner, Laufwerke und den Ordnerhintergrund. Nur für deinen Windows-Benutzer, ohne Administratorrechte. Unter Windows 11 erscheint der Eintrag gegebenenfalls unter „Weitere Optionen anzeigen“."));
        content.Children.Add(integrationStatus);
        var actions = new StackPanel { Orientation = Orientation.Horizontal }; actions.Children.Add(install); actions.Children.Add(remove); content.Children.Add(actions);
        install.Click += (_, _) => ChangeIntegration(true); remove.Click += (_, _) => ChangeIntegration(false);
        RefreshIntegration();
        Hint(content, Scanner.Core.Texts.T("Nach Verschieben der EXE die Integration hier aktualisieren. Vor dem Entfernen des Programms den Eintrag wieder entfernen."));
        Section(content, Scanner.Core.Texts.T("Über tka-DiskMap"));
        var introduction = new Button { Content = Introduction.Content[store.Config.Language][8], HorizontalAlignment = HorizontalAlignment.Left };
        introduction.Click += (_, _) =>
        {
            var intro = new IntroductionWindow(store, persist: false) { Owner = this };
            if (intro.ShowDialog() == true) SelectedLanguage = intro.SelectedLanguage;
        };
        content.Children.Add(introduction);
        var manual=new Button { Content=Texts.T("Kurzvorstellung & Anleitung"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0) };
        manual.Click+=(_,_)=>new ManualWindow { Owner=this }.ShowDialog();content.Children.Add(manual);
        var version = new TextBlock { Text = BuildInfo.Display + " · Windows x64", FontFamily = CarbonTheme.UiFont, FontSize = 12, Margin = new Thickness(0, 4, 0, 4) };
        version.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); content.Children.Add(version);
        Hint(content, Scanner.Core.Texts.T("Dateigröße und Datenträgerbelegung werden getrennt erfasst. Verzeichnisverknüpfungen werden nicht verfolgt. Es gibt keine Telemetrie oder automatischen Updates."));
        var licenses=new Button{Content=Scanner.Core.Texts.T("Lizenzen der eingebetteten Laufzeit"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,8,0,0)};
        licenses.Click+=(_,_)=>
        {
            var assembly=typeof(SettingsWindow).Assembly;var texts=new List<string>();
            foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.Contains(".Notices."))){using var stream=assembly.GetManifestResourceStream(name)!;using var reader=new StreamReader(stream);texts.Add(name+"\n\n"+reader.ReadToEnd());}
            CarbonDialog.Document(this,Scanner.Core.Texts.T("Lizenzen"),string.Join("\n\n",texts)).ShowDialog();
        };
        content.Children.Add(licenses);
        var changelog = new Button { Content = Texts.T("Changelog anzeigen"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
        changelog.Click += (_, _) => CreateChangelogWindow().ShowDialog();
        OrganizeSettings(content,root,changelog);
        colorScheme.SelectionChanged += (_, _) => PreviewTheme();
        theme.SelectionChanged += (_, _) => PreviewTheme();
        spacing.SelectionChanged += (_, _) => ApplySpacing(SelectedCompactSpacing);
        Closed += (_, _) => { ApplySpacing(store.Config.CompactSpacing); ApplySettingsTheme(store.Config.Theme, store.Config.ColorScheme); };
        foreach(var (control,label) in new (DependencyObject,string)[]{(language,"Sprache"),(colorScheme,"Farbschema"),(theme,"Erscheinungsbild"),(metric,"Größenart im Diagramm"),(sort,"Sortierung der Segmente"),(startup,"Startordner"),(levels,"Sichtbare Ringebenen"),(favoritesBox,"Favoriten & Startordner")})
            System.Windows.Automation.AutomationProperties.SetName(control,Texts.T(label));
    }

    internal ComboBox MetricControl => metric;
    private static void SetButtonIcon(Button button,string kind)
    {
        button.MinHeight=30;string label=button.Content?.ToString()??"";var panel=new StackPanel {Orientation=Orientation.Horizontal};
        panel.Children.Add(new LineIcon {Kind=kind,Width=20,Height=20,Margin=new Thickness(0,0,8,0)});panel.Children.Add(new TextBlock {Text=label});
        button.Content=panel;button.ToolTip=label;System.Windows.Automation.AutomationProperties.SetName(button,label);
    }
    internal Window CreateChangelogWindow() => new ChangelogWindow(this);

    private static void ApplySpacing(bool compact)
    {
        InterfaceDensity.Compact=compact;
        TextScaling.Refresh();
    }

    private void PreviewTheme()
    {
        if(theme.SelectedItem is ComboBoxItem mode)
            ApplySettingsTheme((string)mode.Tag,SelectedColorScheme);
    }

    private static void ApplySettingsTheme(string mode, string scheme)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        CarbonTheme.Apply(mode == "Dark" || mode == "System" && key?.GetValue("AppsUseLightTheme") is 0, scheme);
    }

    private void RefreshChoices()
    {
        string selected = startup.SelectedValue as string ?? store.Config.StartupFolder ?? "";
        favoritesBox.ItemsSource = favorites.ToArray();
        startup.ItemsSource = new[] { new FavoriteChoice("") }.Concat(favorites.Select(p => new FavoriteChoice(p))).Select(p=>new ComboBoxItem{Content=p.Name,Tag=p.Path}).ToList();
        startup.DisplayMemberPath = ""; startup.SelectedValuePath = "Tag";
        startup.SelectedValue = favorites.Contains(selected) ? selected : "";
    }
    private void RefreshIntegration()
    {
        try
        {
            var status = ExplorerIntegration.Status();
            integrationStatus.Text = status.Enabled ? status.CurrentLocation ? Scanner.Core.Texts.T("Aktiv · verweist auf diese EXE") : Scanner.Core.Texts.T("Aktiv · Programmpfad muss aktualisiert werden") : Scanner.Core.Texts.T("Nicht aktiviert");
            install.Content = status.Enabled ? Scanner.Core.Texts.T("Programmpfad aktualisieren") : Scanner.Core.Texts.T("Aktivieren");
            remove.IsEnabled = status.Enabled;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { integrationStatus.Text = ex.Message; install.IsEnabled = remove.IsEnabled = false; }
    }
    private void ChangeIntegration(bool enabled)
    {
        try { if (enabled) ExplorerIntegration.Enable(); else ExplorerIntegration.Disable(); RefreshIntegration(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { CarbonDialog.Show(this, ex.Message, Scanner.Core.Texts.T("Explorer-Integration"), MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var previous=(Favorites:store.Config.Favorites,Startup:store.Config.StartupFolder,Auto:store.Config.ScanOnStartup,Theme:store.Config.Theme,Scheme:store.Config.ColorScheme,Levels:store.Config.RingLevels,Font:store.Config.FontSize,Cache:store.Config.CacheLastScan,Exact:store.Config.ExactAllocation,Metric:store.Config.SizeMetric,Sort:store.Config.SortBy,Spacing:store.Config.CompactSpacing);
        store.Config.Favorites = [..favorites]; store.Config.StartupFolder = startup.SelectedValue is string value && value.Length > 0 ? value : null;
        store.Config.ScanOnStartup = autoScan.IsChecked == true; store.Config.Theme = (string)((ComboBoxItem)theme.SelectedItem).Tag;
        store.Config.CompactSpacing=SelectedCompactSpacing;
        store.Config.FontSize=SelectedFontSize;store.Config.CacheLastScan=cacheLastScan.IsChecked==true;store.Config.ColorScheme=SelectedColorScheme;
        store.Config.RingLevels = (int)levels.Value; store.Config.ExactAllocation=exactAllocation.IsChecked==true; store.Config.SizeMetric=(SizeMetric)((ComboBoxItem)metric.SelectedItem).Tag; store.Config.SortBy=(string)((ComboBoxItem)sort.SelectedItem).Tag;
        string previousLanguage = store.Config.Language; store.Config.Language = SelectedLanguage;
        try { store.Save(); UiLocalization.Apply(store.Config.Language); DialogResult = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { store.Config.Language=previousLanguage;store.Config.Favorites=previous.Favorites;store.Config.StartupFolder=previous.Startup;store.Config.ScanOnStartup=previous.Auto;store.Config.Theme=previous.Theme;store.Config.ColorScheme=previous.Scheme;store.Config.RingLevels=previous.Levels;store.Config.FontSize=previous.Font;store.Config.CacheLastScan=previous.Cache;store.Config.ExactAllocation=previous.Exact;store.Config.SizeMetric=previous.Metric;store.Config.SortBy=previous.Sort;store.Config.CompactSpacing=previous.Spacing;CarbonDialog.Show(this, Scanner.Core.Texts.T("Die Konfiguration konnte nicht gespeichert werden.\n\n") + ex.Message, Scanner.Core.Texts.T("Einstellungen"), MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    private static void Text(Panel parent, string text, double size, bool bold = false, Thickness? margin = null)
    {
        var block = new TextBlock { Text = Texts.T(text), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = margin ?? new(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };
        parent.Children.Add(block);
    }
    private void Hint(Panel parent, string text)
        => parent.Children.Add(new TextBlock { Text = Texts.T(text), Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 8, 4) });
    private static void Section(Panel parent, string title) => parent.Children.Add(new SectionHeading { Text = Texts.T(title), Margin = new Thickness(0, 24, 0, 12) });
}





