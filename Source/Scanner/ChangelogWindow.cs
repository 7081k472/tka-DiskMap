using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

internal sealed class ChangelogWindow : Window
{
    internal string BuildHeading { get; private set; } = "";

    public ChangelogWindow(Window owner)
    {
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = Texts.T("Changelog") + " · tka-DiskMap";
        Width = 600;
        Height = Math.Min(640, SystemParameters.WorkArea.Height * .9);
        MinWidth = 350;
        MinHeight = 280;
        CarbonTheme.StyleWindow(this);

        var root = new DockPanel { Margin = new Thickness(16) };
        root.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        Content = root;

        var close = new Button
        {
            Content = Texts.T("Schließen"), IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0), Style = (Style)FindResource("AccentButton")
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);

        var heading = new TextBlock { Text = Texts.T("Changelog"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);

        var document = new FlowDocument { PagePadding = new Thickness(0), FontFamily = CarbonTheme.UiFont, ColumnWidth = double.PositiveInfinity, FontSize = 13 };
        document.SetResourceReference(FlowDocument.ForegroundProperty, "TextBrush");
        System.Windows.Documents.List? bullets = null;
        foreach (var line in Changelog.Text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.StartsWith("- ") || line.StartsWith("• "))
            {
                if (bullets is null)
                {
                    bullets = new System.Windows.Documents.List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0,0,0,8), Padding = new Thickness(22,0,0,0) };
                    document.Blocks.Add(bullets);
                }
                bullets.ListItems.Add(new ListItem(new Paragraph(new Run(line[2..])) { Margin = new Thickness(0,0,0,3) }));
                continue;
            }

            if(BuildHeading.Length==0)BuildHeading=line;
            bullets = null;
            var paragraph = new Paragraph(new Run(line)) { FontFamily = CarbonTheme.UiFont, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,16,0,6) };
            paragraph.SetResourceReference(Paragraph.ForegroundProperty, "AccentTextBrush");
            document.Blocks.Add(paragraph);
        }

        var reader = new FlowDocumentScrollViewer { Document = document, IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        reader.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        var card = new Border { Child = reader, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(12) };
        card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        root.Children.Add(card);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); }
        };
    }
}
