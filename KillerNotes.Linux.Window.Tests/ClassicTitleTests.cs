using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>98SE's title bar holds what the other themes' does: the note search, and the tabs beside it. The tabs are
    /// Windows 98's, drawn to the pixel (KillerUI Controls/TitleTabs.cs).</summary>
    public sealed class ClassicTitleTests
    {
        private const string White = "FFFFFF", Light = "DFDFDF", Shade = "808080", Dark = "000000", Face = "C0C0C0", Closed = "9F9F9F";

        private static NoteTabStrip Strip(RealWindow real) => real.Find<NoteTabStrip>().Single();
        private static Rect In(RealWindow real, Control c) => new(c.TranslatePoint(new Point(), real.Window)!.Value,
            c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), real.Window)!.Value);
        private static Rect Bar(RealWindow real) => In(real, real.Named<Grid>("NotesTitleBar"));
        private static Rect Page(RealWindow real) => In(real, real.Named<Border>("NotePaneFace"));
        private static bool Up(RealWindow real) => ReferenceEquals(Strip(real).Parent, real.Named<Grid>("NotesTitleBar"));
        private static List<NoteTabFace> Faces(RealWindow real) =>
            [.. real.Find<NoteTabFace>().Where(f => f.IsEffectivelyVisible).OrderBy(f => In(real, f).X)];

        private static void Do(MainWindow main, string method, params object[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, with);

        private static async Task Settle(RealWindow real)
        {
            for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(25); }
        }

        /// <summary>The window in 98SE with this many notes in tabs, and everything back afterwards.</summary>
        private static Task Classic(int tabs, double wide, Func<RealWindow, MainWindow, Task> test, bool docked = false, params string[] titles) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            var (theme, width, wasDocked) = (ThemeManager.Current, real.Window.Width, MainWindow.FormatBarDocked);
            var set = Strip(real).Set!;
            async Task Shut(int to)
            {
                while (set.Tabs.Count > to)
                {
                    int was = set.Tabs.Count;
                    real.Press(Key.W, RawInputModifiers.Control);
                    await real.Until(() => set.Tabs.Count < was, "a tab to close");
                }
            }
            try
            {
                await Shut(1);
                foreach (string title in titles)
                {
                    real.WriteNote("text");
                    real.Named<TextBox>("TitleBox").Text = title;
                    real.Settle();
                }
                while (set.Tabs.Count < tabs) real.WriteNote("a note in a tab");
                if (titles.Length > 0) Do(main, "CloseTab", set.Tabs[0].NoteId);
                ThemeManager.Apply(Theme.SE98);
                if (MainWindow.FormatBarDocked != docked) main.ToggleFormatBarPlacement();
                real.Window.Width = wide;
                await Settle(real);
                await test(real, main);
            }
            finally
            {
                if (MainWindow.FormatBarDocked != wasDocked) main.ToggleFormatBarPlacement();
                main.ApplyAppScale(1.0);
                ThemeManager.Apply(theme);
                real.Window.Width = width;
                await Shut(1);
                await Settle(real);
            }
        });

        // The search box is as tall as the window's buttons and stands on their line. The tabs make the caption 28.
        [Fact]
        public Task TheSearchAndTheTabsAreInTheCaption() => Classic(3, 1700, (real, _) =>
        {
            real.Shoot("classic-3-tabs");
            Rect bar = Bar(real), search = In(real, real.Named<Control>("TitleNoteSearch"));
            Assert.Equal(28, bar.Height, 0.1);
            Rect button = In(real, real.Named<Control>("CloseBtn"));
            Assert.Equal((308.0, 24.0, bar.Top + 2), (search.Width, search.Height, search.Top));
            foreach (Rect at in new[] { search, In(real, real.Named<Control>("SearchFilterBtn")), In(real, real.Named<Control>("SidebarReplaceBtn")) })
                Assert.Equal((button.Top, button.Height), (at.Top, at.Height));
            Assert.True(Up(real), "The tabs aren't in the caption.");
            Assert.True(In(real, Strip(real)).Left - search.Right >= 119, "Nothing is left to drag the window by.");
            Assert.Equal(bar.Bottom, Page(real).Top, 0.1);
            return Task.CompletedTask;
        });

        /// <summary>The icon has 2 over and under it, and the name is as large as KillerUI's TitleBarSize says.</summary>
        [Fact]
        public Task TheIconFillsTheCaptionAndTheNameIsLarge() => Classic(3, 1700, (real, _) =>
        {
            Rect bar = Bar(real), icon = In(real, real.Named<KillerNotes.Controls.AppIcon>("TitleIcon"));
            Assert.Equal((bar.Y + 2, bar.Bottom - 2), (icon.Y, icon.Bottom));
            var name = real.Named<KillerNotes.Controls.AppMark>("LogoBar").GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "KillerNotes" && t.IsEffectivelyVisible);
            Assert.Equal(14, name.FontSize);
            return Task.CompletedTask;
        });

        /// <summary>The color picker shows its own name and color wheel in one piece, and plain letters in 98SE's caption.</summary>
        [Fact]
        public Task TheColorPickerHasItsNameInOnePiece() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            KillerNotes.Controls.ColorPickerDialog? picker = null;
            try
            {
                foreach (var (theme, piece) in new[] { (Theme.Dark, true), (Theme.SE98, false) })
                {
                    picker?.Close();
                    ThemeManager.Apply(theme);
                    picker = new(null, Avalonia.Media.Colors.Red);
                    picker.Show();
                    await Settle(real);
                    RealWindow.Shoot($"color-picker-{theme}", picker);
                    var mark = Assert.Single(picker.GetVisualDescendants().OfType<KillerNotes.Controls.AppMark>());
                    Assert.Same(KillerFamily.Controls.WordmarkArtColor.Own, mark.Mark);
                    Assert.Equal(piece, mark.HasPiece);
                }
            }
            finally { picker?.Close(); ThemeManager.Apply(before); }
        });

        /// <summary>A title band built in code has its icon at the left edge in 98SE, in the band's middle, as every other dialog's.
        /// In the other themes it stays 14 in.</summary>
        [Theory]
        [InlineData("color picker")]
        [InlineData("speech model")]
        [InlineData("sketch pad")]
        public Task ABandBuiltInCodeStartsAtTheEdge(string which) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            try
            {
                foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    Avalonia.Controls.Window window = which switch
                    {
                        "color picker" => new KillerNotes.Controls.ColorPickerDialog(null, Avalonia.Media.Colors.Red),
                        "speech model" => new KillerNotes.Controls.Dictation.WhisperModelDialog(null),
                        _ => new KillerNotes.Controls.Sketch.SketchPadWindow(null, (_, _, _) => { }),
                    };
                    window.Show();
                    try
                    {
                        await Settle(real);
                        RealWindow.Shoot($"band-{which.Replace(' ', '-')}-{theme}", window);
                        Rect At(Control c) => new(c.TranslatePoint(new Point(), window)!.Value, c.Bounds.Size);
                        var mark = window.GetVisualDescendants().OfType<KillerNotes.Controls.AppMark>().First(m => m.IsEffectivelyVisible);
                        Rect band = At(mark.GetVisualAncestors().OfType<Control>().First(c => !double.IsNaN(c.Height)));
                        if (theme == Theme.Dark) { Assert.Equal(14, At(mark).X - band.X, 0.5); continue; }
                        Rect icon = At(mark.GetVisualDescendants().OfType<KillerNotes.Controls.AppIcon>().First(i => i.IsEffectivelyVisible));
                        Assert.InRange(icon.X - band.X, 1, 2);
                        Assert.Equal(band.Center.Y, icon.Center.Y, 0.5);
                        Rect close = At(window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && At(b).Y < band.Bottom));
                        Assert.Equal(2, band.Right - close.Right, 0.5);
                    }
                    finally { window.Close(); }
                }
            }
            finally { ThemeManager.Apply(before); }
        });

        [Fact]
        public Task WithoutTabsTheCaptionAndThePageStayWhereTheyAre() => Classic(1, 1700, (real, _) =>
        {
            real.Shoot("classic-1-note");
            Assert.False(Strip(real).IsVisible);
            Assert.Equal(28, Bar(real).Height, 0.1);
            Assert.Equal(Bar(real).Bottom, Page(real).Top, 0.1);
            return Task.CompletedTask;
        });

        // The window card's tile works in 98SE too. With it off the strip has a row of its own under the caption, and
        // the search stays where it is.
        [Fact]
        public Task TheTileGivesTheTabsTheirRowAndTheSearchStays() => Classic(3, 1700, async (real, main) =>
        {
            Rect bar = Bar(real);
            try
            {
                real.Click(real.Named<Grid>("NotesTitleBar"), new Point(600, 10), MouseButton.Right);
                await real.Choose("Tabs in title bar");
                await Settle(real);
                real.Shoot("classic-row");
                Assert.False(Up(real));
                Assert.Equal(bar, Bar(real));
                Assert.InRange(In(real, real.Named<Control>("TitleNoteSearch")).Bottom, bar.Top, bar.Bottom);
                Assert.True(Page(real).Top > bar.Bottom + 20, "The page has no room for the tabs above it.");
            }
            finally { main.SetTabsInTitleBar(true); }
        });

        // Their dark signs would drown in the navy caption, so each stands on a raised gray face as the window buttons do,
        // and the two after the tabs stand on the window buttons' line.
        [Fact]
        public Task EveryButtonInTheCaptionIsRaisedGray() => Classic(12, 1100, (real, _) =>
        {
            real.Shoot("classic-buttons");
            using var picture = real.Picture();
            double line = In(real, real.Named<Control>("DatabasesBtn")).Center.Y;
            foreach (string name in new[] { "SearchFilterBtn", "SidebarReplaceBtn", "TabOverflowButton", "NewTabButton" })
            {
                Rect at = In(real, real.Named<Button>(name));
                Assert.True(at.Width > 0, name + " isn't there.");
                Assert.Equal((name, White, Face, Dark), (name, At(picture, at.Left + 3, at.Top), At(picture, at.Left + 3, at.Top + 3), At(picture, at.Left + 3, at.Bottom - 1)));
                Assert.Equal(line, at.Center.Y, 0.6);
            }
            return Task.CompletedTask;
        });

        // A closed tab is 4 lower than the open one. If it asks for more room than that, the row cuts letters like g off at
        // their feet.
        [Fact]
        public Task LettersKeepTheirFeetOnAClosedTab() => Classic(0, 1700, (real, _) =>
        {
            real.Shoot("classic-feet");
            var ink = new List<(double Top, double Foot)>();
            using var picture = real.Picture();
            foreach (var face in Faces(real))
            {
                Rect at = In(real, face);
                string paper = At(picture, at.Left + 6, at.Top + 6);
                var rows = Enumerable.Range((int)at.Top + 3, (int)at.Height - 6)
                    .Where(y => Enumerable.Range((int)at.Left + 10, 60).Any(x => At(picture, x, y) != paper)).ToList();
                ink.Add((rows[0], rows[^1]));
            }
            Assert.Equal(2, ink.Count);
            Assert.Equal(ink[0], ink[1]);
            // Six rows of a small letter and three of the foot under it.
            Assert.Equal(9, ink[0].Foot - ink[0].Top + 1);
            return Task.CompletedTask;
        }, titles: ["gypsy", "gypsy"]);

        // Windows 98's tab control on the caption, whatever the app size and the screen's scale, over a docked and a floating
        // format bar, with the open tab first, in the middle and last. Every edge is two lines, white and #dfdfdf at the top
        // and left, #808080 and black at the right. The open tab covers its neighbors' edges and stands higher, and it runs
        // on into the page where the closed ones end on the page's own white line.
        [Theory]
        [InlineData(1.0, 1.0, false)]
        [InlineData(1.1, 1.0, false)]
        [InlineData(1.25, 1.0, false)]
        [InlineData(1.5, 1.0, false)]
        [InlineData(1.5, 1.0, true)]
        [InlineData(1.0, 1.25, false)]
        [InlineData(1.0, 1.5, false)]
        [InlineData(1.0, 2.0, false)]   // two pixels from here on
        [InlineData(1.1, 1.25, false)]
        [InlineData(1.0, 1.0, true)]
        [InlineData(1.25, 1.0, true)]
        [InlineData(1.0, 1.25, true)]
        public Task TheTabsAreWindows98sAtEverySize(double app, double screen, bool docked) => Classic(3, 1700, async (real, main) =>
        {
            try
            {
                main.ApplyAppScale(app);
                real.Window.SetRenderScaling(screen);
                for (int open = 0; open < 3; open++)
                {
                    real.Click(Faces(real)[open], new Point(30, 12));
                    await Settle(real);
                    real.Shoot($"classic-{app * 100:0}-{screen * 100:0}{(docked ? "-docked" : "")}-{open}");
                    using var picture = real.Picture();
                    string Color(double x, double y) => At(picture, x, y) is White or Light or Shade or Dark or Face or Closed ? At(picture, x, y) : "caption";
                    // What a line of pixels passes through, each color once.
                    string Down(double x, double from, double to) => Once(Enumerable.Range((int)from, (int)to - (int)from).Select(y => Color((int)x, y)));
                    string Along(double y, double from, double to) => Once(Enumerable.Range((int)from, (int)to - (int)from).Select(x => Color(x, y)));
                    static string Once(IEnumerable<string> colors) => string.Join(" ", colors.Aggregate(new List<string>(), (seen, c) => { if (seen.Count == 0 || seen[^1] != c) seen.Add(c); return seen; }));
                    static double Line(double at) => Math.Floor(at + 0.5);

                    string size = $"app {app:P0}, screen {screen:P0}, tab {open} open: ";
                    double bar = Line(Bar(real).Top * screen), page = Line(Page(real).Top * screen), inner = Line((Page(real).Top + app) * screen), under = Line((Page(real).Top + 3 * app) * screen);
                    var tabs = Faces(real).Select(f => In(real, f)).Select(r => new Rect(r.TopLeft * screen, r.BottomRight * screen)).ToList();
                    for (int i = 0; i < 3; i++)
                    {
                        string want = i == open ? $"caption {White} {Light} {Face}" : $"caption {White} {Light} {Closed} {White} {Light} {Face}";
                        Assert.Equal((size, i, want), (size, i, Down(tabs[i].Right - 45 * screen * app, bar, under)));
                    }
                    Assert.Equal((size, $"caption {White} {Light} {Face}"), (size, Down(tabs[0].Left - 6 * screen * app, bar, under)));   // the search can be as near as 8

                    string left = $"{White} {Light}", right = $"{Shade} {Dark}";
                    string[] across =
                    [
                        $"caption {left} {Face} {right} {Closed} {right} {left} {Closed} {right} caption",
                        $"caption {left} {Closed} {left} {Face} {right} {Closed} {right} caption",
                        $"caption {left} {Closed} {right} {left} {Closed} {left} {Face} {right} caption",
                    ];
                    double row = Line((Bar(real).Top + 7 * app) * screen), first = tabs[0].Left - 6 * screen * app, end = In(real, real.Named<Control>("NewTabButton")).Left * screen;
                    Assert.Equal((size, across[open]), (size, Along(row, first, end)));

                    // The bar grows with the app as one piece, and every line of an edge is as thick as the next one.
                    Assert.Equal(28 * app, Bar(real).Height, 0.6);
                    // Within a pixel, over and under together.
                    Assert.Equal(24 * app, In(real, real.Named<Control>("TitleNoteSearch")).Height, 1.1);
                    Assert.Equal(In(real, real.Named<Control>("CloseBtn")).Height, In(real, real.Named<Control>("TitleNoteSearch")).Height, 0.1);
                    // One pixel until 200%, as on the window's buttons.
                    int line = Math.Max(1, (int)Math.Floor(app * screen + 0.001)), length = 0;
                    string was = "caption";
                    for (int x = (int)first; x < (int)end; x++)
                    {
                        string now = Color(x, row);
                        if (now == was) { length++; continue; }
                        if (was is White or Light or Shade or Dark) Assert.Equal((size, x, was, line), (size, x, was, length));
                        (was, length) = (now, 1);
                    }

                    // The open tab's right side ends in the page's white line, and its face goes on through the next one.
                    double middle = tabs[open].Right - 45 * screen * app, beyond = tabs[open].Right + 8 * screen * app;
                    Assert.Equal((size, $"{Face} {right} {White}"), (size, Along(page, middle, beyond)));
                    Assert.Equal((size, $"{Face} {Light}"), (size, Along(inner, middle, beyond)));
                }
            }
            finally { real.Window.SetRenderScaling(1); }
        }, docked, "One", "Two", "Three");

        // The sidebar on the right, and a language that is read from the right: the tabs stay over their page.
        [Theory]
        [InlineData(true, "EnUS")]
        [InlineData(false, "Ar")]
        [InlineData(true, "Ar")]
        public Task TheTabsStandOnTheirPageOnEitherSide(bool right, string language) => Classic(3, 1300, async (real, main) =>
        {
            void Speak(Locale spoken) { LocaleManager.Apply(spoken); Do(main, "LanguageChanged"); }
            var was = LocaleManager.Current;
            try
            {
                Speak(Enum.Parse<Locale>(language));
                Do(main, "SelectSidebarSide", right);
                await Settle(real);
                real.Shoot($"classic-{(right ? "right" : "left")}-{language}");
                Assert.True(Up(real));
                Rect strip = In(real, Strip(real)).Normalize(), page = Page(real).Normalize();
                Assert.InRange(strip.Left, page.Left, page.Right);
                Assert.InRange(strip.Right, page.Left, page.Right);
            }
            finally { Do(main, "SelectSidebarSide", false); Speak(was); }
        });

        // Behind the lock screen only the title is left, in a caption as short as the theme's.
        [Fact]
        public Task TheCaptionIsShortWhileLocked() => Classic(2, 1700, async (real, _) =>
        {
            const string password = "classic title test";
            var security = (Features.Security.SecurityController)typeof(MainWindow).GetField("_security", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            NoteStore.SetPassword(password);
            try
            {
                Assert.True(security.LockNow(automatic: false));
                await Settle(real);
                real.Shoot("classic-locked");
                Assert.Equal(22, Bar(real).Height, 0.1);
            }
            finally
            {
                security.Unlock(password);
                NoteStore.SetPassword(null);
                await Settle(real);
            }
            real.Shoot("classic-unlocked");
            Assert.Equal(28, Bar(real).Height, 0.1);
            Assert.True(Up(real), "The tabs didn't come back to the caption.");
            Assert.Equal(Bar(real).Bottom + 2, In(real, Strip(real)).Bottom, 0.1);
        });

        private static unsafe string At(WriteableBitmap picture, double x, double y)
        {
            using var pixels = picture.Lock();
            byte* p = (byte*)pixels.Address + (int)Math.Round(y) * pixels.RowBytes + (int)Math.Round(x) * 4;
            return $"{p[2]:X2}{p[1]:X2}{p[0]:X2}";
        }
    }
}
