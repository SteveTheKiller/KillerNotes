using System;
using System.Windows;
using System.Windows.Controls;

namespace KillerNotes.Shell
{
    // A title too long for its box ends in an ellipsis, as tab titles do. A text box can't trim, so a
    // trimmed copy of the title (TitleTrim) stands in for the box's text while nobody is typing in it, and
    // the box shows the whole title, scrolling, once it has the focus. The box's room is ClearTitleOfFormatBar's.
    public partial class MainWindow
    {
        // How far the box's text starts inside the box: where WPF puts its first letter, and none on Linux.
#if NET48
        private double TitleTextInset
        {
            get
            {
                if (TitleBox.Text.Length == 0) return 0;
                var first = TitleBox.GetRectFromCharacterIndex(0);
                return first.IsEmpty ? 0 : Math.Max(0, first.Left + TitleBox.HorizontalOffset - TitleBox.Padding.Left);
            }
        }
#else
        private const double TitleTextInset = 0;
#endif

        private void InitTitleTrim()
        {
            // A title being typed stays where it is until it's done.
            void Place() { if (!TitleBox.IsKeyboardFocusWithin) ClearTitleOfFormatBar(); UpdateTitleTrim(); }
            TitleBox.TextChanged += (_, _) => Place();
            TitleBox.SizeChanged += (_, _) => UpdateTitleTrim();
            TitleBox.IsKeyboardFocusWithinChanged += (_, _) => Place();
            TitleBox.IsVisibleChanged += (_, _) => UpdateTitleTrim();
        }

        private void UpdateTitleTrim()
        {
            var m = TitleBox.Margin;
            var inset = new Thickness(m.Left + TitleBox.Padding.Left + TitleTextInset, m.Top, m.Right + TitleBox.Padding.Right + TitleTextInset, m.Bottom);
            if (TitleTrim.Margin != inset) TitleTrim.Margin = inset;
            double room = TitleBox.ActualWidth - TitleBox.Padding.Left - TitleBox.Padding.Right - 2 * TitleTextInset;
            bool trims = TitleBox.IsVisible && !TitleBox.IsKeyboardFocusWithin && room > 0 && TitleWidth() > room + 0.5;
            TitleTrim.Visibility = trims ? Visibility.Visible : Visibility.Collapsed;
            TitleBox.Opacity = trims ? 0 : 1;
        }

        private double TitleWidth()
        {
            var probe = new TextBlock { Text = TitleBox.Text, FontFamily = TitleBox.FontFamily, FontSize = TitleTrim.FontSize, FontWeight = TitleTrim.FontWeight };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return probe.DesiredSize.Width;
        }
    }
}
