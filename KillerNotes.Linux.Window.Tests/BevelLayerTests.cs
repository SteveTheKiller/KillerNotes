using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerFamily.Theming;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The raised edges belong to their own lettering (Controls/Bevel.cs): a card over it dims them with it, they go
    /// when their card closes, and they follow its text, colors and scale.</summary>
    public sealed class BevelLayerTests
    {
        // The lettering is the top of the wordmark's stack; the copies under it are its shadow and emboss.
        private static TextBlock Lettering(Visual within) =>
            within.GetVisualDescendants().OfType<TextBlock>().Last(t => Bevel.GetEnabled(t) && t.Inlines is { Count: > 1 });

        // A card fades in and out.
        private static async Task Rest(RealWindow real)
        {
            for (int i = 0; i < 25; i++) { real.Settle(); await Task.Delay(40); }
        }

        private static PixelRect Place(TextBlock text)
        {
            var top = TopLevel.GetTopLevel(text)!;
            return PixelRect.FromRect(new Rect(text.TranslatePoint(default, top)!.Value, text.Bounds.Size), top.RenderScaling);
        }

        /// <summary>Red, green and blue of every pixel in a place, row by row.</summary>
        private static unsafe byte[] Pixels(TopLevel top, PixelRect at)
        {
            using var picture = top.CaptureRenderedFrame()!;
            using var pixels = picture.Lock();
            Assert.True(at.X >= 0 && at.Y >= 0 && at.Right <= pixels.Size.Width && at.Bottom <= pixels.Size.Height, $"{at} isn't all in a picture of {pixels.Size}");
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            var all = new byte[at.Width * at.Height * 3];
            int n = 0;
            for (int y = at.Y; y < at.Bottom; y++)
                for (int x = at.X; x < at.Right; x++)
                {
                    byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                    (all[n++], all[n++], all[n++]) = bgra ? (p[2], p[1], p[0]) : (p[0], p[1], p[2]);
                }
            return all;
        }

        private static byte[] Cut(byte[] from, int width, PixelRect at)
        {
            var part = new byte[at.Width * at.Height * 3];
            for (int y = 0; y < at.Height; y++)
                Array.Copy(from, ((at.Y + y) * width + at.X) * 3, part, y * at.Width * 3, at.Width * 3);
            return part;
        }

        private static int Count(byte[] a, byte[] b, Func<byte, byte, bool> differs)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i += 3)
                if (differs(a[i], b[i]) || differs(a[i + 1], b[i + 1]) || differs(a[i + 2], b[i + 2])) n++;
            return n;
        }

        private static bool Differs(byte a, byte b) => Math.Abs(a - b) > 6;

        private static void Call(RealWindow real, string name, params object?[] with) =>
            real.Window.GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Single(m => m.Name == name && m.GetParameters().Length == with.Length).Invoke(real.Window, with);

        /// <summary>The edges as they are now are drawn, and are the ones that a bevel switched on anew draws.</summary>
        private static async Task DrawsAsNew(RealWindow real, TextBlock text, string after)
        {
            await Rest(real);
            var top = TopLevel.GetTopLevel(text)!;
            var at = Place(text);
            var lived = Pixels(top, at);
            RealWindow.Shoot("bevel-" + after, top);
            Bevel.SetEnabled(text, false);
            await Rest(real);
            var plain = Pixels(top, at);
            Bevel.SetEnabled(text, true);
            await Rest(real);
            var anew = Pixels(top, at);
            int edges = Count(plain, anew, Differs), stale = Count(lived, anew, Differs);
            Assert.True(edges >= 20 && stale == 0, $"After {after}: {edges} pixels of edges, {stale} of them out of date");
        }

        [Theory]
        [InlineData("About", 1)]
        [InlineData("About", 1.25)]
        [InlineData("WhatsNew", 1)]
        [InlineData("WhatsNew", 1.25)]
        public Task ACardCoversTheTitleAndTakesItsOwnNameWithIt(string card, double scale) => RealWindow.Run(async real =>
        {
            try
            {
                real.Window.SetRenderScaling(scale);
                await Rest(real);
                var whole = PixelRect.FromRect(new Rect(real.Window.ClientSize), scale);
                // The window's own top edge lies over the card's backdrop.
                var title = Place(Lettering(real.Named<Control>("NotesTitleBar")));
                title = new PixelRect(title.X, title.Y + 2, title.Width, title.Height - 2);
                var before = Pixels(real.Window, whole);
                string shot = $"bevel-{card}-{scale * 100}-";
                real.Shoot(shot + "1-before");

                if (card == "About") Call(real, "ShowAboutOverlay");
                else Call(real, "ShowWhatsNew", Services.ReleaseNotes.LoadEmbedded(real.Window.GetType().Assembly, "2.0.0"));
                var overlay = real.Named<Control>(card + "Overlay");
                await real.Until(() => overlay.IsVisible, card);
                await Rest(real);
                var name = Place(Lettering(overlay));
                var open = Pixels(real.Window, whole);
                real.Shoot(shot + "2-open");
                await DrawsAsNew(real, Lettering(overlay), $"{card}-{scale * 100}-name");

                Call(real, card + "Close_Click", null, null);
                await real.Until(() => !overlay.IsVisible, card + " to close");
                await Rest(real);
                var after = Pixels(real.Window, whole);
                real.Shoot(shot + "3-closed");

                // The backdrop is black at 0x88, so what is under it keeps 119 of 255 of its light.
                int bright = Count(Cut(before, whole.Width, title), Cut(open, whole.Width, title), (was, now) => now > was * 119 / 255 + 12);
                int left = Count(Cut(before, whole.Width, name), Cut(after, whole.Width, name), Differs);
                Assert.True(bright == 0 && left == 0, $"{bright} pixels of the title were too bright under the card, and {left} of the card's name stayed when it closed");
            }
            finally { real.Window.SetRenderScaling(1); await Rest(real); }
        });

        [Theory]
        [InlineData("ConfirmDialog")]
        [InlineData("FileDialog")]
        [InlineData("DialogTitleBar")]
        public Task ADialogsNameIsRaisedAndLeavesNothingBehind(string kind) => RealWindow.Run(async real =>
        {
            await Rest(real);
            var title = Place(Lettering(real.Named<Control>("NotesTitleBar")));
            var before = Pixels(real.Window, title);
            var dialog = kind switch
            {
                "ConfirmDialog" => new ConfirmDialog("Heading", "Detail", "OK"),
                "FileDialog" => new FileDialog(FileDialogMode.Open),
                _ => new Avalonia.Controls.Window { Width = 500, Height = 200, Content = new DialogTitleBar() },
            };
            try
            {
                (dialog as FileDialog)?.Prepare();
                dialog.Show();
                // The title's box reaches into the picker's path box, and the first folder takes a while to be written there.
                if (dialog is FileDialog)
                    await real.Until(() => dialog.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "PathBox").Text is { Length: > 0 }, "the picker's folder", 30);
                await DrawsAsNew(real, Lettering(dialog), kind);
            }
            finally { dialog.Close(); real.Window.Activate(); await Rest(real); }
            Assert.Equal(0, Count(before, Pixels(real.Window, title), Differs));
        });

        [Fact]
        public Task TheEdgesFollowTheText() => RealWindow.Run(async real =>
        {
            var title = Lettering(real.Named<Control>("NotesTitleBar"));
            var run = title.Inlines!.OfType<Run>().Last();
            try { run.Text = "Votes"; await DrawsAsNew(real, title, "text"); }
            finally { run.Text = "Notes"; await Rest(real); }
        });

        [Fact]
        public Task TheEdgesFollowTheThemeAndAccent() => RealWindow.Run(async real =>
        {
            var title = Lettering(real.Named<Control>("NotesTitleBar"));
            var (theme, accent) = (Services.ThemeManager.Current, Services.ThemeManager.AccentChoiceFor(Services.Theme.Dark));
            try
            {
                Services.ThemeManager.Apply(Services.Theme.Dark);
                Services.ThemeManager.ApplyAccent(Services.Theme.Dark, Services.Accent.Red);
                await Rest(real);
                Services.ThemeManager.ApplyAccent(Services.Theme.Dark, Services.Accent.Blue);
                await DrawsAsNew(real, title, "accent");
                Services.ThemeManager.Apply(Services.Theme.Black);   // Light's letters are flat
                await DrawsAsNew(real, title, "theme");
            }
            finally
            {
                Services.ThemeManager.ApplyAccent(Services.Theme.Dark, accent);
                Services.ThemeManager.Apply(theme);
                await Rest(real);
            }
        });

        [Fact]
        public Task TheEdgesFollowTheScale() => RealWindow.Run(async real =>
        {
            try { real.Window.SetRenderScaling(1.25); await DrawsAsNew(real, Lettering(real.Named<Control>("NotesTitleBar")), "scale"); }
            finally { real.Window.SetRenderScaling(1); await Rest(real); }
        });

        // Accented headings are plain text, which keeps its children when it is arranged; the wordmarks are runs, which don't.
        [Fact]
        public Task APlainHeadingKeepsItsEdges() => RealWindow.Run(async real =>
        {
            var text = new TextBlock { Text = "Heading", FontSize = 40, Foreground = Brushes.Orange, ZIndex = 9999, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            Grid.SetRowSpan(text, 3);
            Bevel.SetEnabled(text, true);
            var root = (Panel)real.Named<Control>("AboutOverlay").GetVisualParent()!;
            root.Children.Add(text);
            try
            {
                await Rest(real);
                text.Text = "Changed";
                await DrawsAsNew(real, text, "plain-text");
                text.Foreground = Brushes.Teal;
                await DrawsAsNew(real, text, "plain-ink");
            }
            finally { root.Children.Remove(text); await Rest(real); }
        });

        /// <summary>The edges lie inside the letters, also where the text sits on a rounded pixel or is taller than its room.</summary>
        [Fact]
        public Task TheEdgesStayInsideTheLetters() => RealWindow.Run(async real =>
        {
            // The outlines and the letters on the screen are never quite the same, so some of the edges are always beside them.
            double always = await Beside(real, 4, double.NaN, Avalonia.Layout.VerticalAlignment.Center);
            foreach (var (padding, height, at) in new[] { (4.5, double.NaN, Avalonia.Layout.VerticalAlignment.Center),
                (0, 25, Avalonia.Layout.VerticalAlignment.Center), (0, 25, Avalonia.Layout.VerticalAlignment.Bottom) })
            {
                double beside = await Beside(real, padding, height, at);
                Assert.True(beside <= always * 1.2, $"{beside:P1} of the edges are beside the letters with {padding}, {height}, {at}, and {always:P1} always");
            }
        });

        /// <summary>How much of the edges lies where the letters are not.</summary>
        private static async Task<double> Beside(RealWindow real, double padding, double height, Avalonia.Layout.VerticalAlignment at)
        {
            var text = new TextBlock { Text = "Heading", FontSize = 40, Foreground = Brushes.Orange, Padding = new Thickness(padding), Height = height, VerticalAlignment = at };
            var window = new Avalonia.Controls.Window { Width = 400, Height = 200, Content = new Border { Background = Brushes.Black, Child = text } };
            try
            {
                window.Show();
                await Rest(real);
                var all = PixelRect.FromRect(new Rect(window.ClientSize), 1);
                var plain = Pixels(window, all);
                Bevel.SetEnabled(text, true);
                await Rest(real);
                var raised = Pixels(window, all);
                int outside = 0;
                for (int i = 0; i < plain.Length; i += 3)
                    if (plain[i] == 0 && plain[i + 1] == 0 && plain[i + 2] == 0 && raised[i] + raised[i + 1] + raised[i + 2] > 18) outside++;
                int edges = Count(plain, raised, Differs);
                Assert.True(edges >= 20, "no edges");
                return outside / (double)edges;
            }
            finally { window.Close(); real.Window.Activate(); await Rest(real); }
        }

        // The edges are put back after each layout, which must not start another one.
        [Fact]
        public Task TheEdgesDoNotKeepTheWindowLayingOut() => RealWindow.Run(async real =>
        {
            var title = Lettering(real.Named<Control>("NotesTitleBar"));
            await Rest(real);
            int passes = 0;
            void Pass(object? sender, EventArgs e) => passes++;
            title.LayoutUpdated += Pass;
            try { title.InvalidateMeasure(); await Rest(real); }
            finally { title.LayoutUpdated -= Pass; }
            Assert.True(passes is > 0 and <= 6, $"One change took {passes} layout passes");
        });
    }
}
