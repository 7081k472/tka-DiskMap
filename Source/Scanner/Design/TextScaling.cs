using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using Scanner.Core;
namespace Scanner.Design;
internal static class TextScaling
{
 private static readonly DependencyProperty BaseSizeProperty=DependencyProperty.RegisterAttached("BaseSize",typeof(double),typeof(TextScaling),new PropertyMetadata(double.NaN));
 internal static double Scale {get;private set;}=1;
 internal static double? TestScale {get;set;}
 internal static string Profile {get;set;}="Medium";
 internal static double Size(double baseline)=>FontProfile.RoleSize(baseline)*Scale;
 internal static void Refresh()
 {
  using var key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Accessibility");
  double windows=TestScale??(key?.GetValue("TextScaleFactor") is int value&&value>=100?value/100d:1);
  Scale=windows*FontProfile.Factor(Profile);
  var visited=new HashSet<DependencyObject>();
  foreach(Window window in Application.Current.Windows)Visit(window,visited);
  foreach(PresentationSource source in PresentationSource.CurrentSources)if(source.RootVisual is {} root)Visit(root,visited);
 }
 internal static void Apply(DependencyObject element)=>Visit(element,[]);
 private static void Visit(DependencyObject element,HashSet<DependencyObject> visited)
 {
  if(!visited.Add(element))return;
  ApplyElement(element);
  if(element is FrameworkElement frame)frame.InvalidateVisual();
  if(element is Visual or System.Windows.Media.Media3D.Visual3D)
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)Visit(VisualTreeHelper.GetChild(element,i),visited);
  if(element is FlowDocumentScrollViewer reader&&reader.Document is {} document)Visit(document,visited);
  foreach(var child in LogicalTreeHelper.GetChildren(element))if(child is DependencyObject dependency)Visit(dependency,visited);
 }
 internal static void ApplyElement(DependencyObject element)
 {
  InterfaceDensity.ApplyElement(element);
  if(element is not Control&&element is not TextBlock&&element is not TextElement&&element is not FlowDocument)return;
  var property=TextElement.FontSizeProperty;
  double baseline=(double)element.GetValue(BaseSizeProperty);
  if(double.IsNaN(baseline))
  {
   if(DependencyPropertyHelper.GetValueSource(element,property).BaseValueSource==BaseValueSource.Inherited)return;
   baseline=FontProfile.RoleSize((double)element.GetValue(property));element.SetValue(BaseSizeProperty,baseline);
  }
  element.SetCurrentValue(property,baseline*Scale);
 }
}
