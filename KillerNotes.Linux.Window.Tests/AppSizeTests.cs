using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The window at each of the 91 app sizes from 70 to 250%: everything grows, and nothing is cut off that isn't at 100%.</summary>
    public sealed class AppSizeTests
    {
        private static readonly string[] Names = ["Failover runbook", "Driver packs", "New tech onboarding"];
        private static IEnumerable<double> Sizes => Enumerable.Range(0, 91).Select(i => 0.7 + i * 0.02);

        private static Rect In(RealWindow real, Control c) => new Rect(c.TranslatePoint(new Point(), real.Window)!.Value,
            c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), real.Window)!.Value).Normalize();

        private static Task Window(Theme look, Func<RealWindow, MainWindow, Task> test) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            var (theme, width, height, side) = (ThemeManager.Current, main.Width, main.Height, App.GetSetting("SidebarWidth"));
            var set = real.Find<NoteTabStrip>().Single().Set!;
            try
            {
                foreach (string name in Names)
                {
                    real.WriteNote("text");
                    real.Named<TextBox>("TitleBox").Text = name;
                    real.Settle();
                }
                ThemeManager.Apply(look);
                (main.Width, main.Height) = (1800, 1000);
                await Settle(real);
                await test(real, main);
            }
            finally
            {
                main.ApplyAppScale(1.0);
                ThemeManager.Apply(theme);
                (main.Width, main.Height) = (width, height);
                while (set.Tabs.Count > 1)
                {
                    int was = set.Tabs.Count;
                    real.Press(Avalonia.Input.Key.W, Avalonia.Input.RawInputModifiers.Control);
                    await real.Until(() => set.Tabs.Count < was, "a tab to close");
                }
                await Settle(real);
            }
        });

        private static async Task Settle(RealWindow real)
        {
            for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(15); }
        }

        private static async Task Each(RealWindow real, MainWindow main, Action<double, List<string>> look)
        {
            var wrong = new List<string>();
            foreach (double size in Sizes)
            {
                main.ApplyAppScale(size);
                await Settle(real);
                if (Math.Abs(size * 100 % 24) < 0.01 || Math.Abs(size - 1) < 0.001) real.Shoot($"size-{ThemeManager.Current}-{size * 100:0}");
                look(size, wrong);
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        // A one unit thin shape lost a stroke where it fell between two rows of pixels.
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task ThePlusIsWhole(Theme theme) => Window(theme, (real, main) => Each(real, main, (size, wrong) =>
        {
            Rect at = In(real, real.Named<Button>("NewTabButton"));
            using var picture = real.Picture();
            var center = at.Center;
            int reach = (int)(8 * size), wide = 0, tall = 0;
            var paper = Shade(picture, center.X - 4 * size, center.Y - 4 * size);
            bool Ink(double x, double y) => Math.Abs(Shade(picture, x, y) - paper) > 60;
            for (int row = -2; row <= 2; row++) wide = Math.Max(wide, Enumerable.Range(-reach, 2 * reach).Count(x => Ink(center.X + x, center.Y + row)));
            for (int column = -2; column <= 2; column++) tall = Math.Max(tall, Enumerable.Range(-reach, 2 * reach).Count(y => Ink(center.X + column, center.Y + y)));
            if (Math.Abs(wide - 11 * size) > 2 + size || Math.Abs(tall - wide) > 1) wrong.Add($"{size:P0}: {wide} wide, {tall} tall");
        }));

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task TheFooterGrows(Theme theme) => Window(theme, async (real, main) =>
        {
            var version = real.Named<KillerFamily.Controls.FooterCorner>("FooterCell").VersionText;
            Control bar = real.Named<Grid>("FooterParts").GetVisualAncestors().OfType<Border>().First(), grip = real.Named<Canvas>("ResizeGripDots");
            double word = In(real, version).Height;
            await Each(real, main, (size, wrong) =>
            {
                double tall = In(real, bar).Height, said = In(real, version).Height, dots = In(real, grip).Height;
                if (tall != Math.Round(24 * size) || Math.Abs(said - word * size) > 1 || Math.Abs(dots - 13 * size) > 0.6)
                    wrong.Add($"{size:P0}: {tall} tall, the version {said}, the grip {dots}");
                if (Math.Abs(In(real, bar).Bottom - In(real, main.FindControl<Grid>("RootGrid")!).Bottom) > 0.6) wrong.Add($"{size:P0}: it doesn't end with the window");
            });
        });

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task NothingIsCutOff(Theme theme) => Window(theme, async (real, main) =>
        {
            double was = 0;
            await Each(real, main, (size, wrong) =>
            {
                // Where not every tab fits, the list has the rest. A closed tab that is still fading out doesn't count.
                var open = real.Find<NoteTabStrip>().Single().Set!.Tabs;
                var names = real.Find<NoteTabFace>().Where(f => f.IsEffectivelyVisible && f.DataContext is NoteTab tab && open.Contains(tab))
                    .Select(f => (Face: f, Said: f.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "tabLbl"))).ToList();
                if (names.Count < 2 || names.All(t => t.Said.Text != Names[^1])) wrong.Add($"{size:P0}: {names.Count} tabs show");
                foreach (var (face, said) in names.Where(t => Names.Contains(t.Said.Text)))
                    if (said.GetVisualAncestors().OfType<Control>().TakeWhile(a => a != face).FirstOrDefault(a => In(real, a).Width + 0.6 * size < In(real, said).Width) is { } narrow)
                        wrong.Add($"{size:P0}: {said.Text} is cut off, {In(real, said).Width} in {In(real, narrow).Width} of {narrow.Name}");
                if (real.Named<TextBlock>("TitleTrim") is { IsEffectivelyVisible: true, Opacity: > 0 }) wrong.Add($"{size:P0}: the note's title is shortened");
                var field = real.Named<Grid>("SearchFieldContent");
                if (field.IsEffectivelyVisible && real.Named<TextBlock>("SearchHint") is var hint
                    && hint.TextLayout.TextLines[0].HasCollapsed) wrong.Add($"{size:P0}: the search's hint is shortened");
                if (!real.Named<TextBlock>("NewNoteLabel").IsEffectivelyVisible) wrong.Add($"{size:P0}: New note has no word");
                var list = real.Named<ListBox>("NotesList");
                double end = list.GetVisualDescendants().OfType<ScrollContentPresenter>().First() is { } seen ? In(real, seen).Right : 0;
                var dates = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 8 } s && s.StartsWith("20", StringComparison.Ordinal) && s.Contains(':')).ToList();
                if (dates.Count == 0) wrong.Add($"{size:P0}: no dates");
                foreach (var date in dates)
                    if (date.TextLayout.WidthIncludingTrailingWhitespace > date.Bounds.Width + 0.6 || In(real, date).Right > end + 0.6) { wrong.Add($"{size:P0}: {date.Text} is cut off"); break; }
                Rect arrow = In(real, real.Named<Button>("SidebarToggleBtn")), icons = In(real, real.Named<StackPanel>("RailStack"));
                if (icons.Bottom > In(real, real.Named<Grid>("SidebarRail")).Bottom) wrong.Add($"{size:P0}: the rail runs out at the bottom");
                if (icons.Top < arrow.Bottom) wrong.Add($"{size:P0}: the rail starts at {icons.Top}, and the arrow ends at {arrow.Bottom}");
                if (Math.Abs(size - 1) < 0.001) was = In(real, real.Named<Grid>("SidebarHost")).Width;
            });
            // Looking at a large size doesn't leave a wider sidebar behind.
            main.ApplyAppScale(1.0);
            await Settle(real);
            Assert.Equal(was, In(real, real.Named<Grid>("SidebarHost")).Width, 1.0);
        });

        // "DAY NOTES" ended in dots at 192%. A name too long for the sidebar at 100% may, but shows no less of itself.
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task AGroupNameIsWholeAtEverySizeIfItIsAt100(Theme theme) => Window(theme, async (real, main) =>
        {
            // The made-up notepad has groups of its own, some inside others.
            const string Long = "Server room cabling and labels for the new building";
            void Refresh() => typeof(MainWindow).GetMethod("RefreshList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, [false]);
            try
            {
                Refresh();   // back to the top of the list, where the groups are
                await Settle(real);
                List<TextBlock> Shown() => [.. real.Named<ListBox>("NotesList").GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "GroupNameText" && t.IsEffectivelyVisible)];
                await Each(real, main, (size, wrong) =>
                {
                    if (Shown().Count == 0) wrong.Add($"{size:P0}: no group shows");
                    foreach (var name in Shown().Where(n => n.TextLayout.TextLines[0].HasCollapsed)) wrong.Add($"{size:P0}: {name.Text} is cut off at {name.Bounds.Width:0}");
                });

                main.ApplyAppScale(1.0);
                await Settle(real);
                double before = In(real, real.Named<Grid>("SidebarHost")).Width;
                NoteStore.AddGroup(Long);
                Refresh();
                await Settle(real);
                Assert.Equal(before, In(real, real.Named<Grid>("SidebarHost")).Width, 1.0);
                double room = Shown().Single(n => n.Text!.Contains("cabling")).Bounds.Width;
                foreach (double size in new[] { 1.5, 1.92, 2.5 })
                {
                    main.ApplyAppScale(size);
                    await Settle(real);
                    Assert.True(Shown().Single(n => n.Text!.Contains("cabling")).Bounds.Width >= room - 1, $"{size:P0} shows less of a long name");
                }
            }
            finally
            {
                NoteStore.DeleteGroup(Long);
                Refresh();
            }
        });

        private static unsafe double Shade(WriteableBitmap picture, double x, double y)
        {
            using var pixels = picture.Lock();
            byte* p = (byte*)pixels.Address + (int)Math.Floor(y) * pixels.RowBytes + (int)Math.Floor(x) * 4;
            return (p[0] + p[1] + p[2]) / 3.0;
        }
    }
}
