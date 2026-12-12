using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

public sealed partial class SettingsWindow
{
    private readonly List<StackPanel> pages=[];
    private readonly List<Button> pageButtons=[];
    private ScrollViewer pageScroll=null!;
    internal bool PageNeedsScroll=>pageScroll.ComputedVerticalScrollBarVisibility==Visibility.Visible;
    internal void ScrollSettingsToEnd()=>pageScroll.ScrollToEnd();
    internal int PageCount=>pages.Count;
    internal double RingSliderWidth=>levels.ActualWidth;
    internal bool PageLabelsValid
    {
        get
        {
            bool Valid(DependencyObject current)
            {
                if(current is TextBlock text&&text.Text.StartsWith("System.Windows.Controls.",StringComparison.Ordinal))return false;
                for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(current);i++)if(!Valid(System.Windows.Media.VisualTreeHelper.GetChild(current,i)))return false;
                return true;
            }
            return Valid(pageScroll);
        }
    }
    internal void ShowPageForTest(int index)=>ShowPage(index);
    private void OrganizeSettings(StackPanel previous,DockPanel root,Button changelog)
    {
        var all=previous.Children.Cast<UIElement>().ToList();previous.Children.Clear();pageScroll=root.Children.OfType<ScrollViewer>().Single();
        pageScroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        var build = new TextBlock { Text=BuildInfo.Display, FontFamily=CarbonTheme.UiFont, FontSize=12,
            HorizontalAlignment=HorizontalAlignment.Right, Margin=new(0,0,0,8), TextWrapping=TextWrapping.Wrap };
        build.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
        DockPanel.SetDock(build,Dock.Top);
        root.Children.Insert(root.Children.IndexOf(pageScroll),build);

        var navigation=new DockPanel { Width=200, Margin=new(0,0,16,0) };
        DockPanel.SetDock(navigation,Dock.Left);
        root.Children.Insert(root.Children.IndexOf(pageScroll),navigation);
        DockPanel.SetDock(changelog,Dock.Bottom);
        navigation.Children.Add(changelog);
        var links=new StackPanel();
        navigation.Children.Add(links);
        links.Children.Add(new SectionHeading { Text=Texts.T("Einstellungen"),Margin=new(8,0,0,8) });
        var labels=new[]{"Allgemein","Ordner","Scan","Integration","Über"};
        for(int i=0;i<labels.Length;i++)
        {
            int index=i;
            var button=new Button { Content=Texts.T(labels[i]), Style=(Style)FindResource("IconNavigation"),
                ToolTip=Texts.T(labels[i]), Margin=new(0,0,0,4) };
            AutomationProperties.SetName(button,Texts.T(labels[i]));
            button.Click+=(_,_)=>ShowPage(index);
            links.Children.Add(button);
            pageButtons.Add(button);
            pages.Add(new StackPanel { Margin=new(12) });
        }
        var card=new Border { CornerRadius=new(6), BorderThickness=new(1) };
        card.SetResourceReference(Border.BackgroundProperty,"SurfaceBrush");
        card.SetResourceReference(Border.BorderBrushProperty,"BorderBrush");
        int contentIndex=root.Children.IndexOf(pageScroll);
        root.Children.Remove(pageScroll);
        card.Child=pageScroll;
        root.Children.Insert(contentIndex,card);
        int page=0;Control? lastInput=null;UIElement? configNote=null;UIElement? pathsNote=null;
        for(int i=0;i<all.Count;i++)
        {
            var item=all[i];
            if(i==0)continue; // Native caption already names the dialog.
            if(i==1){configNote=item;continue;}
            if(item is SectionHeading section)
            {
                string key=section.Text;
                page=key==Texts.T("Favoriten & Startordner")?1:key==Texts.T("Scan")?2:key==Texts.T("Darstellung")?0:key==Texts.T("Explorer-Integration")?3:4;
                lastInput=null;if(page==1){section.Margin=new(0,0,0,8);pages[page].Children.Add(section);}continue;
            }
            if(item is TextBlock note&&note.Text==Texts.T("Ordner innerhalb des Programmordners werden relativ gespeichert und wandern beim Verschieben mit. Externe Favoriten behalten ihren Zielpfad.")){pathsNote=item;continue;}
            if(item is TextBlock label&&i+1<all.Count&&all[i+1] is Control input&&(input is ComboBox||input==levels))
            {
                input.Margin=new Thickness(0);lastInput=input;
                var row=new Grid{Margin=new(0,0,0,8)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(165)});row.ColumnDefinitions.Add(new ColumnDefinition());
                label.Margin=new(0,0,8,0);label.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(label);
                Grid.SetColumn(input,1);row.Children.Add(input);pages[page].Children.Add(row);i++;
                if(input==levels&&i+1<all.Count&&all[i+1] is TextBlock readout)
                {
                    row.Children.Remove(input);var sliderRow=new Grid();sliderRow.ColumnDefinitions.Add(new ColumnDefinition());sliderRow.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});Grid.SetColumn(input,0);sliderRow.Children.Add(input);readout.Margin=new(8,0,0,0);readout.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(readout,1);sliderRow.Children.Add(readout);Grid.SetColumn(sliderRow,1);row.Children.Add(sliderRow);i++;
                }
                continue;
            }
            if(page==0&&item is TextBlock hint&&lastInput is not null)
            {
                lastInput.ToolTip=hint.Text;AutomationProperties.SetHelpText(lastInput,hint.Text);
                lastInput=null;continue;
            }

            if(item==cacheLastScan){pages[2].Children.Add(item);if(i+1<all.Count&&all[i+1] is TextBlock cacheHint){pages[2].Children.Add(cacheHint);i++;}lastInput=null;continue;}
            if(item==favoritesBox){favoritesBox.Height=96;favoritesBox.MinHeight=64;favoritesBox.MaxHeight=96;var style=new Style(typeof(ListBoxItem),(Style)FindResource(typeof(ListBoxItem)));style.Setters.Add(new Setter(ToolTipProperty,new Binding()));favoritesBox.ItemContainerStyle=style;}
            pages[page].Children.Add(item);lastInput=null;
        }
        if(pathsNote is not null)pages[1].Children.Add(pathsNote);if(configNote is not null)pages[4].Children.Add(configNote);
        var general=pages[0];
        var priority=new[]{colorScheme,theme,spacing,language}.Select(control=>general.Children.OfType<Grid>().Single(row=>row.Children.Contains(control))).ToArray();
        foreach(var row in priority.Reverse()){general.Children.Remove(row);general.Children.Insert(0,row);}
        var previewNote=new TextBlock { Text=Texts.T("Farbschema und Erscheinung werden sofort als Vorschau angezeigt. Anwenden speichert alle Einstellungen."),TextWrapping=TextWrapping.Wrap,FontSize=12, Margin=new(0,0,0,8) };
        previewNote.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
        general.Children.Insert(priority.Length,previewNote);
        ShowPage(0);
    }
    private void ShowPage(int index)
    {
        pageScroll.Content=pages[index];pageScroll.ScrollToTop();TextScaling.Apply(pages[index]);
        for(int i=0;i<pageButtons.Count;i++)
        {
            pageButtons[i].SetResourceReference(BackgroundProperty,i==index?"AccentSoftBrush":"ClearBrush");pageButtons[i].SetResourceReference(ForegroundProperty,i==index?"AccentTextBrush":"TextBrush");AutomationProperties.SetItemStatus(pageButtons[i],i==index?Texts.T("Ausgewählt"):"");
        }
    }
}
