using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Scanner.Core;
using Scanner.Design;

namespace Scanner;

// The HTML file is the content source for both the shipped manual and this native
// WPF reader. No WebView, browser process, scripts, or installed runtime is needed.
public sealed class ManualWindow : Window
{
    internal FlowDocumentScrollViewer Reader { get; } = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsToolBarVisible = false };
    internal string ContentSource { get; private set; } = "Embedded";
    internal int ImageCount { get; private set; }
    internal string PlainText => new TextRange(Reader.Document.ContentStart, Reader.Document.ContentEnd).Text;
    internal int SectionCount { get; private set; }
    internal string HtmlContent { get; private set; } = "";
    private string? externalRoot;
    private readonly Dictionary<string,Block> anchors=[];
    private static ScrollViewer? FindScrollViewer(DependencyObject current)
    {
        if(current is ScrollViewer scroll)return scroll;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(current);i++)
        {
            var found=FindScrollViewer(VisualTreeHelper.GetChild(current,i));
            if(found is not null)return found;
        }
        return null;
    }

    internal void ScrollToEnd()=>FindScrollViewer(Reader)?.ScrollToEnd();
    internal double ScrollOffset=>FindScrollViewer(Reader)?.VerticalOffset??0;

    private void ScrollManual(object sender,MouseWheelEventArgs e)
    {
        int lines=SystemParameters.WheelScrollLines;
        if(lines<=0 || (Keyboard.Modifiers & ModifierKeys.Control)!=0 || FindScrollViewer(Reader) is not { ScrollableHeight: > 0 } scroll)return;
        const double wheelNotch=120;
        const double pixelsPerLine=24;
        scroll.ScrollToVerticalOffset(Math.Clamp(scroll.VerticalOffset-e.Delta/wheelNotch*lines*pixelsPerLine,0,scroll.ScrollableHeight));
        e.Handled=true;
    }

    public ManualWindow(bool embeddedOnly = false)
    {
        Title = Texts.T("Kurzvorstellung & Anleitung")+" · tka-DiskMap"; Width=Math.Min(960,SystemParameters.WorkArea.Width*.92);Height=SystemParameters.WorkArea.Height*.9;MinWidth=520;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;CarbonTheme.StyleWindow(this);
        string fileName=Texts.Language=="en"?"index.html":$"index-{Texts.Language}.html";
        string? html=null;
        if(!embeddedOnly)
        {
            var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","Description und Manual"));
            try
            {
                var candidate=File.ReadAllText(Path.Combine(root,fileName));
                // Do not show stale documentation from another release.
                if(candidate.Contains(BuildInfo.Display,StringComparison.Ordinal)) { ParseHtml(candidate);html=candidate;externalRoot=root;ContentSource="External"; }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
        }
        html ??= ReadEmbeddedText(fileName) ?? ReadEmbeddedText("index.html") ?? throw new InvalidOperationException("Embedded manual is missing.");
        HtmlContent=Regex.Replace(html,@"[vV]\d+(?:\.\d+){2,3} \d{4}-\d{2}-\d{2} \d{2}:\d{2} (?:\[)?(?:CET|CEST)(?:\])?",BuildInfo.Display);
        var document=new FlowDocument { PagePadding=new Thickness(0), FontFamily=CarbonTheme.UiFont, FontSize=14, ColumnWidth=1000000,TextAlignment=TextAlignment.Left };
        document.SetResourceReference(FlowDocument.ForegroundProperty,"TextBrush");
        document.SetResourceReference(FlowDocument.BackgroundProperty,"SurfaceBrush");
        var xml=ParseHtml(HtmlContent);
        foreach(var child in xml.Root!.Elements()) Render(child,document.Blocks);
        TextScaling.Apply(document);Reader.Document=document;
        Reader.PreviewMouseWheel+=ScrollManual;
        var rootPanel=new DockPanel { Margin=new Thickness(12) };
        rootPanel.SetResourceReference(Panel.BackgroundProperty,"BackgroundBrush");
        Reader.SetResourceReference(Control.BackgroundProperty,"SurfaceBrush");
        var footer=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0) };
        var version=new TextBlock { Text=BuildInfo.Display,FontFamily=CarbonTheme.UiFont,FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0) };
        var close=new Button { Content=Texts.T("Schließen"),IsCancel=true };close.Click+=(_,_)=>Close();
        footer.Children.Add(version);footer.Children.Add(close);DockPanel.SetDock(footer,Dock.Bottom);rootPanel.Children.Add(footer);
        close.Style=(Style)FindResource("AccentButton");
        var heading=new TextBlock{Text="tka-DiskMap · "+BuildInfo.Display,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12),TextWrapping=TextWrapping.Wrap};DockPanel.SetDock(heading,Dock.Top);rootPanel.Children.Add(heading);
        var card=new Border{Child=Reader,Padding=new Thickness(16),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};card.SetResourceReference(Border.BackgroundProperty,"SurfaceBrush");card.SetResourceReference(Border.BorderBrushProperty,"BorderBrush");rootPanel.Children.Add(card);Content=rootPanel;
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){Close();e.Handled=true;}};
    }
    private static XDocument ParseHtml(string html)
    {
        html=Regex.Replace(html,@"<!doctype[^>]*>","",RegexOptions.IgnoreCase);
        html=Regex.Replace(html,@"<(meta|img|br|hr)\b([^>]*?)(?<!/)>","<$1$2 />",RegexOptions.IgnoreCase);
        return XDocument.Parse(html);
    }
    private static string? ReadEmbeddedText(string name)
    {
        using var stream=Embedded(name, required:false);if(stream is null)return null;using var reader=new StreamReader(stream);return reader.ReadToEnd();
    }
    private static Stream? Embedded(string name,bool required=true)
    {
        var assembly=typeof(ManualWindow).Assembly;
        var resource=assembly.GetManifestResourceNames().SingleOrDefault(n=>n.Replace('\\','/')=="Manual/"+name.Replace('\\','/'));
        if(resource is not null)return assembly.GetManifestResourceStream(resource);
        return required?throw new InvalidOperationException("Embedded manual asset missing: "+name):null;
    }
    private void Render(XElement element,BlockCollection blocks)
    {
        string tag=element.Name.LocalName;
        if(tag is "meta" or "title" or "style" or "script") return;
        if(tag=="section")
        {
            var section=new Section();foreach(var child in element.Elements())Render(child,section.Blocks);
            if((string?)element.Attribute("id") is string id)anchors[id]=section;blocks.Add(section);return;
        }
        if(tag=="nav")
        {
            var nav=new Paragraph{Margin=new Thickness(0,8,0,16)};
            foreach(var link in element.Elements("a")){if(nav.Inlines.Count>0)nav.Inlines.Add(new Run("  ·  "));foreach(var inline in Inlines(link))nav.Inlines.Add(inline);}
            blocks.Add(nav);return;
        }
        if(tag is "ol" or "ul")
        {
            var list=new System.Windows.Documents.List{MarkerStyle=tag=="ol"?TextMarkerStyle.Decimal:TextMarkerStyle.Disc,Padding=new Thickness(24,0,0,0),Margin=new Thickness(0,4,0,12)};
            foreach(var li in element.Elements("li"))list.ListItems.Add(new ListItem(Paragraph(li)){Margin=new Thickness(0,0,0,8)});
            blocks.Add(list);return;
        }
        if(tag=="table")
        {
            var table=new Table{CellSpacing=0,Margin=new Thickness(0,8,0,16)};int count=element.Descendants("tr").Select(row=>row.Elements().Count()).DefaultIfEmpty(2).Max();
            for(int i=0;i<count;i++)table.Columns.Add(new TableColumn{Width=new GridLength(i==0?1:3,GridUnitType.Star)});
            var rows=new TableRowGroup();table.RowGroups.Add(rows);
            foreach(var row in element.Descendants("tr")){var r=new TableRow();foreach(var cell in row.Elements()){var c=new TableCell(Paragraph(cell)){Padding=new Thickness(8),BorderThickness=new Thickness(0,0,0,1)};c.SetResourceReference(TableCell.BorderBrushProperty,"BorderBrush");if(cell.Name.LocalName=="th"){c.FontWeight=FontWeights.SemiBold;c.SetResourceReference(TableCell.BackgroundProperty,"SurfaceAltBrush");}r.Cells.Add(c);}rows.Rows.Add(r);}
            blocks.Add(table);return;
        }
        if(tag=="img")
        {
            string name=Path.GetFileName((string?)element.Attribute("src") ?? "");
            Stream? stream=null;
            if(externalRoot is not null)try{stream=File.OpenRead(Path.Combine(externalRoot,"images",name));}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
            using var imageStream=stream??Embedded("images/"+name);
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=imageStream;bitmap.EndInit();bitmap.Freeze();
            var image=new Image { Source=bitmap,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxWidth=700,MaxHeight=440,Margin=new Thickness(0,12,0,8) };
            System.Windows.Automation.AutomationProperties.SetName(image,(string?)element.Attribute("alt")??name);
            blocks.Add(new BlockUIContainer(image));ImageCount++;return;
        }
        if(tag is "h1" or "h2" or "h3" or "p" or "li" or "tr" or "figcaption" or "footer" || tag=="div"&&(string?)element.Attribute("class")=="build" || tag=="span"&&(string?)element.Attribute("class")=="label")
        {
            string text=tag=="tr"?string.Join(" — ",element.Elements().Select(e=>e.Value.Trim())):element.Value.Trim();
            if(text.Length==0)return;
            var paragraph=Paragraph(element);paragraph.Margin=new Thickness(0,tag.StartsWith('h')?18:4,0,8);
            if(tag is "h1" or "h2" or "h3") {paragraph.FontSize=tag=="h1"?20:14;paragraph.FontWeight=FontWeights.SemiBold;if(tag=="h2")SectionCount++;}
            if(tag is "figcaption" or "footer"){paragraph.FontSize=12;paragraph.SetResourceReference(TextElement.ForegroundProperty,"MutedBrush");}
            blocks.Add(paragraph);return;
        }
        foreach(var child in element.Elements()) Render(child,blocks);
    }
    private Paragraph Paragraph(XElement element)
    {
        var p=new Paragraph{Margin=new Thickness(0,4,0,12)};foreach(var inline in Inlines(element))p.Inlines.Add(inline);return p;
    }
    private IEnumerable<Inline> Inlines(XNode node)
    {
        if(node is XText text){yield return new Run(Regex.Replace(text.Value,@"\s+"," "));yield break;}
        if(node is not XElement e)yield break;
        string tag=e.Name.LocalName;if(tag=="img")yield break;if(tag=="br"){yield return new LineBreak();yield break;}
        if(tag=="a"&&((string?)e.Attribute("href")) is string target&&target.StartsWith('#'))
        {
            var link=new Hyperlink();foreach(var child in e.Nodes())foreach(var inline in Inlines(child))link.Inlines.Add(inline);link.SetResourceReference(TextElement.ForegroundProperty,"AccentTextBrush");link.ToolTip=e.Value;link.Click+=(_,_)=>{if(anchors.TryGetValue(target[1..],out var block))block.BringIntoView();};yield return link;yield break;
        }
        if(tag is "strong" or "em" or "code" or "kbd")
        {
            Span span=tag=="strong"?new Bold():tag=="em"?new Italic():new Span{FontFamily=CarbonTheme.UiFont};foreach(var child in e.Nodes())foreach(var inline in Inlines(child))span.Inlines.Add(inline);yield return span;yield break;
        }
        foreach(var child in e.Nodes())foreach(var inline in Inlines(child))yield return inline;
    }

}
