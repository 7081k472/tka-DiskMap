using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Scanner.Core;
namespace Scanner.Design;
internal static class InterfaceDensity
{
 private sealed class Entry(object baseline,object applied){internal object Baseline=baseline;internal object Applied=applied;}
 private static readonly DependencyProperty ValuesProperty=DependencyProperty.RegisterAttached("Values",typeof(Dictionary<DependencyProperty,Entry>),typeof(InterfaceDensity));
 internal static bool Compact {get;set;}
 private static double Gap(double value)=>Compact ? value switch {4=>3,6=>4,8=>5,10=>8,12=>8,16=>12,20=>14,24=>16,_=>value} : value;
 internal static double Factor=>FontProfile.Factor(TextScaling.Profile);
 internal static double Space(double value)=>value*Factor;
 private static void Change(DependencyObject element,DependencyProperty property,Func<object,object> convert)
 {
  if(DependencyPropertyHelper.GetValueSource(element,property).IsExpression)return;
  var values=(Dictionary<DependencyProperty,Entry>?)element.GetValue(ValuesProperty);
  if(values is null){values=[];element.SetValue(ValuesProperty,values);}
  object current=element.GetValue(property);
  if(!values.TryGetValue(property,out var entry))values[property]=entry=new(current,current);
  else if(!Equals(current,entry.Applied)&&!Equals(current,entry.Baseline))entry.Baseline=current;
  object target=convert(entry.Baseline);entry.Applied=target;
  if(!Equals(current,target))element.SetCurrentValue(property,target);
 }
 private static void ScaleThickness(DependencyObject e,DependencyProperty p,bool gaps=false)=>Change(e,p,v=>{var t=(Thickness)v;double Map(double n)=>Space(gaps?Gap(n):n);return new Thickness(Map(t.Left),Map(t.Top),Map(t.Right),Map(t.Bottom));});
 private static void Length(DependencyObject e,DependencyProperty p,double minimum=0)=>Change(e,p,v=>{double n=(double)v;return double.IsFinite(n)&&n>0?Math.Max(minimum,Space(n)):n;});
 internal static void ApplyElement(DependencyObject e)
 {
  if(e is FrameworkElement f&&e is not Window)
  {
   bool fixedSpacing=f.Name is "AppHeader" or "LogoButton" or "HeaderTools" or "SettingsButton" or "WorkspaceGrid";
   ScaleThickness(e,FrameworkElement.MarginProperty,!fixedSpacing);
   bool icon=e is LineIcon or AppLogo;
   bool control=e is Control;
   foreach(var property in new[]{FrameworkElement.WidthProperty,FrameworkElement.HeightProperty})
   {
    double size=(double)e.GetValue(property);
    if(control||icon||double.IsFinite(size)&&size<=96)
     Change(e,property,v=>{double n=(double)v;if(!double.IsFinite(n))return icon?Space(e is AppLogo?48:20):n;return Math.Max(e is System.Windows.Controls.Primitives.ButtonBase&&n>=24?24:e is GridSplitter?4:0,Space(n));});
   }
   if(control){Length(e,FrameworkElement.MinHeightProperty,e is System.Windows.Controls.Primitives.ButtonBase?24:0);Length(e,FrameworkElement.MinWidthProperty);Length(e,FrameworkElement.MaxHeightProperty);Length(e,FrameworkElement.MaxWidthProperty);}
  }
  if(e is Control)ScaleThickness(e,Control.PaddingProperty);
  if(e is Border border)
  {
   ScaleThickness(e,Border.PaddingProperty,border.Name is not ("AppHeader" or "HeaderTools") && border.Padding.Top>=4);
   Change(e,Border.CornerRadiusProperty,v=>{var c=(CornerRadius)v;return new CornerRadius(Space(c.TopLeft),Space(c.TopRight),Space(c.BottomRight),Space(c.BottomLeft));});
  }
  if(e is Grid grid)
  {
   foreach(var column in grid.ColumnDefinitions)Change(column,ColumnDefinition.WidthProperty,v=>{var g=(GridLength)v;return g.IsAbsolute&&g.Value<=64?new GridLength(Space(g.Value)):g;});
   foreach(var row in grid.RowDefinitions){Change(row,RowDefinition.HeightProperty,v=>{var g=(GridLength)v;return g.IsAbsolute&&g.Value<=64?new GridLength(Space(g.Value)):g;});Change(row,RowDefinition.MinHeightProperty,v=>{var n=(double)v;return n<=64?Space(n):n;});}
  }
  if(e is FlowDocument)ScaleThickness(e,FlowDocument.PagePaddingProperty);
  if(e is Block){ScaleThickness(e,Block.MarginProperty,true);ScaleThickness(e,Block.PaddingProperty);}
  if(e is FlowDocument doc)Change(doc,FlowDocument.LineHeightProperty,_=>TextScaling.Scale*(Compact?19:21));
  if(e is ListBoxItem or MenuItem or ComboBoxItem or CheckBox)Change(e,FrameworkElement.MinHeightProperty,_=>Math.Max(26,Space(Compact?26:30)));
  if(e is DataGrid data)foreach(var column in data.Columns)Change(column,DataGridColumn.WidthProperty,v=>{var d=(DataGridLength)v;return d.IsAbsolute?new DataGridLength(Space(d.Value)):d;});
 }
}
