using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    // The picker's path row starts under its caption band in every theme. On 98SE the row once climbed 4 px into
    // the 20 px caption, because its -4 top margin assumed the modern themes' taller title block, and the
    // caption's text was cut off. Laid out off screen from the dialog's own XAML; the window is never shown.
    [Collection("Application resources")]
    public sealed class FileDialogCaptionTests
    {
        [Fact]
        public void ThePathRowNeverOverlapsTheCaptionInAnyTheme() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            Theme previous = ThemeManager.Current;
            try
            {
                foreach (Theme theme in System.Enum.GetValues(typeof(Theme)))
                {
                    ThemeManager.Apply(theme);
                    var dlg = new FileDialog(FileDialogMode.Open) { Title = "Insert image", Width = 900, Height = 560 };
                    try
                    {
                        new WindowInteropHelper(dlg).EnsureHandle();
                        var root = (FrameworkElement)dlg.Content;
                        root.Measure(new Size(900, 560));
                        root.Arrange(new Rect(0, 0, 900, 560));
                        root.UpdateLayout();

                        // A modern theme's title block is see-through with room to spare under its contents, and the
                        // row may rise into that room; what it must clear is what the caption draws.
                        Rect Box(string name)
                        {
                            var e = (FrameworkElement)dlg.FindName(name);
                            return e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
                        }
                        // The caption's icon and every title text it shows, against the path row's controls.
                        var caption = new System.Collections.Generic.List<(string, Rect)> { ("icon", Box("TitleIcon")) };
                        void Texts(DependencyObject d)
                        {
                            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                            {
                                var c = VisualTreeHelper.GetChild(d, i);
                                if (c is TextBlock t && t.IsVisible && t.ActualWidth > 0 && t.ActualHeight > 0)
                                    caption.Add(($"title \"{t.Text}\"", t.TransformToAncestor(root).TransformBounds(new Rect(t.RenderSize))));
                                Texts(c);
                            }
                        }
                        Texts(VisualTreeHelper.GetParent((DependencyObject)dlg.FindName("TitleIcon")));
                        foreach (string row in new[] { "UpButton", "NewFolderButton", "PathBox" })
                            foreach (var (what, at) in caption)
                            {
                                Rect overlap = Rect.Intersect(Box(row), at);
                                Assert.False(!overlap.IsEmpty && overlap.Width > 0 && overlap.Height > 0,
                                    $"{theme}: {row} at {Box(row)} runs into the caption's {what} at {at}");
                            }
                    }
                    finally { dlg.Close(); }
                }
            }
            finally { ThemeManager.Apply(previous); }
        });
    }
}
