using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The tabs in the title bar, measured in the real window. The numbers are the family's (KillerUI Controls/TitleTabs.cs).</summary>
    public sealed class TitleTabTests
    {
        private static NoteTabStrip Strip(RealWindow real) => real.Find<NoteTabStrip>().Single();

        private static Rect In(RealWindow real, Control c) => new Rect(c.TranslatePoint(new Point(), real.Window)!.Value,
            c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), real.Window)!.Value).Normalize();

        private static List<NoteTabFace> Faces(RealWindow real) =>
            real.Find<NoteTabFace>().Where(f => f.IsEffectivelyVisible).OrderBy(f => In(real, f).X).ToList();

        private static List<Rect> Tabs(RealWindow real) => Faces(real).Select(f => In(real, f)).ToList();

        private static async Task Wide(RealWindow real, double wide)
        {
            real.Window.Width = wide;
            for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(20); }
        }

        private static async Task Open(RealWindow real, int tabs, double wide)
        {
            while (Strip(real).Set!.Tabs.Count > tabs)
            {
                int was = Strip(real).Set!.Tabs.Count;
                real.Press(Key.W, RawInputModifiers.Control);
                await real.Until(() => Strip(real).Set!.Tabs.Count < was, "a tab to close");
            }
            while (Strip(real).Set!.Tabs.Count < tabs) real.WriteNote("a note in a tab");
            await Wide(real, wide);
        }

        private static bool InTitleBar(RealWindow real) => ReferenceEquals(Strip(real).Parent, TitleBar(real));
        private static Grid TitleBar(RealWindow real) => real.Named<Grid>("NotesTitleBar");

        private static double ToDragBy(RealWindow real)
        {
            var search = real.Named<Control>("TitleNoteSearch");
            return In(real, Strip(real)).Left - In(real, search).Right - search.Margin.Right;
        }

        private static bool OpenNoteHasATab(RealWindow real) => Faces(real).Any(f => ((NoteTab)f.DataContext!).NoteId == real.NoteId);

        [Fact]
        public Task OneNoteHidesTheStripAndTheSecondBringsItBack() => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 1, 1700);
                real.Shoot("tabs-1");
                Assert.False(Strip(real).IsVisible);
                await Open(real, 2, 1700);
                real.Shoot("tabs-2");
                Assert.True(Strip(real).IsVisible);
                Assert.Equal(2, Tabs(real).Count);
                await Open(real, 1, 1700);
                Assert.False(Strip(real).IsVisible);
            }
            finally { real.Window.Width = 1200; }
        });

        [Fact]
        public Task TheTabsFillTheTitleBarsHeight() => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 2, 1700);
                Assert.True(InTitleBar(real));
                Rect bar = In(real, TitleBar(real));
                Assert.Equal(29, bar.Height, 0.6);
                Assert.All(Tabs(real), tab =>
                {
                    Assert.Equal(27, tab.Height, 0.6);
                    Assert.Equal(165, tab.Width, 0.6);
                    Assert.True(tab.Top >= bar.Top + 2, $"A tab starts {tab.Top - bar.Top} under the bar's top.");
                });
                // The open tab's title and close button are level with the others'.
                foreach (string part in new[] { "tabLbl", "tabClose" })
                {
                    var tops = real.Find<Control>().Where(c => c.Name == part && c.IsEffectivelyVisible).Select(c => In(real, c).Center.Y).ToList();
                    Assert.Equal(2, tops.Count);
                    Assert.Equal(tops[0], tops[1], 0.6);
                }
            }
            finally { real.Window.Width = 1200; }
        });

        [Fact]
        public Task TabsThatDoNotFitGoInTheListAndTheStripStaysInTheTitleBar() => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 12, 1700);
                foreach (var (wide, name) in new[] { (1700, "wide"), (1400, "medium"), (1100, "narrow") })
                {
                    await Wide(real, wide);
                    real.Shoot("tabs-12-" + name);
                    Assert.True(InTitleBar(real), $"At {wide} the tabs left the title bar.");
                    Assert.All(Tabs(real), tab => Assert.InRange(tab.Width, 99.5, 165.5));
                    Assert.InRange(Tabs(real).Count, 1, 11);
                    Assert.True(OpenNoteHasATab(real), $"At {wide} the open note has no tab.");
                    Assert.True(ToDragBy(real) >= 119.5, $"At {wide} only {ToDragBy(real)} is left to drag by.");
                    var more = real.Named<Button>("TabOverflowButton");
                    Assert.True(more.IsVisible);
                    int hidden = 12 - Tabs(real).Count;
                    real.Click(more);
                    await real.Until(() => RealWindow.Shown<MenuItem>().Count() == hidden, $"{hidden} notes in the list at {wide}");
                    real.Shoot("tabs-12-" + name + "-list");
                    real.Press(Key.Escape);
                    await real.Until(() => !RealWindow.Shown<MenuItem>().Any(), "the list to close");
                }
            }
            finally { await Open(real, 2, 1200); }
        });

        /// <summary>Nothing in the strip cuts the open tab's feet, at its first tab or its last, in the title bar or in a row
        /// of its own, and the strip's buttons still take the mouse. Its shadow is in <see cref="TabShadowTests"/>.</summary>
        [Theory]
        [InlineData(1200)]
        [InlineData(760)]
        public Task TheOpenTabsShadowHasRoomAtBothEnds(double wide) => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 4, wide);
                Assert.Equal(wide > 1000, InTitleBar(real));
                foreach (bool first in new[] { true, false })
                {
                    var tab = first ? Faces(real)[0] : Faces(real)[^1];
                    real.Click(tab, new Point(20, 12));
                    await Wide(real, wide);
                    Rect shadow = In(real, tab).Inflate(new Thickness(KillerNotes.Controls.TabShade.Reach, 0));
                    for (var up = tab.GetVisualParent() as Control; up != null && up != real.Window; up = up.GetVisualParent() as Control)
                        if (up.ClipToBounds)
                            Assert.True(In(real, up).Left <= shadow.Left + 0.6 && In(real, up).Right >= shadow.Right - 0.6,
                                $"{up.GetType().Name} from {In(real, up).Left} to {In(real, up).Right} cuts the shadow from {shadow.Left} to {shadow.Right}.");
                }
                foreach (string name in new[] { "TabOverflowButton", "NewTabButton" })
                {
                    var button = real.Named<Button>(name);
                    Rect at = In(real, button);
                    var hit = real.Window.InputHitTest(new Point(at.Left + 2, at.Center.Y)) as Visual;
                    Assert.True(!button.IsVisible || hit != null && (hit == button || button.IsVisualAncestorOf(hit)), $"{name} is covered by {hit?.GetType().Name}.");
                }
            }
            finally { await Open(real, 2, 1200); }
        });

        // The open tab's sides curve out at the foot. Compared with a place further out on the same rows.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public Task TheOpenTabHasBothItsFeet(int which) => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 2, 1700);
                real.Click(Faces(real)[which], new Point(30, 12));
                await Wide(real, 1700);
                var tab = Tabs(real)[which];
                real.Shoot($"foot-{which}");
                using var picture = real.Picture();
                double left = Brightness(picture, new(tab.Left - 3, tab.Bottom - 4, 3, 3)), right = Brightness(picture, new(tab.Right, tab.Bottom - 4, 3, 3));
                double bar = Brightness(picture, new(tab.Right, tab.Top + 8, 3, 3));
                Assert.True(left > bar + 3, $"The left foot is {left:0.0} bright, the bar {bar:0.0}.");
                Assert.True(right > bar + 3, $"The right foot is {right:0.0} bright, the bar {bar:0.0}.");
            }
            finally { await Open(real, 2, 1200); }
        });

        private static unsafe double Brightness(Avalonia.Media.Imaging.WriteableBitmap picture, Rect at)
        {
            using var pixels = picture.Lock();
            double sum = 0;
            int count = 0;
            for (int y = (int)at.Top; y < (int)at.Top + (int)at.Height; y++)
                for (int x = (int)Math.Round(at.Left); x < (int)Math.Round(at.Left) + (int)at.Width; x++, count++)
                {
                    byte* pixel = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                    sum += (pixel[0] + pixel[1] + pixel[2]) / 3.0;
                }
            return sum / count;
        }

        private static double Search(RealWindow real) => real.Named<Control>("TitleNoteSearch").Bounds.Width;

        // The window opens 1080px wide, and the tabs are in its title bar with the search box showing.
        [Theory]
        [InlineData(1, 308, 0)]
        [InlineData(2, 200, 2)]
        [InlineData(4, 200, 2)]
        [InlineData(12, 200, 2)]
        public Task TheDefaultWindowHasItsTabsInTheTitleBar(int notes, double search, int shown) => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, notes, 1080);
                real.Shoot($"default-{notes}");
                Assert.Equal(search, Search(real), 1.0);
                Assert.Equal(shown, Tabs(real).Count);
                if (notes == 1) return;
                Assert.True(InTitleBar(real));
                Assert.True(OpenNoteHasATab(real));
                Assert.InRange(ToDragBy(real), 119.5, 122);
            }
            finally { await Open(real, 2, 1200); }
        });

        // Room is given up in one order: tabs to 120, the search box to 200, tabs to 100, the overflow menu, the search
        // box to its icon, the strip's own row. It comes back in reverse, and at any one width it is always the same.
        [Theory]
        [InlineData(4)]
        [InlineData(12)]
        public Task ACrowdedTitleBarGivesUpRoomInOrderAndTakesItBack(int notes) => RealWindow.Run(async real =>
        {
            (double Search, int Shown, double Tab, bool Up) Look() =>
                (Math.Round(Search(real)), Tabs(real).Count, Math.Round(Tabs(real)[0].Width), InTitleBar(real));
            try
            {
                await Open(real, notes, 1700);
                var down = new Dictionary<double, (double Search, int Shown, double Tab, bool Up)>();
                string last = "";
                for (double wide = 1700; wide >= 730; wide -= 10)
                {
                    await Wide(real, wide);
                    var now = down[wide] = Look();
                    string at = $"At {wide} with {notes} notes ({now})";
                    Assert.True(OpenNoteHasATab(real), at + " the open note has no tab.");
                    string step = !now.Up ? "row" : now.Search < 31 ? "icon" : now.Search < 201 ? "small" : now.Search < 307 ? "shrinking" : "full";
                    if (step != last) real.Shoot($"order-{notes}-{wide}-{step}");
                    last = step;
                    // Under 735 or so the title bar itself is a few pixels short of the whole box.
                    if (!now.Up) { Assert.InRange(now.Search, wide >= 780 ? 308 : 240, 308); continue; }
                    Assert.True(ToDragBy(real) >= 119.5, at + $" only {ToDragBy(real)} is left to drag by.");
                    Assert.All(Tabs(real), tab => Assert.InRange(tab.Width, 99.5, 165.5));
                    // The box keeps its width while the tabs have 120, and no tab is crowded before the box is at 200.
                    if (now.Search > 201) Assert.True(now.Tab >= 119 && now.Shown == notes, at + " gave up the tabs' room before the search box's.");
                    if (now.Search is > 201 and < 307) Assert.Equal(120, now.Tab, 1.0);
                    Assert.True(now.Shown >= 2, at + " the tabs should have their own row.");
                }
                Assert.False(down[730].Up);
                Assert.True(down[960].Up);
                for (double wide = 740; wide <= 1700; wide += 30)
                {
                    await Wide(real, wide);
                    Assert.Equal(down[wide], Look());
                }
            }
            finally { await Open(real, 2, 1200); }
        });

        // 98SE's name in the title bar is shorter, so one tab still fitted there, beside a search box folded to its icon.
        [Theory]
        [InlineData(Services.Theme.Dark)]
        [InlineData(Services.Theme.Light)]
        [InlineData(Services.Theme.SE98)]
        public Task ANarrowWindowHasTheTabsInARowAndTheWholeSearchBox(Services.Theme theme) => RealWindow.Run(async real =>
        {
            var previous = Services.ThemeManager.Current;
            try
            {
                await Open(real, 2, 760);
                Services.ThemeManager.Apply(theme);
                await Wide(real, 761);
                await Wide(real, 760);
                real.Shoot($"narrow-{theme}");
                Assert.False(InTitleBar(real));
                Assert.Equal(2, Tabs(real).Count);
                Assert.InRange(Search(real), 240, 308);
            }
            finally
            {
                Services.ThemeManager.Apply(previous);
                await Open(real, 2, 1200);
            }
        });

        // The name, the search, the tabs and the window's buttons grow with the app like the page under them, and the bar ends
        // on a whole pixel with the page right under it.
        [Theory]
        [InlineData(Services.Theme.Dark, 1.25)]
        [InlineData(Services.Theme.Dark, 1.50)]
        [InlineData(Services.Theme.Light, 1.10)]
        [InlineData(Services.Theme.Light, 0.85)]
        [InlineData(Services.Theme.SE98, 1.25)]
        public Task TheWholeBarGrowsWithTheApp(Services.Theme theme, double scale) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            var previous = Services.ThemeManager.Current;
            string[] parts = ["LogoBar", "TitleNoteSearch", "SearchFilterBtn", "CloseBtn", "MinimizeBtn"];
            Size[] Sizes() => [.. parts.Select(name => In(real, real.Named<Control>(name)).Size)];
            async Task Grow(double to)
            {
                main.ApplyAppScale(to);
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
            }
            try
            {
                Services.ThemeManager.Apply(theme);
                await Open(real, 2, 2000);   // room for the whole search and both names at 150% too
                await Grow(1);
                var before = Sizes();
                double bar = In(real, TitleBar(real)).Height;
                Assert.True(InTitleBar(real));
                await Grow(scale);
                real.Shoot($"bar-{theme}-{scale * 100:0}");
                Rect now = In(real, TitleBar(real));
                Assert.Equal(bar * scale, now.Height, 0.6);
                Assert.Equal(Math.Round(now.Bottom), now.Bottom, 0.01);
                foreach (var (name, was, size) in parts.Zip(before, Sizes()))
                {
                    Assert.True(Math.Abs(was.Width * scale - size.Width) <= 1.6, $"{name} is {size.Width} wide, not {was.Width * scale}.");
                    Assert.True(Math.Abs(was.Height * scale - size.Height) <= 1.6, $"{name} is {size.Height} tall, not {was.Height * scale}.");
                }
                Assert.True(InTitleBar(real));
                Assert.All(Tabs(real), tab => Assert.True(tab.Top >= now.Top - 0.01, "A tab stands over the bar's top."));
                Assert.True(In(real, real.Named<Control>("CloseBtn")).Bottom <= now.Bottom + 0.01, "The close button runs over the page.");
                await Grow(1);
                Assert.Equal(before, Sizes());
                Assert.Equal(bar, In(real, TitleBar(real)).Height);
            }
            finally { main.ApplyAppScale(1.0); Services.ThemeManager.Apply(previous); }
        });

        // The open tab and the pane under it are one surface, with no line between them, at every app size. Off 100% a
        // border that ended partway down a pixel row let what lies under it show through as a faint line.
        [Theory]
        [InlineData(Services.Theme.SE98, 1.00)]
        [InlineData(Services.Theme.SE98, 1.10)]
        [InlineData(Services.Theme.SE98, 1.25)]
        public Task TheOpenTabRunsIntoThePaneWithNoLine(Services.Theme theme, double scale) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            var previous = Services.ThemeManager.Current;
            try
            {
                Services.ThemeManager.Apply(theme);
                await Open(real, 2, 1200);
                main.ApplyAppScale(scale);
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                var open = Faces(real).Single(f => ((NoteTab)f.DataContext!).NoteId == real.NoteId);
                // Both corners through the app scale's transform: Bounds alone is the unscaled size.
                var tab = new Rect(open.TranslatePoint(new Point(), real.Window)!.Value, open.TranslatePoint(new Point(open.Bounds.Width, open.Bounds.Height), real.Window)!.Value);
                real.Shoot($"open-tab-{theme}-{scale * 100:0}");
                using var picture = real.Picture();
                using var pixels = picture.Lock();
                (int R, int G, int B) At(int x, int y)
                {
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        return (p[2], p[1], p[0]);
                    }
                }
                // Down the middle of the tab, from inside it into the page: the tab's face runs on unbroken over the
                // two rows of page face under it (NoteTabs.RetroStrip.cs), before the page's gray rule.
                int middle = (int)(tab.Left + tab.Width / 2), bottom = (int)Math.Round(tab.Bottom);
                var pane = At(middle, bottom - 3);
                for (int y = bottom - 2; y <= bottom + 1; y++)
                {
                    var c = At(middle, y);
                    Assert.True(Math.Abs(c.R - pane.R) + Math.Abs(c.G - pane.G) + Math.Abs(c.B - pane.B) <= 12,
                        $"{theme} at {scale:P0}: row {y} under the open tab {tab} is {c}, the pane {pane}.");
                }
            }
            finally { main.ApplyAppScale(1.0); Services.ThemeManager.Apply(previous); }
        });

        [Fact]
        public Task TheSearchBoxKeepsItsWidthWhileItIsInUse() => RealWindow.Run(async real =>
        {
            try
            {
                void Empty() { real.Press(Key.A, RawInputModifiers.Control); real.Press(Key.Back); }
                // Two notes leave the box its whole width at 1700.
                await Open(real, 2, 1700);
                real.Press(Key.F3);
                real.Type("wire");
                double was = Search(real);
                Assert.Equal(308, was, 0.6);
                await Wide(real, 1000);
                Assert.Equal(was, Search(real), 0.6);
                // Emptied, but still the place the next letter goes.
                Empty();
                await Wide(real, 990);
                Assert.Equal(was, Search(real), 0.6);
                real.Click(real.Surface);
                await Open(real, 12, 1000);
                Assert.Equal(30, Search(real), 0.6);
                Assert.True(InTitleBar(real));

                // The icon opens it again, and it folds once it is left empty.
                real.Press(Key.F3);
                await Wide(real, 1000);
                Assert.Equal(200, Search(real), 0.6);
                real.Shoot("search-opened-1000");
                real.Type("wire");
                real.Click(real.Surface);
                await Wide(real, 1001);
                Assert.Equal(200, Search(real), 0.6);
                real.Click(real.Named<TextBox>("SearchBox"));
                Empty();
                real.Click(real.Surface);
                await Wide(real, 1000);
                Assert.Equal(30, Search(real), 0.6);
            }
            finally { await Open(real, 2, 1200); }
        });

        [Fact]
        public Task ASearchBoxFoldedByHandStaysFolded() => RealWindow.Run(async real =>
        {
            void Fold() => real.Press(Key.F3, RawInputModifiers.Alt);
            await Open(real, 2, 1700);
            Assert.Equal(308, Search(real), 0.6);
            Fold();
            try
            {
                foreach (double wide in new[] { 1700, 900, 1700 })
                {
                    await Wide(real, wide);
                    Assert.Equal(30, Search(real), 0.6);
                }
            }
            finally { Fold(); real.Click(real.Surface); await Open(real, 2, 1200); }
        });

        [Fact]
        public Task TheStripDropsToItsOwnRowOnceTwoTabsNoLongerFit() => RealWindow.Run(async real =>
        {
            try
            {
                await Open(real, 12, 1200);
                double wide = 1200;
                while (InTitleBar(real) && wide > 600) await Wide(real, wide -= 10);
                while (!InTitleBar(real) && wide < 1200) await Wide(real, ++wide);
                // The last width in the title bar: two tabs at 120, a curve at each end and two buttons, and the room to drag.
                Assert.Equal(308,Strip(real).Bounds.Width, 1.0);
                Assert.Equal(30, Search(real), 0.6);
                Assert.Equal(120, ToDragBy(real), 1.0);
                Assert.Equal(2, Tabs(real).Count);
                Assert.True(OpenNoteHasATab(real));
                real.Shoot($"tabs-12-last-{wide}");
                await Wide(real, wide - 1);
                Assert.False(InTitleBar(real));
                Assert.True(OpenNoteHasATab(real));
                Assert.Equal(308, Search(real), 0.6);
                real.Shoot($"tabs-12-row-{wide - 1}");
            }
            finally { await Open(real, 2, 1200); }
        });

        [Fact]
        public Task AppSettingsHasNoSecondTitleBarTabsSwitch() => RealWindow.Run(async real =>
        {
            // The key comes back only once the dialog closes, so what looks at the dialog starts before it.
            var looked = Look();
            real.Press(Key.OemComma, RawInputModifiers.Control);
            await looked;

            // A failed look still closes the dialog, or the modal call never returns and the run hangs with no message.
            async Task Look()
            {
                try { await Looking(); }
                finally
                {
                    foreach (var open in RealWindow.Windows.OfType<KillerNotes.Controls.AppSettingsDialog>().Where(w => w.IsVisible).ToList()) open.Close();
                }
            }

            async Task Looking()
            {
                await Task.Delay(200);
                await real.Until(() => RealWindow.Shown<CheckBox>().Any(b => b.Name == "TabbedViewBox"), "App Settings");
                var boxes = RealWindow.Shown<CheckBox>().ToList();
                var dialog = (Avalonia.Controls.Window)TopLevel.GetTopLevel(boxes[0])!;
                RealWindow.Shoot("settings", dialog);
                Assert.DoesNotContain(boxes, b => b.Name == "TitleTabsBox");
                // The next box follows Open notes in tabs at the same step as the box above it.
                double Top(string name) => boxes.Single(b => b.Name == name).TranslatePoint(new Point(), dialog)!.Value.Y;
                Assert.Equal(Top("TabbedViewBox") - Top("DetectMarkdownBox"), Top("NewNoteInBodyBox") - Top("TabbedViewBox"), 1.0);
                dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            }
        });

        [Fact]
        public Task TheWindowCardKeepsTheTabsInTheirOwnRow() => RealWindow.Run(async real =>
        {
            async Task Toggle()
            {
                real.Click(TitleBar(real), new Point(real.Window.Width / 2, 10), MouseButton.Right);
                await real.Choose("Tabs in title bar");
                await Wide(real, 1700);
            }
            try
            {
                // With a single note open, when there is no strip to click on.
                await Open(real, 1, 1700);
                await Toggle();
                Assert.Equal("0", App.GetSetting("TabsInTitleBar"));
                Assert.False(Strip(real).IsVisible);
                await Open(real, 2, 1700);
                Assert.True(Strip(real).IsVisible);
                Assert.False(InTitleBar(real));
                real.Shoot("tabs-2-off");
                await Open(real, 1, 1700);
                Assert.False(Strip(real).IsVisible);
                await Toggle();
                Assert.Equal("1", App.GetSetting("TabsInTitleBar"));
                await Open(real, 2, 1700);
                Assert.True(InTitleBar(real));
            }
            finally { real.Window.Width = 1200; }
        });
    }
}
