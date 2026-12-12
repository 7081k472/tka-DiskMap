using System.Windows;
using System.Windows.Controls;

namespace Scanner.Design;

internal static class CarbonDialog
{
    internal static Window Document(Window owner, string title, string text)
    {
        var window = new Window { Owner = owner, Title = title, Width = 640, Height = 520, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        CarbonTheme.StyleWindow(window);
        var panel = new DockPanel { Margin = new Thickness(16) }; panel.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        var close = new Button { Content = Scanner.Core.Texts.T("Schließen"), IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        close.Click += (_, _) => window.Close(); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        var heading = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading);
        panel.Children.Add(new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = CarbonTheme.UiFont, FontSize = 12 });
        window.Content = panel; return window;
    }

    internal static MessageBoxResult Show(string text, string title) => Show(null, text, title);
    internal static MessageBoxResult Show(string text, string title, MessageBoxButton buttons, MessageBoxImage image) => Show(null, text, title, buttons, image);
    internal static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        var window = new Window { Title = title, Width = 480, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, Owner = owner };
        CarbonTheme.StyleWindow(window);
        var root = new StackPanel { Margin = new Thickness(16) }; root.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxHeight = 440 });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) }; root.Children.Add(actions);
        MessageBoxResult result = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.OK;
        void Add(string label, MessageBoxResult value, bool cancel)
        {
            var button = new Button { Content = label, IsCancel = cancel, IsDefault = value == (buttons == MessageBoxButton.YesNo ? MessageBoxResult.Yes : MessageBoxResult.OK), Margin = new Thickness(8, 0, 0, 0) };
            button.Click += (_, _) => { result = value; window.Close(); }; actions.Children.Add(button);
        }
        if (buttons == MessageBoxButton.YesNo) { Add(Scanner.Core.Texts.T("Ja"), MessageBoxResult.Yes, false); Add(Scanner.Core.Texts.T("Nein"), MessageBoxResult.No, true); }
        else Add(Scanner.Core.Texts.T("OK"), MessageBoxResult.OK, true);
        window.Content = root; window.ShowDialog(); return result;
    }
}

