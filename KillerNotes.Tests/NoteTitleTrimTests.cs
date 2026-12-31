using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The note's title beside the floating format bar, in the real window. Opens a window, so it runs with the
    // window tests on a lab VM, never on a desktop somebody works at.
    [Collection("Application resources")]
    public sealed class NoteTitleTrimTests
    {
        private const string Long = "A title far too long to fit beside the format bar in a window this narrow";

        private static void Settle(Window window)
        {
            for (int i = 0; i < 4; i++)
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
            }
        }

        private static Rect Bounds(FrameworkElement e, Visual root) => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));

        // The x of the title's first letter inside its box, in the window as drawn. The trimmed title is in dark letters on
        // its stroke, whose frayed edges are not looked at, and the one being typed is light on the page.
        private static int Ink(Window window, FrameworkElement root, TextBox box, string? shot, int from, bool dark)
        {
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            if (shot != null && Environment.GetEnvironmentVariable("KN_TITLE_PNG_DIR") is { Length: > 0 } dir)
                using (var file = File.Create(Path.Combine(dir, shot + ".png")))
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    png.Save(file);
                }
            Rect at = Bounds(box, root);
            int w = bitmap.PixelWidth;
            var pixels = new byte[w * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(pixels, w * 4, 0);
            for (int x = from; x < (int)at.Right; x++)
                for (int y = (int)at.Top + 8; y < (int)at.Bottom - 8; y++)
                {
                    int i = (y * w + x) * 4, light = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3;
                    if (dark ? light < 70 : light > 140) return x;
                }
            return -1;
        }

        [Fact]
        public void ALongTitleEndsInAnEllipsisBeforeTheFormatBar() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.Dark);
                window.Width = 1080; window.Height = 760;
                MarkdownAuthoringTests.Ready(window);
                long id = NoteStore.Create(Long);
                typeof(MainWindow).GetMethod("RefreshList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Public, null, new[] { typeof(bool) }, null)!.Invoke(window, new object[] { false });
                host.OpenNote(id);
                Settle(window);
                var root = (FrameworkElement)window.Content;
                var box = (TextBox)window.FindName("TitleBox");
                var trim = (TextBlock)window.FindName("TitleTrim");
                var bar = (FrameworkElement)window.FindName("FormatBar");
                Keyboard.ClearFocus();
                Settle(window);

                Assert.Equal(Long, box.Text);
                Assert.Equal((Visibility.Visible, 1.0), (((FrameworkElement)trim.Parent).Visibility, trim.Opacity));
                Assert.True(Bounds(trim, root).Right <= Bounds(bar, root).Left + 0.5,
                    $"The title runs to {Bounds(trim, root).Right:0.#}, the bar starts at {Bounds(bar, root).Left:0.#}.");
                var face = new Typeface(trim.FontFamily, trim.FontStyle, trim.FontWeight, trim.FontStretch);
                double whole = new FormattedText(Long, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face,
                    trim.FontSize, Brushes.White, 1.0).Width;
                Assert.True(trim.ActualWidth < whole, "The trimmed title is as wide as the whole one.");
                int from = (int)Bounds(trim, root).Left - 1, trimmed = Ink(window, root, box, "title-trimmed", from, dark: true);

                box.CaretBrush = Brushes.Transparent;   // the caret is not the title's first letter
                box.Focus();
                box.CaretIndex = 0;
                box.ScrollToHome();
                Settle(window);
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)trim.Parent).Visibility);
                Assert.Equal(1.0, box.Opacity);
                // The title's first letter stays where it was when the box takes over.
                Assert.InRange(Ink(window, root, box, "title-typing", from, dark: false), trimmed - 1, trimmed + 1);
            }
            finally { ThemeManager.Apply(previous); }
        });
    }
}
