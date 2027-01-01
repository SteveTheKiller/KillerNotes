using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The accents in the theme menu, the flags in the language menu and everything that picks a color.</summary>
    public sealed class ColorTests : WithDatabase
    {
        private const double Width = 360, Height = 720;   // the smallest phone this is tried on

        private void Start(string theme = "Black", string language = "EnUS")
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        private static string[] AccentNames(Phone phone) => [.. Palette.Accents.Select(a => a == phone.App.Kit.P.Accent ? phone.App.Kit.Chosen(phone.App.Kit.W["Swatch_" + a]) : phone.App.Kit.W["Swatch_" + a])];

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("Dark", "De")]
        [InlineData("98SE", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        [InlineData("Light", "HeIL")]
        public async Task TheAccentsAreTallPillsThatShareTheHeightOfTheMenu(string theme, string language)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture($"60-{theme}-pills");
                var pills = AccentNames(phone).Select(phone.Find).ToList();
                Assert.All(pills, p => Assert.True(p.Bounds.Width >= 40 && p.Bounds.Height >= 60, p.Bounds.ToString()));
                Assert.All(pills, p => Assert.InRange(phone.Middle(p).Y, 24, Height - 24));
                string purple = phone.App.Kit.W["Swatch_Purple"];
                if (phone.App.Kit.P.Accent != "Purple") phone.Tap(purple);
                Assert.Equal((theme, "Purple"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Assert.Equal(phone.App.Kit.W["Db_FlagActive"], AutomationProperties.GetItemStatus(phone.Find(phone.App.Kit.Chosen(purple))));
            }, Width, Height);
        }

        // 485 is the width of a Pixel 8a with its text a step smaller. Decay takes no accent.
        [Theory]
        [InlineData("Dark", "EnUS", 485, 1078)]
        [InlineData("Decay", "EnUS", 485, 1078)]
        [InlineData("Bruised", "EnUS", 485, 1078)]
        [InlineData("98SE", "EnUS", 485, 1078)]
        [InlineData("TrashPolka", "EnUS", 485, 1078)]
        [InlineData("Light", "HeIL", 485, 1078)]
        [InlineData("Dark", "De", 360, 720)]
        [InlineData("Dark", "EnUS", 720, 360)]
        public async Task TheThemeMenuIsAsWideAsEveryOtherCard(string theme, string language, double width, double height)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture($"60-{theme}-{language}-{width}-menu");
                var w = phone.App.Kit.W;
                var card = phone.App.GetVisualDescendants().OfType<Dialog>().Single().Card;
                Assert.Equal(width / 2, phone.Middle(card).X, 1.0);
                Assert.Equal(Math.Min(420, width - 36), card.Bounds.Width, 1.0);

                var names = Palette.Themes.Select(t => w["Theme_" + (t == "98SE" ? "SE98" : t)]).ToHashSet();
                var texts = phone.App.GetVisualDescendants().OfType<TextBlock>().ToList();
                var rows = texts.Where(t => t.Text != null && names.Contains(t.Text)).ToList();
                Assert.Equal(names.Count, rows.Count);
                Assert.All(rows, t => Assert.Single(t.TextLayout.TextLines));
            }, width, height);
        }

        // The order of the Windows app's menu (Shell/ThemeFlyout.cs). The accents are only there while one of the
        // eight themes that take them is in use.
        [Fact]
        public async Task TheThemesAreInTheirOrderAndOnlyThoseWithAccentsShowThem()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                string[] order = ["Dark", "Light", "Black", "98SE", "Trash Polka", "Exposure", "Bruised", "Mourning", "Sepulchre", "Ectoplasm", "Decay", "Malaise", "Delirium"];
                foreach (string theme in order)
                {
                    phone.App.CloseAll();
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    var names = phone.App.GetVisualDescendants().OfType<Button>().Select(b => (AutomationProperties.GetName(b) ?? "").Split(',')[0]).ToList();
                    Assert.Equal(order, names.Where(order.Contains));
                    if (!phone.App.Kit.P.Theme.Equals(theme.Replace(" ", ""), StringComparison.Ordinal)) phone.Tap(theme);
                    phone.App.CloseAll();
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    int accents = phone.App.GetVisualDescendants().OfType<Button>().Count(b => AccentNames(phone).Contains(AutomationProperties.GetName(b)));
                    Assert.Equal((theme, Array.IndexOf(order, theme) < 7 || theme == "Sepulchre" ? 8 : 0), (theme, accents));
                    if (theme is "Trash Polka" or "Decay") phone.Picture("60-order-" + theme.Replace(" ", ""));
                }
            }, Width, Height);
        }

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("98SE", "De")]
        [InlineData("Light", "HeIL")]
        public async Task EveryLanguageHasItsFlagAtTheEndOfItsRow(string theme, string language)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Sheets.Language(phone.App);
                phone.Picture($"61-{theme}-flags");
                var flags = phone.App.GetVisualDescendants().OfType<Control>().Where(c => c.GetType().Name == "Flag").ToList();
                Assert.Equal(Words.Languages.Length, flags.Count);
                double middle = Width / 2;
                Assert.All(flags, f => Assert.True(phone.App.Kit.W.IsRightToLeft ? phone.Middle(f).X < middle : phone.Middle(f).X > middle));
                // Each is a picture of its own with more than one color.
                phone.App.GetVisualDescendants().OfType<ScrollViewer>().Last().ScrollToEnd();
                phone.Picture($"61-{theme}-flags-end");
                foreach (var flag in flags.TakeLast(8))
                {
                    var at = phone.Middle(flag);
                    Assert.True(phone.ColorsIn(new PixelRect((int)at.X - 10, (int)at.Y - 10, 20, 20)) > 1);
                }
            }, Width, Height);
        }

        // ---- The fade where something scrolls ----

        [Theory]
        [InlineData("Dark", 1)]
        [InlineData("98SE", 0)]
        public async Task WhatGoesOnFadesWhereItDoes(string theme, double full)
        {
            Start(theme);
            await Phone.Run(Folder, phone =>
            {
                void Check(Action show, string name)
                {
                    show();
                    phone.Settle();
                    var scroll = phone.App.Front!.GetVisualDescendants().OfType<Scroller>().First();
                    Assert.Equal((0, full), (scroll.FadeAbove, scroll.FadeBelow));
                    phone.Picture($"66-{theme}-{name}");
                    scroll.Offset = new(0, (scroll.Extent.Height - scroll.Viewport.Height) / 2);
                    phone.Settle();
                    Assert.Equal((full, full), (scroll.FadeAbove, scroll.FadeBelow));
                    phone.Picture($"66-{theme}-{name}-middle");
                    scroll.ScrollToEnd();
                    phone.Settle();
                    Assert.Equal((full, 0), (scroll.FadeAbove, scroll.FadeBelow));
                    phone.App.Back();
                    phone.Settle();
                }
                Check(() => Sheets.Language(phone.App), "language");
                Check(() => phone.App.Show(new SettingsPage(phone.App)), "settings");
            }, Width, 480);
        }

        // ---- Tools that fade where a row of them goes on ----

        [Theory]
        [InlineData("98SE", "EnUS")]
        [InlineData("98SE", "HeIL")]
        [InlineData("Black", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        public async Task TheToolbarFadesTowardsTheSideThatHasMore(string theme, string language)
        {
            Start(theme, language);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["FilmGrain"] = "0" };
            await Phone.Run(Folder, phone =>
            {
                var app = phone.App;
                app.Note.Surface!.Focus();
                app.PlaceKeyboard(true, new(0, 440, Width, 280));
                phone.Settle();
                var bar = app.Note.Bar!;
                var row = bar.GetVisualDescendants().OfType<ScrollViewer>().First();
                double top = bar.TranslatePoint(default, phone.Window)!.Value.Y;
                // The very edge, on the side where the row starts or where it ends. One color is the bare bar.
                int Edge(bool atEnd) => phone.ColorsIn(new PixelRect(atEnd != app.Kit.W.IsRightToLeft ? (int)Width - 3 : 0, (int)top + 4, 3, 40));
                double end = row.Extent.Width - row.Viewport.Width;
                Assert.True(end > 100, "there is nothing to scroll to");

                phone.Picture($"69-{theme}-{language}-start");
                if (theme == "98SE")
                    for (double x = 0; x <= end; x += 5)
                    {
                        row.Offset = new(x, 0);
                        if (x < end - 60) Assert.Equal((x, 1), (x, Edge(atEnd: true)));
                        if (x > 60) Assert.Equal((x, 1), (x, Edge(atEnd: false)));
                    }
                row.Offset = new(end / 2, 0);
                phone.Picture($"69-{theme}-{language}-middle");
                row.Offset = new(end, 0);
                phone.Picture($"69-{theme}-{language}-end");
            }, Width, Height);
        }

        [Fact]
        public async Task ARowOfToolsThatFitsDoesNotFade()
        {
            Start("98SE");
            await Phone.Run(Folder, phone =>
            {
                var bar = phone.App.Note.Bar!;
                phone.App.Note.Surface!.Focus();
                phone.App.PlaceKeyboard(true, new(0, 500, 1280, 300));
                phone.Settle();
                Assert.Null(bar.GetVisualDescendants().OfType<ScrollViewer>().First().OpacityMask);
                Assert.Null(bar.OpacityMask);
            }, 1280, 800);
        }

        // ---- The film grain ----

        [Theory]
        [InlineData("Dark", "EnUS", true)]
        [InlineData("Delirium", "De", true)]   // no accents, and so no pills beside the themes
        [InlineData("98SE", "EnUS", false)]
        [InlineData("Light", "HeIL", true)]
        public async Task TheFilmGrainIsOnTheGroundsAndCanBeTurnedOff(string theme, string language, bool has)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                var app = phone.App;
                var w = app.Kit.W;
                // A line one pixel wide where there is nothing else. On a plain ground it has one color, and on one that
                // changes from top to bottom as many as without the grain.
                int Line(Control ground, double x, double y, int tall)
                {
                    var at = ground.TranslatePoint(new(ground.Bounds.Width * x, ground.Bounds.Height * y), phone.Window)!.Value;
                    return phone.ColorsIn(new PixelRect((int)at.X, (int)at.Y, 1, tall));
                }
                var all = new Dictionary<string, int>();
                void Look()
                {
                    app.CloseAll();
                    app.ClosePanel(atOnce: true);
                    phone.Settle();
                    all["note"] = Line(app, 0.5, 0.6, 60);
                    app.OpenPanel();
                    phone.Settle();
                    all["panel"] = Line(app.Side, 0.4, 0.6, 60);
                    app.ClosePanel(atOnce: true);
                    Sheets.Note(app, Rack());
                    phone.Settle();
                    all["card"] = Line(((Dialog)app.Front!).Card, 0.02, 0.3, 60);
                    app.CloseAll();
                    app.Show(new SettingsPage(app));
                    phone.Settle();
                    all["page"] = Line(app.Front!, 0.02, 0.4, 60);
                    app.CloseAll();
                }
                Look();
                var with = new Dictionary<string, int>(all);
                phone.Picture($"67-{theme}-note");
                app.OpenPanel();
                phone.Picture($"67-{theme}-panel");
                app.ClosePanel(atOnce: true);

                Dialogs.Theme(app);
                phone.Picture($"67-{theme}-menu");
                Assert.InRange(phone.Middle(phone.Find(w["Theme_FilmGrain"])).Y, Height / 2, Height - 24);
                phone.Tap(w["Theme_FilmGrain"]);
                Assert.Equal("0", app.Settings["FilmGrain"]);   // as the Windows app writes it
                phone.Picture($"67-{theme}-menu-off");
                Look();
                phone.Picture($"67-{theme}-off");
                foreach (var (ground, colors) in with)
                    if (has) Assert.True(colors > all[ground] + 10, $"{ground} has {colors} colors, and {all[ground]} without the grain");
                    else Assert.Equal(all[ground], colors);
                Assert.Equal(1, all["note"]);
                Assert.Equal(1, all["card"]);

                // It stays off in another theme, and comes back.
                Dialogs.Theme(app);
                phone.Settle();
                phone.Tap(w["Theme_Ectoplasm"]);
                Look();
                Assert.Equal(1, all["note"]);
                Dialogs.Theme(app);
                phone.Settle();
                phone.Tap(w["Theme_FilmGrain"]);
                Look();
                Assert.True(all["note"] > 10);
            }, Width, Height);
        }

        [Fact]
        public async Task TheFilmGrainStaysAsItWasLeftAfterARestart()
        {
            Start("Dark");
            foreach (bool on in new[] { false, true })
            {
                await Phone.Run(Folder, phone =>
                {
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    phone.Tap("Film Grain");
                }, Width, Height);
                Grain.IsOn = !on;   // what the last run of the app knew is gone, and only the settings are left
                await Phone.Run(Folder, phone =>
                {
                    var at = phone.App.TranslatePoint(new(Width * 0.5, Height * 0.6), phone.Window)!.Value;
                    Assert.Equal(on, phone.ColorsIn(new PixelRect((int)at.X, (int)at.Y, 1, 60)) > 10);
                }, Width, Height);
            }
        }

        // What stands over the note or beside it covers the ground, and so has the grain itself.
        [Fact]
        public async Task EveryBarHasTheFilmGrainToo()
        {
            Start("Dark");
            await Phone.Run(Folder, phone =>
            {
                var app = phone.App;
                void Check(Control bar, string name)
                {
                    phone.Picture("68-" + name);
                    var grain = bar.GetVisualDescendants().OfType<Grain>().First();
                    Assert.Equal(bar.Bounds.Size.Deflate(((Border)bar).BorderThickness), grain.Bounds.Size);
                    Assert.Same(grain, bar.GetVisualChildren().First());   // under everything that is read
                }
                app.Note.Surface!.Focus();
                app.PlaceKeyboard(true, new(0, 440, Width, 280));
                phone.Settle();
                Check(app.Note.Bar!, "format");
                app.PlaceKeyboard(false, default);
                app.Note.OpenFind();
                phone.Settle();
                Check(app.Note.Find!, "find");
                app.Note.CloseExtras();
                app.Note.ToggleCalculator();
                phone.Settle();
                Check(app.Note.GetVisualDescendants().OfType<Calculator>().Single(), "calculator");
                app.Note.CloseCalculator();
                app.Toast("Saved");
                phone.Settle();
                Check(app.GetVisualDescendants().OfType<Border>().Single(b => AutomationProperties.GetName(b) == "Saved"), "toast");
            }, Width, Height);
        }

        [Fact]
        public async Task TheFilmGrainFitsThePhoneHeldSideways()
        {
            Start("Black");
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture("67-Black-sideways");
                Assert.InRange(phone.Middle(phone.Find("Film Grain")).Y, Width / 2, Width - 24);
                phone.App.Back();
                phone.Picture("67-Black-sideways-note");
            }, Height, Width);
        }

        // The ink of Trash Polka is drawn on another thread, and the grain lies over it.
        [Fact]
        public async Task TrashPolkaHasItsPicturesAndTheFilmGrain()
        {
            Start("TrashPolka");
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => phone.App.Background is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });
                phone.Picture("67-TrashPolka-note");
                // One behind the note. Two would make it stronger than on the panel.
                Assert.Single(phone.App.GetVisualDescendants().OfType<Grain>(), g => !g.GetVisualAncestors().Any(a => a is Surface));
                phone.App.OpenPanel();
                phone.Picture("67-TrashPolka-panel");
                phone.App.ClosePanel(atOnce: true);
                Dialogs.Theme(phone.App);
                phone.Picture("67-TrashPolka-menu");
            }, Width, Height);
        }

        [Fact]
        public async Task ExposureHasItsFilmAndStandsAfterTrashPolkaInTheList()
        {
            Assert.Equal(Array.IndexOf(Palette.Themes, "TrashPolka") + 1, Array.IndexOf(Palette.Themes, "Exposure"));
            // Rust is built in, and every other accent colors the page too, each in its own way.
            Assert.True(Palette.HasAccents("Exposure"));
            Assert.Equal("Orange", new Palette("Exposure", "None").Accent);
            Assert.Equal(8, new[] { "Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Magenta" }
                .Select(accent => new Palette("Exposure", accent).Color("ContentPaneBrush")).Distinct().Count());
            // Its own sand behind a name without a color, as on Windows, and not the gray worked out for the other themes.
            Assert.Equal(new Palette("Exposure", "Green").Color("SecondaryGrayBrush"), new Palette("Exposure", "Green").PlainStroke);
            Start("Exposure");
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => phone.App.Background is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });
                phone.Picture("67-Exposure-note");
                phone.App.OpenPanel();
                phone.Picture("67-Exposure-panel");
                phone.App.ClosePanel(atOnce: true);
                Dialogs.Theme(phone.App);
                phone.Settle();
                Assert.Contains("Exposure", phone.Texts());
                phone.Picture("67-Exposure-menu");
            }, Width, Height);
        }

        // The accents share the height there is, so nothing is behind the edge and nothing fades.
        [Fact]
        public async Task TheAccentsThatAllFitDoNotFade()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Settle();
                var accents = phone.Find("Magenta").FindAncestorOfType<Scroller>()!;
                Assert.Equal((0d, 0d), (accents.FadeAbove, accents.FadeBelow));
            }, Width, Height);
        }

        // On the desktop, 98SE's dialogs and cards cast no shadow either (FlyoutShadowOpacity is 0 there).
        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Light", true)]
        [InlineData("98SE", false)]
        public async Task CardsHaveAShadowButNotIn98SE(string theme, bool has)
        {
            Start(theme);
            await Phone.Run(Folder, phone =>
            {
                void Check(Visual under, string name)
                {
                    phone.Settle();
                    phone.Picture($"74-{theme}-{name}");
                    var card = under.GetVisualDescendants().OfType<Surface>().First(g => under == phone.App.Note ? g is SelectionBar : g.BorderBrush == phone.App.Kit.P[has ? "MenuBackgroundBrush" : "MenuBorderBrush"]);
                    Assert.Equal(has, card.BoxShadow.Count > 0);
                }
                _ = Dialogs.Ask(phone.App, "Delete \"Rack\"?", null, "trash", phone.App.Kit.W["Btn_Delete"]);
                phone.Settle();
                Check(phone.App.Front!, "question");
                phone.App.Back();
                Sheets.Note(phone.App, Rack());
                phone.Settle();
                Check(phone.App.Front!, "menu");
                phone.App.Back();
                phone.App.Note.ShowSelection();
                Check(phone.App.Note, "bar");
            }, Width, Height);
        }

        [Fact]
        public async Task ALongNoteAndItsListFadeToo()
        {
            long id = Add("Long", Notes.From(string.Concat(Enumerable.Range(1, 60).Select(i => $"<P>line {i}</P>"))));
            for (int i = 0; i < 30; i++) Add("Note " + i, Notes.From("<P>x</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = "Dark" };
            await Phone.Run(Folder, phone =>
            {
                phone.Settle();
                // The other one is the second half of the side by side view, hidden here.
                Assert.Equal(1, phone.App.Note.GetVisualDescendants().OfType<Scroller>().Single(s => s.IsEffectivelyVisible).FadeBelow);
                phone.Picture("66-note");
                phone.App.OpenPanel();
                phone.Settle();
                Assert.Contains(phone.App.Side.GetVisualDescendants().OfType<Scroller>(), s => s.FadeBelow == 1);
                phone.Picture("66-list");
            }, Width, Height);
        }

        // ---- The color picker ----

        private static NoteRecord Rack() => NoteStore.List<NoteRecord>().Single();

        /// <param name="isChosen">The title has a color from the picker already, and the picker's tile says so.</param>
        private static void OpenPicker(Phone phone, bool isChosen = false)
        {
            var k = phone.App.Kit;
            Sheets.Note(phone.App, Rack());
            phone.Settle();
            phone.Tap(isChosen ? k.Chosen(k.W["Dlg_PickColor"]) : k.W["Dlg_PickColor"]);
        }

        [Fact]
        public async Task ATitleGetsAnyColorByItsNumber()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                OpenPicker(phone);
                phone.Type("Hex color", "#12ab9F");
                phone.Tap("OK");
                Assert.Equal("#12AB9F", Rack().TitleColor);
                Assert.False(phone.Shows("Pick a color"));

                // Calling it off changes nothing, and the picker starts at the color the title has.
                OpenPicker(phone, isChosen: true);
                Assert.Equal("#12AB9F",((TextBox)phone.Find("Hex color")).Text);
                phone.Type("Hex color", "#FF0000");
                phone.Tap("Cancel");
                Assert.Equal("#12AB9F", Rack().TitleColor);
            }, Width, Height);
        }

        [Fact]
        public async Task AFingerOnTheSquareAndTheStripPicksAColor()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                OpenPicker(phone);
                Control Area(string name) => phone.App.GetVisualDescendants().OfType<Border>().Single(b => AutomationProperties.GetName(b) == name);
                var strip = Area("Hue").TranslatePoint(default, phone.Window)!.Value;
                var square = Area("Saturation and brightness");
                var corner = square.TranslatePoint(default, phone.Window)!.Value;
                // A third of the way down is green, and the corner at the end of the top is the full color.
                phone.Swipe(strip + new Point(10, 4), strip + new Point(10, Area("Hue").Bounds.Height / 3));
                phone.Swipe(corner + new Point(20, 60), corner + new Point(square.Bounds.Width + 30, -30));
                phone.Tap("OK");
                var color = Avalonia.Media.Color.Parse(Rack().TitleColor);
                Assert.True(color is { R: < 12, G: 255, B: < 12 }, color.ToString());
            }, Width, Height);
        }

        // "#DD504B" alone would be read out one sign at a time.
        [Theory]
        [InlineData("EnUS", "Red, DD504B", "White, FFFFFF", "Gray, 9A9A9A")]
        [InlineData("De", "Rot, DD504B", "Weiß, FFFFFF", "Grau, 9A9A9A")]
        public async Task AColorIsReadOutAsAWord(string language, string red, string white, string gray)
        {
            Start(language: language);
            await Phone.Run(Folder, phone =>
            {
                string[] Names() => [.. phone.App.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b) ?? "")];
                Sheets.Note(phone.App, Rack());
                phone.Settle();
                Assert.Contains(red, Names());
                Assert.DoesNotContain(Names(), n => n.Contains('#'));
                phone.Tap(phone.App.Kit.W["Dlg_PickColor"]);
                Assert.Contains(white, Names());
                Assert.Contains(gray, Names());
                Assert.DoesNotContain(Names(), n => n.Contains('#'));
                phone.App.CloseAll();

                phone.App.Show(new SketchPage(phone.App, phone.App.Note));
                phone.Settle();
                Assert.Contains(red, Names());
                Assert.DoesNotContain(Names(), n => n.Contains('#'));
            }, Width, Height);
        }

        [Fact]
        public async Task AColorIsKeptForTheNextTime()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                OpenPicker(phone);
                phone.Type("Hex color", "123456");
                phone.Tap("Replace");
                phone.Tap("White, FFFFFF");
                phone.App.Back();
                phone.App.Back();
                OpenPicker(phone);
                phone.Tap("Blue, 123456");
                phone.Tap("OK");
                Assert.Equal("#123456", Rack().TitleColor);
                Assert.Equal("#DD504B,#E8962C,#E8D44B,#1EA54C,#50AEE8,#9A6AE8,#E85CA8,#9A9A9A,#123456", phone.App.Settings["UserSwatches"]);   // as the Windows app writes it
            }, Width, Height);
        }

        [Fact]
        public async Task AGroupAndTheTextAndItsHighlightGetAnyColorToo()
        {
            Start();
            NoteStore.AddGroup("Vet");
            await Phone.Run(Folder, phone =>
            {
                void Pick(string hex) { phone.Type("Hex color", hex); phone.Tap("OK"); }
                Sheets.Group(phone.App, new GroupRow("Vet", "Vet", 0, false, "", []));
                phone.Settle();
                phone.Tap(phone.App.Kit.W["Ctx_GroupColor"]);
                phone.Picture("62-group");
                phone.Tap("Pick a color");
                Pick("#102030");
                Assert.Equal("#102030", NoteStore.ListGroupTree().Single().Color);

                var editor = phone.App.Note.Editor!;
                phone.App.Note.Surface!.Focus();
                editor.Select(new(0, 0), new(0, 6));
                phone.Settle();
                void Colors() => phone.Tap("Text color and highlight");
                Colors();
                phone.Picture("62-text");
                phone.Tap("Pick a color");
                Pick("#405060");
                Assert.Equal("#FF405060", editor.FormatAtStart("Foreground"));
                Colors();
                phone.Picture("62-text-own");
                phone.Tap("Highlight, Pick a color");
                Pick("#708090");
                Assert.Equal(("#FF405060", "#FF708090"), (editor.FormatAtStart("Foreground"), editor.FormatAtStart("Background")));
            }, Width, Height);
        }

        [Theory]
        [InlineData("Dark", "EnUS", Width, Height)]
        [InlineData("98SE", "De", Width, Height)]
        [InlineData("TrashPolka", "EnUS", Width, Height)]
        [InlineData("Light", "HeIL", Width, Height)]
        [InlineData("Black", "EnUS", Height, Width)]
        public async Task ThePickerFitsTheScreenWithAllItsButtons(string theme, string language, double width, double height)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Sheets.Note(phone.App, Rack());
                phone.Picture($"63-{theme}-note");
                Assert.InRange(phone.Find(phone.App.Kit.W["Card_Group"]).TranslatePoint(new(0, 70), phone.Window)!.Value.Y, 20, height - 20);
                phone.Tap(phone.App.Kit.W["Dlg_PickColor"]);
                phone.Picture($"63-{theme}-picker");
                Assert.All(new[] { "Btn_OK", "Btn_Cancel", "Btn_Replace" }, key => Assert.InRange(phone.Middle(phone.Find(phone.App.Kit.W[key])).Y, 20, height - 20));
            }, width, height);
        }

        // No tile is cut off at the edge of its card, on a phone either way up.
        [Theory]
        [InlineData("EnUS", Width, Height)]
        [InlineData("EnUS", Height, Width)]
        [InlineData("HeIL", Width, Height)]
        [InlineData("HeIL", Height, Width)]
        public async Task EveryColorTileIsWhole(string language, double width, double height)
        {
            Start("Black", language);
            await Phone.Run(Folder, phone =>
            {
                var w = phone.App.Kit.W;
                void Check(string name)
                {
                    phone.Picture($"64-{language}-{width}-{name}");
                    var card = ((Dialog)phone.App.Front!).Card;
                    double Edge(Control c, double x) => c.TranslatePoint(new(x, 0), phone.Window)!.Value.X;
                    var (left, right) = (Math.Min(Edge(card, 0), Edge(card, card.Bounds.Width)) + card.Padding.Left, Math.Max(Edge(card, 0), Edge(card, card.Bounds.Width)) - card.Padding.Right);
                    var tiles = card.GetVisualDescendants().OfType<Grid>().Where(g => g.Children.Any(c => AutomationProperties.GetName(c)?.EndsWith(", DD504B") == true)).SelectMany(g => g.Children).ToList();
                    Assert.NotEmpty(tiles);
                    Assert.All(tiles, t =>
                    {
                        var (a, b) = (Edge(t, 0), Edge(t, t.Bounds.Width));
                        Assert.True(Math.Min(a, b) >= left - 0.5 && Math.Max(a, b) <= right + 0.5, $"{AutomationProperties.GetName(t)} is from {a} to {b}, and the card from {left} to {right}");
                    });
                    phone.App.Back();
                    phone.Settle();
                }
                Sheets.Note(phone.App, Rack());
                Check("note");
                Sheets.Group(phone.App, new GroupRow("Vet", "Vet", 0, false, "", []));
                phone.Settle();
                phone.Tap(w["Ctx_GroupColor"]);
                Check("group");
                phone.App.Note.Surface!.Focus();
                phone.Settle();
                phone.Tap(w.Name("TT_TextColor"));
                Check("text");
                OpenPicker(phone);
                Check("picker");
            }, width, height);
        }

        [Fact]
        public async Task OnAPhoneHeldSidewaysTheMenusScrollToTheLastChoice()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture("65-theme");
                phone.Tap("Magenta");
                Assert.Equal("Magenta", phone.App.Kit.P.Accent);
                phone.Picture("65-theme-magenta");
                Assert.InRange(phone.Middle(phone.Find(phone.App.Kit.Chosen("Magenta"))).Y, 60, Width - 40);   // the chosen one is in sight
                phone.App.Back();
                Sheets.Language(phone.App);
                phone.Picture("65-language");
                var flags = phone.App.GetVisualDescendants().OfType<Flag>().ToList();
                Assert.Single(flags.Select(f => Math.Round(phone.Middle(f).X)).Distinct());
                phone.Tap(Words.NameOf("zh-TW"));
                Assert.Equal("ZhTW", phone.App.Kit.W.Language);
            }, Height, Width);
        }

        [Fact]
        public void EveryLanguageHasTheWordsForColors()
        {
            string[] needed = [.. Palette.Accents.Select(a => "Swatch_" + a), "Dlg_PickColor", "Dlg_PickerSquare", "Dlg_PickerHue", "Color_Hex", "Btn_Replace", "Btn_OK", "Btn_Cancel", "Db_FlagActive", "Card_NoColor", "Sketch_MoreColors"];
            foreach (var (name, _) in Words.Languages)
            {
                var words = new Words(name);
                Assert.All(needed, key => Assert.NotEqual(key, words[key]));
            }
        }
    }
}
