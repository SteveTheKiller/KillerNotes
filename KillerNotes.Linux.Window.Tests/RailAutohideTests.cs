using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Autohide rail: a folded sidebar's icons leave the window, and come back over the note at that edge.</summary>
    public sealed class RailAutohideTests
    {
        [Theory]
        [InlineData(false, "EnUS", 1.0)]
        [InlineData(true, "EnUS", 1.0)]
        [InlineData(false, "EnUS", 1.25)]
        [InlineData(true, "EnUS", 1.1)]
        [InlineData(false, "Ar", 1.0)]
        public Task AFoldedRailLeavesAndComesBackWithoutMovingThePage(bool right, string language, double app) => Sidebar(async (real, main) =>
        {
            void Speak(Locale spoken) { LocaleManager.Apply(spoken); Do(main, "LanguageChanged"); }
            var was = LocaleManager.Current;
            try
            {
                Speak(Enum.Parse<Locale>(language));
                Do(main, "SelectSidebarSide", right);
                main.ApplyAppScale(app);
                await Wait(real, 200);
                bool onRight = right != (language == "Ar");
                Rect open = Page(real);

                Do(main, "ToggleSidebar"); await Wait(real, 500);
                Rect rail = Rail(real);
                Assert.True(Shown(real), "the rail left at once");
                Assert.Equal(32 * app, rail.Width, 1);
                await Wait(real, 1200);
                Assert.False(Shown(real), "the rail is still there");

                // The page has the rail's room, and as much air beside this edge as beside the other one.
                Rect folded = Page(real);
                double wide = real.Window.Bounds.Width;
                Assert.Equal(wide - folded.Right, folded.Left, 1);
                Assert.True(folded.Left < 8 * app);

                Point edge = new(onRight ? wide - 2 : 2, rail.Center.Y);
                real.Window.MouseMove(new(wide / 2, rail.Center.Y));
                real.Window.MouseMove(edge); await Wait(real, 900);
                Assert.True(Shown(real), "resting at the edge didn't bring the rail");
                real.Shoot($"rail-{(right ? "right" : "left")}-{language}-{app * 100:0}");
                Rect back = Rail(real);
                Assert.Equal((rail.X, rail.Y, rail.Width, rail.Height), (back.X, back.Y, back.Width, back.Height));
                Assert.Equal(folded, Page(real));

                real.Window.MouseMove(new(wide / 2, rail.Center.Y)); await Wait(real, 1200);
                Assert.False(Shown(real), "the rail stayed after the mouse left");

                Do(main, "ToggleSidebar"); await Wait(real, 600);
                Assert.True(Shown(real));
                Assert.Equal(open, Page(real));
            }
            finally { Speak(was); }
        }, autohide: true);

        [Fact]
        public Task TheCardTurnsItOnAndOffAndAnotherSideKeepsIt() => Sidebar(async (real, main) =>
        {
            Do(main, "ToggleSidebar"); await Wait(real, 1500);
            Assert.True(Shown(real), "it is off until somebody turns it on");
            Rect usual = Page(real);

            await Pick(real, "Autohide rail");
            Assert.Equal("1", App.GetSetting("SidebarRailAutohide"));
            await Leave(real);
            Assert.False(Shown(real));
            Rect folded = Page(real);
            Assert.True(folded.Left < usual.Left);

            Do(main, "SelectSidebarSide", true); await Leave(real);
            Assert.False(Shown(real));
            Assert.Equal(folded, Page(real));
            Do(main, "SelectSidebarSide", false); await Leave(real);

            // A new app size or language lays the sidebar out again.
            main.ApplyAppScale(1.2); await Wait(real, 200);
            Assert.False(Shown(real));
            main.ApplyAppScale(1.0); await Wait(real, 200);
            Do(main, "LanguageChanged"); await Wait(real, 200);
            Assert.False(Shown(real));
            Assert.Equal(folded, Page(real));

            // 98SE has no room between the page and the window's frame, and the other themes get theirs back.
            double Room() => Page(real).Left - Place(real, real.Named<Border>("SidebarChrome")).Left;
            Assert.True(Room() > 3);
            var theme = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.SE98); await Wait(real, 300);
                Assert.Equal(0, Room(), 1);
            }
            finally { ThemeManager.Apply(theme); }
            await Wait(real, 300);
            Assert.Equal(folded, Page(real));

            real.Window.MouseMove(new(2, 400)); await Wait(real, 900);
            Assert.True(Shown(real));
            await Pick(real, "Autohide rail");
            Assert.Equal("0", App.GetSetting("SidebarRailAutohide"));
            await Leave(real);
            Assert.True(Shown(real));
            Assert.Equal(usual, Page(real));
        }, autohide: false);

        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        public Task TheFreePartOfTheRailOpensAndClosesTheSidebar(double app) => Sidebar(async (real, main) =>
        {
            main.ApplyAppScale(app); await Wait(real, 200);
            async Task Press(Control near, double below, string? shot = null)
            {
                Point at = new(Rail(real).Center.X, Place(real, near).Top + below * app);
                real.Window.MouseMove(at); await Wait(real, 150);
                if (shot != null) real.Shoot($"railbtn-{shot}-{app * 100:0}-hover");
                real.Window.MouseDown(at, MouseButton.Left); await Wait(real, 100);
                if (shot != null) real.Shoot($"railbtn-{shot}-{app * 100:0}-pressed");
                real.Window.MouseUp(at, MouseButton.Left); await Wait(real, 600);
            }
            // Where the icons need more room than there is, they leave the chevron no free part.
            Control chevron = real.Named<Button>("SidebarToggleBtn"), icons = real.Named<Grid>("RailIcons");
            if (Place(real, icons).Top - Place(real, chevron).Bottom < 30 * app) { Assert.True(app > 1); return; }
            await Press(chevron, 34, "Dark");
            Assert.Equal("1", App.GetSetting("SidebarCollapsed"));
            await Press(icons, -4);
            Assert.Equal("1", App.GetSetting("SidebarCollapsed"));   // right above the first icon
            await Press(chevron, 14);
            Assert.Equal("0", App.GetSetting("SidebarCollapsed"));   // the chevron itself, once
        }, autohide: false);

        /// <summary>The rail was 24 wide until 2.0.2 and is 32 now, and the width that is saved has it in it.</summary>
        [Theory]
        [InlineData("350", "", 358)]
        [InlineData("350", "340.5", 340.5)]   // one that was set since then
        [InlineData("230", "", 238)]
        [InlineData("480", "", 488)]
        [InlineData("", "", 308)]
        public Task TheListKeepsTheWidthItHadBeforeTheRailGrew(string before, string now, double width) => RealWindow.Run(_ =>
        {
            var (old, own) = (App.GetSetting("SidebarWidth"), App.GetSetting("SidebarFullWidth"));
            try
            {
                App.SetSetting("SidebarWidth", before);
                App.SetSetting("SidebarFullWidth", now);
                Assert.Equal(width, typeof(MainWindow).GetMethod("SavedSidebarWidth", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, null));
            }
            finally
            {
                App.SetSetting("SidebarWidth", old ?? "");
                App.SetSetting("SidebarFullWidth", own ?? "");
            }
        });

        [Theory]
        [InlineData(false, 1.0)]
        [InlineData(true, 1.25)]
        public Task AnotherRailSizeLeavesTheListItsWidth(bool right, double app) => Sidebar(async (real, main) =>
        {
            Do(main, "SelectSidebarSide", right);
            main.ApplyAppScale(app); await Wait(real, 200);
            double List() => Place(real, real.Named<Grid>("SidebarHost")).Width - Rail(real).Width;
            double list = List();
            string? saved = App.GetSetting("SidebarFullWidth");
            foreach (var (size, rail, button) in new[] { (RailSize.Small, 28, 24), (RailSize.Large, 40, 36), (RailSize.Medium, 32, 28) })
            {
                RailSizes.Choose(size); await Wait(real, 300);
                Assert.Equal(rail * app, Rail(real).Width, 1);
                // Where they need more room than there is below the arrow, all the icons get smaller (FitRail).
                double part = Place(real, real.Named<Button>("SettingsButton")).Width / (button * app);
                Assert.True(Math.Abs(part - 1) < 0.01 || app > 1 && size == RailSize.Large && part is > 0.7 and < 1, $"{size} at {app}: {part}");
                Assert.All(real.Named<StackPanel>("RailStack").GetVisualDescendants().OfType<KillerFamily.Controls.DrawnIconHolder>(), icon => Assert.Equal(button - 8, icon.Size));
                Assert.Equal(list, List(), 1);
                Assert.True(Place(real, real.Named<Grid>("RailIcons")).Top >= Place(real, real.Named<Button>("SidebarToggleBtn")).Bottom);
                Assert.Equal(size.ToString(), App.GetSetting("RailSize"));
                real.Shoot($"railsize-{size}-{app * 100:0}");
            }
            Assert.Equal(saved, App.GetSetting("SidebarFullWidth"));

            // A drag with the large rail saves the width without what that rail takes more.
            RailSizes.Choose(RailSize.Large); await Wait(real, 200);
            var grip = real.Named<Control>("SidebarResizeGrip");
            Point from = grip.TranslatePoint(new Point(3, 200), real.Window)!.Value, to = from + new Vector(right ? -40 : 40, 0);
            real.Window.MouseMove(from); real.Window.MouseDown(from, MouseButton.Left); real.Window.MouseMove(to); real.Window.MouseUp(to, MouseButton.Left);
            await Wait(real, 200);
            double dragged = List();
            Assert.Equal(list + 40, dragged, 2);
            RailSizes.Choose(RailSize.Medium); await Wait(real, 200);
            Assert.Equal(dragged, List(), 1);
        }, autohide: false);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ARailThatIsOutTakesTheNewSizeAndStillLeaves(bool right) => Sidebar(async (real, main) =>
        {
            Do(main, "SelectSidebarSide", right);
            Do(main, "ToggleSidebar"); await Leave(real); await Wait(real, 400);
            Rect page = Page(real);
            double wide = real.Window.Bounds.Width;
            real.Window.MouseMove(new(right ? wide - 2 : 2, 400)); await Wait(real, 900);
            Assert.True(Shown(real));
            RailSizes.Choose(RailSize.Large); await Wait(real, 400);
            Assert.Equal(40, Rail(real).Width, 1);
            Assert.Equal(page, Page(real));
            await Leave(real);
            Assert.False(Shown(real));
        }, autohide: true);

        /// <summary>Alt+Shift+Plus, Minus and 0, also while somebody writes, and nothing is written.</summary>
        [Fact]
        public Task TheKeysChooseTheRailsSize() => Sidebar(async (real, main) =>
        {
            real.WriteNote("Rail");
            string note = real.Note;
            foreach (var (key, physical, size) in new[]
            {
                (Key.OemPlus, PhysicalKey.Equal, RailSize.Large), (Key.OemPlus, PhysicalKey.Equal, RailSize.Large), (Key.OemMinus, PhysicalKey.Minus, RailSize.Medium),
                (Key.OemMinus, PhysicalKey.Minus, RailSize.Small), (Key.D0, PhysicalKey.Digit0, RailSize.Medium), (Key.Add, PhysicalKey.NumPadAdd, RailSize.Large),
                (Key.Insert, PhysicalKey.NumPad0, RailSize.Medium), (Key.Subtract, PhysicalKey.NumPadSubtract, RailSize.Small), (Key.NumPad0, PhysicalKey.NumPad0, RailSize.Medium),
            })
            {
                real.Window.KeyPress(key, RawInputModifiers.Alt | RawInputModifiers.Shift, physical, null);
                real.Window.KeyRelease(key, RawInputModifiers.Alt | RawInputModifiers.Shift, physical, null);
                await Wait(real, 50);
                Assert.Equal((key, size), (key, RailSizes.Current));
            }
            Assert.Equal(note, real.Note);
            Assert.Contains("\"" + RailSizes.Keys + "\", \"Str_KS_RailSize\"", File.ReadAllText(Path.Combine(Sources(), "Shell", "ShortcutsTable.cs")));
        }, autohide: false);

        private static string Sources()
        {
            for (var at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent)
                if (File.Exists(Path.Combine(at.FullName, "KillerNotes.csproj"))) return at.FullName;
            throw new DirectoryNotFoundException();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ALanguageChangeWhileFoldedKeepsTheSidebarsWidth(bool autohide) => Sidebar(async (real, main) =>
        {
            Rect open = Page(real);
            Do(main, "ToggleSidebar"); await Wait(real, 500);
            Do(main, "LanguageChanged"); await Wait(real, 200);
            Do(main, "ToggleSidebar"); await Wait(real, 600);
            Assert.Equal(open, Page(real));
        }, autohide);

        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        [InlineData("SE98")]
        [InlineData("TrashPolka")]
        public Task TheRailOverThePageInATheme(string name) => Sidebar(async (real, main) =>
        {
            var theme = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Enum.Parse<Theme>(name));
                Do(main, "ToggleSidebar"); await Wait(real, 500);
                await Leave(real);
                real.Shoot($"rail-{name}-away");
                Rect folded = Page(real);
                real.Window.MouseMove(new(2, 400)); await Wait(real, 900);
                Assert.True(Shown(real));
                Assert.Equal(folded, Page(real));
                real.Shoot($"rail-{name}-out");
                Do(main, "OpenThemeMenu"); await Wait(real, 500);
                real.Window.MouseMove(new(600, 400)); await Wait(real, 900);
                Assert.True(Shown(real), "the rail left under its open menu");
                Do(main, "OpenThemeMenu"); await Wait(real, 300);
            }
            finally { ThemeManager.Apply(theme); }
        }, autohide: true);

        /// <summary>The window with its sidebar open on the left, and everything back afterwards.</summary>
        private static Task Sidebar(Func<RealWindow, MainWindow, Task> test, bool autohide) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            App.SetSetting("SidebarRailAutohide", autohide ? "1" : "0");
            real.Window.MouseMove(new(600, 400));
            await Wait(real, 100);
            try { await test(real, main); }
            finally
            {
                App.SetSetting("SidebarRailAutohide", "0");
                RailSizes.Choose(RailSize.Medium);
                if (App.GetSetting("SidebarCollapsed") == "1") Do(main, "ToggleSidebar");
                await Wait(real, 400);
                Do(main, "SelectSidebarSide", false);
                main.ApplyAppScale(1.0);
                real.Window.MouseMove(new(600, 400));
                await Wait(real, 100);
            }
        });

        private static async Task Leave(RealWindow real)
        {
            real.Window.MouseMove(new(real.Window.Bounds.Width / 2, 400));
            await Wait(real, 1300);
        }

        private static async Task Wait(RealWindow real, int ms)
        {
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.ElapsedMilliseconds < ms;) { real.Settle(); await Task.Delay(15); }
            real.Settle();
        }

        /// <summary>Right-clicks the rail between its buttons and picks a tile of its card.</summary>
        private static async Task Pick(RealWindow real, string tile)
        {
            var host = real.Named<Grid>("SidebarRail");
            real.Click(host, new Point(12, 60), MouseButton.Right);
            Button? found = null;
            await real.Until(() => (found = RealWindow.Shown<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == tile)) != null, tile);
            Assert.Equal(["Left", "Right", "Autohide rail"], RealWindow.Shown<Button>().Select(b => AutomationProperties.GetName(b)).Where(n => n is "Left" or "Right" or "Autohide rail"));
            await Wait(real, 300);
            RealWindow.Shoot($"rail-card-{App.GetSetting("SidebarRailAutohide")}", TopLevel.GetTopLevel(found!)!);
            real.Click(found!);
            await Wait(real, 200);
        }

        private static Rect Place(RealWindow real, Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(real.Window)!.Value);
        private static Rect Page(RealWindow real) => Place(real, real.Named<Border>("ContentPane"));
        private static Rect Rail(RealWindow real) => Place(real, real.Named<Grid>("SidebarRail"));
        private static bool Shown(RealWindow real) => real.Named<StackPanel>("RailStack").GetSelfAndVisualAncestors().All(v => v.IsVisible && v.Opacity > 0);

        private static void Do(MainWindow main, string method, params object[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, with);
    }
}
