using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;
using Xunit.Abstractions;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The What's new card's header is the title bar, as in KillerPDF: one row of the title bar's height
    /// with the title bar's icon and wordmark at the same size and in the same place, the box and Got it
    /// small on the right, and the notes pane dropped so the gap under the icon matches the gap over it.
    /// 98SE names the card in its caption band, so the logo drops out there. Runs the real main window
    /// and opens the card with this version's notes.
    /// </summary>
    [Collection("Application resources")]
    public sealed class WhatsNewCardTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly ITestOutputHelper _output;

        public WhatsNewCardTests(ITestOutputHelper output) => _output = output;

        private static void Pump(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

        // KN_WHATSNEW_SHOTS names a folder for a crop of the card's top, one per theme.
        private static void SaveShot(Window window, Theme theme)
        {
            string? folder = Environment.GetEnvironmentVariable("KN_WHATSNEW_SHOTS");
            if (string.IsNullOrEmpty(folder)) return;
            System.IO.Directory.CreateDirectory(folder);
            var root = (FrameworkElement)window.Content;
            // The card is the overlay's only child, so the crop works on builds before the header had names.
            var overlay = (Panel)window.FindName("WhatsNewOverlay");
            overlay.BeginAnimation(UIElement.OpacityProperty, null);   // finish the fade-in
            overlay.Opacity = 1;
            var card = (FrameworkElement)overlay.Children[0];
            overlay.UpdateLayout();
            Rect r = Bounds(card, root);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            int left = (int)Math.Max(0, r.Left - 12), top = (int)Math.Max(0, r.Top - 12);
            var crop = new System.Windows.Media.Imaging.CroppedBitmap(bitmap, new Int32Rect(left, top,
                (int)Math.Min(r.Width + 24, root.ActualWidth - left), (int)Math.Min(200, root.ActualHeight - top)));
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "whatsnew-" + theme + ".png"));
            png.Save(file);
        }

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        [InlineData(Theme.SE98)]
        public void TheHeaderIsTheTitleBar(Theme theme) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Theme previous = ThemeManager.Current;
            try
            {
                MarkdownAuthoringTests.Ready(window);
                var notes = ReleaseNotes.LoadEmbedded(typeof(MainWindow).Assembly, AppInfo.Version)
                    ?? throw new InvalidOperationException("No embedded notes for " + AppInfo.Version + ".");
                typeof(MainWindow).GetMethod("ShowWhatsNew", Any, null, new[] { typeof(ReleaseNotes) }, null)!.Invoke(window, new object[] { notes });
                ThemeManager.Apply(theme);
                Pump(window);
                window.UpdateLayout();
                Pump(window);
                SaveShot(window, theme);

                var header = (FrameworkElement)window.FindName("WhatsNewHeader");
                var logo = (FrameworkElement)window.FindName("WhatsNewLogo");
                var actions = (FrameworkElement)window.FindName("WhatsNewActions");
                var pane = (FrameworkElement)window.FindName("WhatsNewNotes");
                var gotIt = (FrameworkElement)window.FindName("WhatsNewGotIt");
                double bar = window.TryFindResource("TitleBarHeight") is double b ? b : 29;
                Assert.True(Math.Abs(header.ActualHeight - bar) <= 0.5, $"{theme}: the header is {header.ActualHeight:0.#} tall, want the title bar's {bar:0.#}.");
                Assert.True(gotIt.ActualHeight <= 24.5, $"{theme}: Got it is {gotIt.ActualHeight:0.#} tall, want KillerPDF's small button.");
                Rect h = Bounds(header, window), n = Bounds(pane, window), a = Bounds(actions, window);
                Assert.True(a.Right <= h.Right + 0.5, $"{theme}: the buttons run past the header.");

                if (theme == Theme.SE98)
                {
                    Assert.False(logo.IsVisible, "98SE: the header repeats the icon and wordmark under the caption band.");
                    Assert.True(Math.Abs(n.Top - h.Bottom) <= 0.5, $"98SE: the notes sit {n.Top - h.Bottom:0.#} under the header, want 0.");
                    return;
                }
                Assert.True(logo.IsVisible, $"{theme}: the header has no logo.");
                // The card's icon and wordmark sit where the title bar's do, measured from each row's top-left.
                var titleIcon = (FrameworkElement)window.FindName("TitleIcon");
                var titleLogo = (FrameworkElement)window.FindName("LogoBar");
                var titleRow = (FrameworkElement)VisualTreeHelper.GetParent(titleLogo);
                Rect t = Bounds(titleRow, window);
                if (((KillerNotes.Controls.AppMark)logo).HasPiece)
                {
                    // The icon and the name are one piece, which hangs out of the row as far as its border goes.
                    Rect mark = Bounds(logo, window), title = Bounds(titleLogo, window);
                    Vector off = (mark.TopLeft - h.TopLeft) - (title.TopLeft - t.TopLeft);
                    Assert.True(Math.Abs(off.X) <= 0.5 && Math.Abs(off.Y) <= 0.5, $"{theme}: the card's piece sits {off.X:0.#},{off.Y:0.#} off the title bar's.");
                    Assert.Equal(title.Width, mark.Width, 1);
                    double foot = h.Top + KillerFamily.Controls.WordmarkArt.Own.Whole.Height;
                    Assert.True(n.Top >= foot, $"{theme}: the notes cover {foot - n.Top:0.#} of the piece's foot.");
                    return;
                }
                var row = ((Panel)logo).Children.OfType<StackPanel>().Single();
                var cardIcon = (FrameworkElement)row.Children[0];
                Vector Offset(FrameworkElement e, Rect row) => Bounds(e, window).TopLeft - row.TopLeft;
                foreach (var (mine, theirs, name) in new[] { (cardIcon, titleIcon, "icon"), (logo, titleLogo, "logo") })
                {
                    Vector d = Offset(mine, h) - Offset(theirs, t);
                    Size ms = Bounds(mine, window).Size, ts = Bounds(theirs, window).Size;
                    Assert.True(Math.Abs(d.X) <= 0.5 && Math.Abs(d.Y) <= 0.5, $"{theme}: the card's {name} sits {d.X:0.#},{d.Y:0.#} off the title bar's.");
                    Assert.True(Math.Abs(ms.Width - ts.Width) <= 0.5 && Math.Abs(ms.Height - ts.Height) <= 0.5,
                        $"{theme}: the card's {name} is {ms.Width:0.#}x{ms.Height:0.#}, the title bar's {ts.Width:0.#}x{ts.Height:0.#}.");
                }
                // The gap under the icon down to the notes matches the gap over it.
                Rect icon = Bounds(cardIcon, window);
                double over = icon.Top - h.Top, under = n.Top - icon.Bottom;
                Assert.True(Math.Abs(over - under) <= 1, $"{theme}: {over:0.#} over the icon and {under:0.#} under it to the notes.");

                // The foot of "Killer" sits on the line of the box's label, measured in drawn pixels.
                // Finish the fade-in first: a half-faded card blends the ink into the dim behind it.
                var overlay = (UIElement)window.FindName("WhatsNewOverlay");
                overlay.BeginAnimation(UIElement.OpacityProperty, null);
                overlay.Opacity = 1;
                var root = (FrameworkElement)window.Content;
                var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var wordmark = (Panel)row.Children[1];
                var word = (TextBlock)wordmark.Children[wordmark.Children.Count - 1];
                var killer = (Run)word.Inlines.FirstInline;
                Rect k0 = killer.ContentStart.GetCharacterRect(LogicalDirection.Forward), k1 = killer.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                Rect killerBox = word.TransformToAncestor(root).TransformBounds(new Rect(k0.Left, k0.Top, k1.Right - k0.Left, k1.Bottom - k0.Top));
                var label = (TextBlock)((ContentControl)window.FindName("WhatsNewShowCheck")).Content;
                Rect labelBox = Bounds(label, root), headerBox = Bounds(header, root);
                // "Show" has no descender; its first 24px are the word.
                // The torn font drops specks under the end of the word, and Light draws them as dark as the letters.
                double killerFoot = InkFoot(bitmap, killerBox.Left, killerBox.Left + killerBox.Width * 0.6, headerBox.Top, headerBox.Bottom + 12, ((SolidColorBrush)killer.Foreground).Color);
                double labelFoot = InkFoot(bitmap, labelBox.Left, labelBox.Left + 24, labelBox.Top, labelBox.Bottom, ((SolidColorBrush)label.Foreground).Color);
                _output.WriteLine($"{theme}: Killer foot {killerFoot}, label foot {labelFoot}");
                Assert.True(Math.Abs(killerFoot - labelFoot) <= 1, $"{theme}: the foot of Killer is {killerFoot - labelFoot:0} px off the box label's.");
            }
            finally { ThemeManager.Apply(previous); }
        });

        [Theory]
        [InlineData(Theme.Dark, 0.5)]
        [InlineData(Theme.Light, 0.5)]
        [InlineData(Theme.SE98, 0.5)]
        public void TheBoxesLabelIsLevelWithTheBox(Theme theme, double allowed) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Theme previous = ThemeManager.Current;
            try
            {
                MarkdownAuthoringTests.Ready(window);
                var notes = ReleaseNotes.LoadEmbedded(typeof(MainWindow).Assembly, AppInfo.Version)!;
                typeof(MainWindow).GetMethod("ShowWhatsNew", Any, null, new[] { typeof(ReleaseNotes) }, null)!.Invoke(window, new object[] { notes });
                ThemeManager.Apply(theme);
                var check = (CheckBox)window.FindName("WhatsNewShowCheck");
                var label = (TextBlock)check.Content;
                label.Text = "HHHH";   // capitals only, so the ink's middle is theirs
                Pump(window);
                window.UpdateLayout();
                Pump(window);
                var overlay = (UIElement)window.FindName("WhatsNewOverlay");
                overlay.BeginAnimation(UIElement.OpacityProperty, null);
                overlay.Opacity = 1;
                window.UpdateLayout();

                var root = (FrameworkElement)window.Content;
                var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                Rect words = Bounds(label, root), box = Bounds((FrameworkElement)check.Template.FindName("ring", check), root);
                Color ink = ((SolidColorBrush)label.Foreground).Color;
                double foot = InkFoot(bitmap, words.Left, words.Right, words.Top, words.Bottom, ink), head = double.NaN;
                for (double to = words.Top + 1; double.IsNaN(head) && to <= words.Bottom; to++) head = InkFoot(bitmap, words.Left, words.Right, words.Top, to, ink) - 1;
                double off = (head + foot) / 2 - (box.Top + box.Bottom) / 2;
                _output.WriteLine($"{theme}: capitals {head} to {foot}, box {box.Top:0.##} to {box.Bottom:0.##}, off {off:0.##}, row {check.ActualHeight:0.##}");
                Assert.True(Math.Abs(off) <= allowed, $"{theme}: the label sits {off:0.##} px off the middle of its box.");
            }
            finally { ThemeManager.Apply(previous); }
        });

        // The lowest row in the box with at least two pixels of the text's color.
        private static double InkFoot(BitmapSource bitmap, double left, double right, double top, double bottom, Color ink)
        {
            int x0 = (int)Math.Floor(left), x1 = (int)Math.Ceiling(right), y0 = (int)Math.Floor(top), y1 = Math.Min((int)Math.Ceiling(bottom), bitmap.PixelHeight);
            int w = x1 - x0, hgt = y1 - y0;
            var px = new byte[w * hgt * 4];
            bitmap.CopyPixels(new Int32Rect(x0, y0, w, hgt), px, w * 4, 0);
            for (int y = hgt - 1; y >= 0; y--)
            {
                int hits = 0;
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    int db = px[i] - ink.B, dg = px[i + 1] - ink.G, dr = px[i + 2] - ink.R;
                    if (db * db + dg * dg + dr * dr < 60 * 60) hits++;
                }
                if (hits >= 2) return y0 + y + 1;
            }
            return double.NaN;
        }
    }
}
