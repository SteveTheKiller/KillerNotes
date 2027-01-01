using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The Animations box in App Settings. With it off, everything is at its end at once.</summary>
    public sealed class AnimationTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, with);

        /// <summary>One pass of the window's own work, far shorter than any animation.</summary>
        private static async Task Moment(RealWindow real)
        {
            real.Settle();
            await Task.Delay(15);
            real.Settle();
        }

        private static async Task Rest(RealWindow real)
        {
            for (int i = 0; i < 20 / Anim.Speed; i++) { real.Settle(); await Task.Delay(25); }
        }

        /// <summary>For looking at a motion right after it starts: a busy computer can take longer for that than the motion does.</summary>
        private static Task RunSlowly(Func<RealWindow, Task> test, double speed = .3) => RealWindow.Run(async real =>
        {
            Anim.Speed = speed;
            try { await test(real); }
            finally { Anim.Speed = 1; }
        });

        private static double SidebarWide(RealWindow real) => real.Named<Control>("SidebarPanel") is { IsVisible: true } panel ? panel.Bounds.Width : 0;

        [Fact]
        public Task TheBoxTurnsAnimationsOffAndStaysOff() => RealWindow.Run(async real =>
        {
            try
            {
                Assert.True(AnimationSwitch.On);
                for (int time = 0; time < 2; time++)
                {
                    bool before = AnimationSwitch.On;
                    await real.InDialog<AppSettingsDialog>(() => Call(real, "ShowAppSettings"), async dialog =>
                    {
                        var box = dialog.FindControl<CheckBox>("AnimationsBox")!;
                        Assert.Equal(before, box.IsChecked);
                        real.Click(box);
                        await Moment(real);
                        Assert.Equal(!before, Anim.Enabled);
                    });
                    Assert.Equal(before ? "0" : "1", ThemeManager.GetSetting("Animations"));
                }
            }
            finally { AnimationSwitch.On = true; }
        });

        [Fact]
        public Task WithoutAnimationsTheSidebarFindBarAndCalculatorAreThereAtOnce() => RealWindow.Run(async real =>
        {
            try
            {
                AnimationSwitch.On = false;
                Call(real, "ToggleSidebar");
                await Moment(real);
                Assert.Equal(0, SidebarWide(real));
                Call(real, "ToggleSidebar");
                await Moment(real);
                Assert.True(SidebarWide(real) > 100, $"The sidebar is {SidebarWide(real)} wide.");

                Call(real, "OpenFindBar");
                await Moment(real);
                Assert.Equal(1, real.Named<Border>("FindBar").Opacity);
                Call(real, "CloseFindBar");
                await Moment(real);
                Assert.False(real.Named<Border>("FindBar").IsVisible);

                Call(real, "OpenKalc");
                await Moment(real);
                Assert.True(real.Named<Border>("KalcPanel").Bounds.Height > 200);
                Call(real, "CloseKalc");
                await Moment(real);
                Assert.False(real.Named<Border>("KalcPanel").IsVisible);
            }
            finally { AnimationSwitch.On = true; await Rest(real); }
        });

        [Theory]
        [InlineData("ToggleShortcutsOverlay", "ShortcutsOverlay")]
        [InlineData("ShowAboutOverlay", "AboutOverlay")]
        [InlineData("OpenFontsDialog", "FontsOverlay")]
        public Task ACardFadesOutAndTheNoteHasTheKeyboardAgain(string open, string name) => RunSlowly(async real =>
        {
            var card = real.Named<Control>(name);
            try
            {
                Call(real, "CreateNewNote", false, 0);
                await Rest(real);
                var before = real.Window.FocusManager!.GetFocusedElement();
                Call(real, open);
                await Rest(real);
                Assert.True(card.IsVisible);

                Call(real, "FadeOverlayOut", card);
                real.Settle();
                Assert.True(card.IsVisible, "The card went without a fade.");
                await Rest(real);
                Assert.False(card.IsVisible);
                Assert.Same(before, real.Window.FocusManager!.GetFocusedElement());

                // Opened again in the middle of its fade it stays, and still knows where the keyboard came from.
                Call(real, open);
                await Rest(real);
                Call(real, "FadeOverlayOut", card);
                Call(real, open);
                await Rest(real);
                Assert.True(card.IsVisible);
                Assert.Equal(1, card.Opacity);

                // Whoever goes on at once doesn't wait for the fade.
                Call(real, "FadeOverlayOut", card);
                Call(real, "FinishOverlayFades");
                Assert.False(card.IsVisible);
                Assert.Same(before, real.Window.FocusManager!.GetFocusedElement());
            }
            finally { if (card.IsVisible) Call(real, "FadeOverlayOut", card); await Rest(real); }
        });

        [Fact]
        public Task TheOutlineAndTheReplaceRowSlide() => RunSlowly(async real =>
        {
            var outline = real.Named<Border>("OutlinePane");
            var row = real.Named<Control>("ReplaceRow");
            // Every size on the way counts, because on a busy computer a whole slide can run before the test looks for the first time.
            List<double> widths = [], heights = [];
            void Wide(object? _, SizeChangedEventArgs e) => widths.Add(e.NewSize.Width);
            void High(object? _, SizeChangedEventArgs e) => heights.Add(e.NewSize.Height);
            outline.SizeChanged += Wide;
            row.SizeChanged += High;
            try
            {
                Call(real, "CreateNewNote", false, 0);
                await Rest(real);
                widths.Clear();
                Call(real, "ToggleOutline");
                await Rest(real);
                Assert.True(widths.Any(w => w is > 5 and < 200), $"The outline opened at once: {string.Join(" ", widths)}");
                Assert.Equal(220, outline.Bounds.Width, 1);
                widths.Clear();
                Call(real, "ToggleOutline");
                await Rest(real);
                Assert.True(widths.Any(w => w is > 5 and < 200), $"The outline went at once: {string.Join(" ", widths)}");
                Assert.False(outline.IsVisible);

                Call(real, "OpenFindBar");
                await Rest(real);
                heights.Clear();
                Call(real, "OpenReplaceBar");
                await Rest(real);
                Assert.True(heights.Any(h => h is > 1 and < 20), $"The replace row opened at once: {string.Join(" ", heights)}");
                Assert.True(row.Bounds.Height >= 26, $"The replace row is {row.Bounds.Height} high.");
            }
            finally
            {
                outline.SizeChanged -= Wide;
                row.SizeChanged -= High;
                Call(real, "CloseFindBar");
                await Rest(real);
            }
            Assert.False(row.IsVisible);
        }, .1);   // one picture of the window can take as long as a slide at .3

        [Fact]
        public Task ThePickedThemeFadesIn() => RunSlowly(async real =>
        {
            Pictures? Pair() => Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer((Avalonia.Visual)real.Window.Content!)!
                .Children.OfType<Panel>().Select(p => new Pictures(p)).FirstOrDefault(p => p.Two);
            var start = ThemeManager.Saved;
            try
            {
                Assert.Null(Pair());
                Call(real, "PickTheme", start == Theme.Dark ? Theme.Light : Theme.Dark);
                Assert.NotNull(Pair());
                await Rest(real);
                Assert.Null(Pair());

                AnimationSwitch.On = false;
                Call(real, "PickTheme", start);
                Assert.Null(Pair());
                Assert.Equal(start, ThemeManager.Saved);
            }
            finally { AnimationSwitch.On = true; ThemeManager.Apply(start); await Rest(real); }
        });

        private sealed record Pictures(Panel Panel) { internal bool Two => Panel.Children.Count == 2 && Panel.Children.All(c => c is Image); }

        [Fact]
        public Task TheSearchBoxGrowsOutOfItsIcon() => RunSlowly(async real =>
        {
            var box = real.Named<Control>("TitleNoteSearch");
            real.Window.Width = 1200;
            try
            {
                await Rest(real);
                double wide = box.Bounds.Width;
                Assert.True(wide >= 200, $"The search is {wide} wide.");
                Call(real, "SearchBarVisibility_Click", null, null);
                real.Settle();
                Assert.True(box.Bounds.Width > 30, "The search box shrank at once.");
                await Rest(real);
                Assert.Equal(30, box.Bounds.Width, 1);
                Call(real, "SearchBarVisibility_Click", null, null);
                real.Settle();
                Assert.True(box.Bounds.Width < wide, "The search box grew at once.");
                await Rest(real);
                Assert.Equal(wide, box.Bounds.Width, 1);
            }
            finally { if (ThemeManager.GetSetting("TitleSearchCollapsed") == "1") Call(real, "SearchBarVisibility_Click", null, null); await Rest(real); }
        }, .1);
    }
}
