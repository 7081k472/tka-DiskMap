using System.Windows;
using System.Windows.Controls;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public sealed class IntroductionWindow : Window
{
    private readonly ConfigStore store;
    private readonly bool persist;
    private readonly ComboBox language = new() { MinWidth = 150, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel body = new();
    private readonly Button proceed = new() { IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
    internal string SelectedLanguage
    {
        get => (string)((ComboBoxItem)language.SelectedItem).Tag;
        set => language.SelectedItem = language.Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == value);
    }

    public IntroductionWindow(ConfigStore config, bool persist = true)
    {
        store = config;
        this.persist = persist;
        Width = 660; Height = 600; MinWidth = 400; MinHeight = 350;
        MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        CarbonTheme.StyleWindow(this);
        SetResourceReference(BackgroundProperty, "BackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        var root = new DockPanel { Margin = new(20) }; Content = root;
        root.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        foreach (var (code, name) in new[] { ("en", "English"), ("de", "Deutsch"), ("es", "Español"), ("pt", "Português"), ("fr", "Français") })
            language.Items.Add(new ComboBoxItem { Tag = code, Content = name });
        System.Windows.Automation.AutomationProperties.SetName(language, "Language / Sprache");
        DockPanel.SetDock(language, Dock.Top); root.Children.Add(language);
        DockPanel.SetDock(proceed, Dock.Bottom); root.Children.Add(proceed);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        language.SelectionChanged += (_, _) => Render();
        SelectedLanguage = store.Config.Language;
        proceed.Click += (_, _) => Accept();
    }

    private void Render()
    {
        var text = Introduction.Content[SelectedLanguage]; Title = text[0]; proceed.Content = text[7];
        body.Children.Clear();
        for (int i = 0; i <= 6; i++)
            body.Children.Add(new TextBlock { Text = text[i], TextWrapping = TextWrapping.Wrap,
                FontSize = i == 0 ? 18 : 13, FontWeight = i == 0 || i % 2 == 1 ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new(0, i == 0 || i % 2 == 1 ? 14 : 5, 12, 0) });
    }

    internal void Accept()
    {
        if (!persist) { DialogResult = true; return; }
        var previous = (store.Config.Language, store.Config.IntroductionSeen);
        store.Config.Language = SelectedLanguage; store.Config.IntroductionSeen = true;
        try { store.Save(); UiLocalization.Apply(SelectedLanguage); DialogResult = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (store.Config.Language, store.Config.IntroductionSeen) = previous;
            CarbonDialog.Show(this, Texts.T("Einstellungen konnten nicht neben der EXE gespeichert werden. Der Programmordner muss beschreibbar sein.\n\n") + ex.Message, Title);
            // Leave the introduction available; closing it allows read-only use and retries next time.
        }
    }
}
