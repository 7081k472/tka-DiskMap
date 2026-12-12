using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Scanner.Design;

internal static class KeyboardTooltips
{
    private static ToolTip? current;
    internal static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Button),Keyboard.GotKeyboardFocusEvent,new KeyboardFocusChangedEventHandler((sender,_)=>
        {
            current?.SetCurrentValue(ToolTip.IsOpenProperty,false);
            if(sender is Button { Content: LineIcon or AppLogo, ToolTip: { } label } button)
            {
                current=new ToolTip{Content=label,PlacementTarget=button,Placement=PlacementMode.Bottom,IsOpen=true};
            }
        }));
        EventManager.RegisterClassHandler(typeof(Button),Keyboard.LostKeyboardFocusEvent,new KeyboardFocusChangedEventHandler((_,_)=>current?.SetCurrentValue(ToolTip.IsOpenProperty,false)));
    }
}
