using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
namespace Scanner.Controls;
// Show both ends of a long path without making the navigation column wider.
public sealed class FavoritePathText:TextBlock
{
 public static readonly DependencyProperty ValueProperty=DependencyProperty.Register(nameof(Value),typeof(string),typeof(FavoritePathText),new PropertyMetadata("",(d,_)=>((FavoritePathText)d).UpdatePath()));
 public string Value {get=>(string)GetValue(ValueProperty);set=>SetValue(ValueProperty,value);}
 private readonly TextBlock fullPathTip=new(){TextWrapping=TextWrapping.Wrap,MaxWidth=400};
 internal string VisiblePath=>Text;
 public FavoritePathText(){TextWrapping=TextWrapping.NoWrap;TextTrimming=TextTrimming.CharacterEllipsis;Loaded+=(_,_)=>UpdatePath();SizeChanged+=(_,_)=>UpdatePath();}
 static FavoritePathText()
 {
  foreach(var property in new[]{FontSizeProperty,FontFamilyProperty,FontWeightProperty,FontStyleProperty,FontStretchProperty})property.OverrideMetadata(typeof(FavoritePathText),new FrameworkPropertyMetadata((d,_)=>((FavoritePathText)d).UpdatePath()));
 }
 private void UpdatePath()
 {
  if(!IsInitialized)return;
  string path=App.DisplayPath(Value??"");fullPathTip.Text=path;ToolTip=fullPathTip;AutomationProperties.SetName(this,path);
  double width=ActualWidth;
  if(width<=1||path.Length==0){if(Text!=path)Text=path;return;}
  double Measure(string text)=>new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(FontFamily,FontStyle,FontWeight,FontStretch),Math.Max(1,FontSize),Brushes.Black,VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
  if(Measure(path)<=width){if(Text!=path)Text=path;return;}
  const string dots="...";
  string Fit(bool suffix)
  {
   int low=0,high=path.Length;
   while(low<high){int count=(low+high+1)/2;var text=suffix?dots+path[^count..]:path[..count]+dots;if(Measure(text)<=width)low=count;else high=count-1;}
   return suffix?dots+path[^low..]:path[..low]+dots;
  }
  string shown=Fit(false)+"\n"+Fit(true);if(Text!=shown)Text=shown;
 }
}
