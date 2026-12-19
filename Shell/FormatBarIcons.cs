using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

namespace KillerNotes.Shell
{
    /// <summary>
    /// The icons for the Docked and Floating toolbar rows, drawn like the sidebar's side icons
    /// (<see cref="SidebarSides.PaneSideIcon"/>): a small window with the bar docked as a strip
    /// across its top, or hanging from the top edge as a short tab. Drawn in the row's text color.
    /// </summary>
    internal static class FormatBarIcons
    {
        internal static FrameworkElement For(bool floating)
        {
            var frame = new Border { BorderThickness = new Thickness(1) };
            frame.SetBinding(Border.BorderBrushProperty, InheritedForeground());
            var tab = floating
                ? new Border { Width = 5, Height = 4, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 2, 0) }
                : new Border { Height = 3 };
            tab.VerticalAlignment = VerticalAlignment.Top;
            tab.SetBinding(Border.BackgroundProperty, InheritedForeground());
            var icon = new Grid { Width = 12, Height = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            icon.Children.Add(frame);
            icon.Children.Add(tab);
            return icon;
        }

        private static Binding InheritedForeground() => new()
        {
            Path = new PropertyPath(TextElement.ForegroundProperty),
            RelativeSource = RelativeSource.Self,
        };
    }
}
