using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using Scanner.Services;
namespace Scanner.Design;
internal static class CarbonTheme
{
 internal static readonly FontFamily UiFont = new("Segoe UI Variable Text, Segoe UI");
 internal static bool IsDark {get;private set;}
 internal static string Variant {get;private set;}="classic";
 private static readonly JsonDocument Source=Load("Scanner.DesignTokens.json");
 private static readonly JsonDocument Chart=Load("Scanner.ChartPalette.json");
 private static JsonDocument Load(string resource){using var stream=typeof(CarbonTheme).Assembly.GetManifestResourceStream(resource)!;return JsonDocument.Parse(stream);}
 private static readonly Dictionary<string,string> Aliases=new()
 {
 ["BackgroundBrush"]="bg-base",["SurfaceBrush"]="bg-surface",["SurfaceAltBrush"]="bg-elevated",["ActiveBrush"]="bg-active",
 ["SubtleBorderBrush"]="bg-active",["BorderBrush"]="border-default",["StrongBorderBrush"]="border-default",["ControlBorderBrush"]="border-control",
 ["BrandBrush"]="action-primary",["BrandHoverBrush"]="action-hover",["PrimaryBorderBrush"]="action-primary",["OnBrandBrush"]="text-on-action",
 ["AccentBrush"]="accent",["AccentSoftBrush"]="accent-muted",["AccentTextBrush"]="accent-text",["OrangeBrush"]="attention",["OrangeSoftBrush"]="attention-muted",
 ["TextBrush"]="text-primary",["SecondaryTextBrush"]="text-muted",["MutedBrush"]="text-muted",["SuccessBrush"]="success-text",["ErrorBrush"]="error-text",
 ["WarningBrush"]="attention-text",["HoverBrush"]="bg-active",["HeaderBrush"]="header-bg",["HeaderTextBrush"]="header-text",
 ["Chart1Brush"]="chart-1",["Chart2Brush"]="chart-2",["Chart3Brush"]="chart-3",["Chart4Brush"]="chart-4",["Chart5Brush"]="chart-5",["Chart6Brush"]="chart-6",["Chart7Brush"]="chart-7",["Chart8Brush"]="chart-8",["Chart9Brush"]="chart-9"
 };
 internal static IEnumerable<(string Key,string Dark,string Light)> Tokens=>Aliases.Select(a=>(a.Key,Value(a.Value,true),Value(a.Value,false)));
 private static string Value(string role,bool dark)
 {
  var key=Variant+(dark?"-dark":"-light");
  var palette=Source.RootElement.GetProperty("palettes").GetProperty(key);
  return (palette.TryGetProperty(role,out var value)?value:Chart.RootElement.GetProperty(key).GetProperty(role)).GetString()!;
 }

 private static void Tint(string name, Color color, double opacity)
 {
  var brush=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*opacity),color.R,color.G,color.B));
  brush.Freeze();
  Application.Current.Resources[name]=brush;
 }

 private static double Luminance(Color color)
 {
  static double Channel(byte component)
  {
   double value=component/255d;
   return value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);
  }
  return .2126*Channel(color.R)+.7152*Channel(color.G)+.0722*Channel(color.B);
 }

 internal static double Contrast(Color a,Color b)
 {
  double x=Luminance(a),y=Luminance(b);
  return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
 }

 internal static Color Composite(Color foreground,Color background)
 {
  double alpha=foreground.A/255d;
  byte Blend(byte a,byte b)=>(byte)Math.Round(a*alpha+b*(1-alpha));
  return Color.FromRgb(Blend(foreground.R,background.R),Blend(foreground.G,background.G),Blend(foreground.B,background.B));
 }
 internal static Color LogoColor(string role)=>(Color)ColorConverter.ConvertFromString(Source.RootElement.GetProperty("appIcon").GetProperty(Variant).GetProperty(role).GetString()!);
 internal static IEnumerable<Color> LogoBackgrounds => Source.RootElement.GetProperty("appIcon").GetProperty("checkBackgrounds").EnumerateArray().Select(value => (Color)ColorConverter.ConvertFromString(value.GetString()!));
 internal static SolidColorBrush Brush(string key)=>(SolidColorBrush)Application.Current.Resources[key];
 internal static void Apply(bool dark,string variant="classic")
 {
 IsDark=dark;Variant=variant=="quiet"?"quiet":"classic";
 foreach(var token in Tokens){var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?token.Dark:token.Light));brush.Freeze();Application.Current.Resources[token.Key]=brush;}
 if(SystemParameters.HighContrast)
 {
 foreach(var key in Aliases.Keys) Application.Current.Resources[key]=key.Contains("Border")||key.StartsWith("Chart")?SystemColors.WindowTextBrush:key=="OnBrandBrush"?SystemColors.HighlightTextBrush:key is "BrandBrush" or "BrandHoverBrush" or "AccentBrush"?SystemColors.HighlightBrush:key.Contains("Text")||key is "MutedBrush" or "WarningBrush" or "ErrorBrush" or "SuccessBrush"?SystemColors.WindowTextBrush:SystemColors.WindowBrush;
 }
 var resources=Application.Current.Resources;
 resources["ClearBrush"]=Brushes.Transparent;
 var header=Brush("HeaderTextBrush").Color;
 var darker=(IsDark?Brush("SurfaceBrush"):Brush("ActiveBrush")).Color;
 var neutral=SystemParameters.HighContrast?Brush("SurfaceAltBrush"):
  new SolidColorBrush(Composite(Color.FromArgb(64,darker.R,darker.G,darker.B),Brush("SurfaceAltBrush").Color));
 neutral.Freeze();
 resources["DiagramNeutralBrush"]=neutral;
 var details = SystemParameters.HighContrast ? neutral :
  new SolidColorBrush(Composite(Color.FromArgb(dark ? (byte)6 : (byte)64, 255, 255, 255), neutral.Color));
 details.Freeze();
 resources["FolderDetailsBrush"]=details;
 resources["ToolGroupBrush"]=Brush("SurfaceAltBrush");
 resources["ToolHoverBrush"]=Brush("ActiveBrush");
 resources["ToolPressedBrush"]=Brush("BorderBrush");
 Tint("HeaderGroupBrush",header,.07);
 Tint("HeaderHoverBrush",header,.14);
 Tint("HeaderPressedBrush",header,.26);
 resources["HeaderInkBrush"]=Brush("HeaderTextBrush");
 resources["HeaderLineBrush"]=Brush("BorderBrush");
 var accent=Brush("AccentBrush").Color;
 var light=Brush("OnBrandBrush");
 var darkInk=(Color)ColorConverter.ConvertFromString(Value("bg-base",true));
 resources["OnAccentBrush"]=Contrast(light.Color,accent)>=Contrast(darkInk,accent)?light:new SolidColorBrush(darkInk);
 if(SystemParameters.HighContrast)
 {
  resources["HeaderInkBrush"]=SystemColors.WindowTextBrush;
  resources["OnAccentBrush"]=SystemColors.HighlightTextBrush;
 }
 TextScaling.Refresh();
 foreach(Window window in Application.Current.Windows){SetNativeTheme(window);window.Icon=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/"+Variant+".ico"));window.InvalidateVisual();}
 }
 internal static void StyleWindow(Window window)
 {
 window.SetResourceReference(Window.BackgroundProperty,"BackgroundBrush");window.SetResourceReference(Window.ForegroundProperty,"TextBrush");window.FontFamily=UiFont;window.FontSize=14;System.Windows.Documents.Typography.SetNumeralAlignment(window,FontNumeralAlignment.Tabular);window.UseLayoutRounding=true;TextScaling.ApplyElement(window);window.Loaded+=(_,_)=>TextScaling.Apply(window);
 window.Icon=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/"+Variant+".ico"));window.SourceInitialized+=(_,_)=>SetNativeTheme(window);
 }
 internal static void SetNativeTheme(Window window)
 {
 var hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return;int dark=IsDark?1:0;WindowsNative.DwmSetWindowAttribute(hwnd,20,ref dark,4);int corners=3;WindowsNative.DwmSetWindowAttribute(hwnd,33,ref corners,4);
 int border=ColorRef(Brush("BorderBrush").Color),caption=ColorRef(Brush("HeaderBrush").Color),text=ColorRef(Brush("HeaderTextBrush").Color);
 WindowsNative.DwmSetWindowAttribute(hwnd,34,ref border,4);
 WindowsNative.DwmSetWindowAttribute(hwnd,35,ref caption,4);
 WindowsNative.DwmSetWindowAttribute(hwnd,36,ref text,4);
 CaptionAppearance.HideIcon(hwnd);
 }
 private static int ColorRef(Color color)=>color.R | color.G<<8 | color.B<<16;
}
