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

        private static string[] AccentNames(Phone phone) => [.. Palette.Accents.Select(a => phone.App.Kit.W["Swatch_" + a])];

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
                Sheets.Theme(phone.App);
                phone.Picture($"60-{theme}-pills");
                var pills = AccentNames(phone).Select(phone.Find).ToList();
                Assert.All(pills, p => Assert.True(p.Bounds.Width >= 40 && p.Bounds.Height >= 60, p.Bounds.ToString()));
                Assert.All(pills, p => Assert.InRange(phone.Middle(p).Y, 24, Height - 24));
                string purple = phone.App.Kit.W["Swatch_Purple"];
                phone.Tap(purple);
                Assert.Equal((theme, "Purple"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Assert.Equal(phone.App.Kit.W["Db_FlagActive"], AutomationProperties.GetItemStatus(phone.Find(purple)));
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

        // ---- The shadow where something scrolls ----

        [Theory]
        [InlineData("Dark", 1)]
        [InlineData("98SE", 0)]
        public async Task WhatGoesOnHasAShadowWhereItDoes(string theme, double full)
        {
            Start(theme);
            await Phone.Run(Folder, phone =>
            {
                void Check(Action show, string name)
                {
                    show();
                    phone.Settle();
                    var scroll = phone.App.Front!.GetVisualDescendants().OfType<Scroller>().First();
                    Assert.Equal((0, full), (scroll.ShadowAbove, scroll.ShadowBelow));
                    phone.Picture($"66-{theme}-{name}");
                    scroll.Offset = new(0, (scroll.Extent.Height - scroll.Viewport.Height) / 2);
                    phone.Settle();
                    Assert.Equal((full, full), (scroll.ShadowAbove, scroll.ShadowBelow));
                    phone.Picture($"66-{theme}-{name}-middle");
                    scroll.ScrollToEnd();
                    phone.Settle();
                    Assert.Equal((full, 0), (scroll.ShadowAbove, scroll.ShadowBelow));
                    phone.App.Back();
                    phone.Settle();
                }
                Check(() => Sheets.Language(phone.App), "language");
                Check(() => phone.App.Show(new SettingsPage(phone.App)), "settings");
            }, Width, 480);
        }

        // The accents share the height there is, so nothing is behind the edge and there is no shadow.
        [Fact]
        public async Task TheAccentsThatAllFitHaveNoShadow()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Sheets.Theme(phone.App);
                phone.Settle();
                var accents = phone.Find("Magenta").FindAncestorOfType<Scroller>()!;
                Assert.Equal((0d, 0d), (accents.ShadowAbove, accents.ShadowBelow));
            }, Width, Height);
        }

        [Fact]
        public async Task ALongNoteAndItsListHaveTheShadowToo()
        {
            long id = Add("Long", Notes.From(string.Concat(Enumerable.Range(1, 60).Select(i => $"<P>line {i}</P>"))));
            for (int i = 0; i < 30; i++) Add("Note " + i, Notes.From("<P>x</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = "Dark" };
            await Phone.Run(Folder, phone =>
            {
                phone.Settle();
                Assert.Equal(1, phone.App.Note.GetVisualDescendants().OfType<Scroller>().Single().ShadowBelow);
                phone.Picture("66-note");
                phone.App.OpenPanel();
                phone.Settle();
                Assert.Contains(phone.App.Side.GetVisualDescendants().OfType<Scroller>(), s => s.ShadowBelow == 1);
                phone.Picture("66-list");
            }, Width, Height);
        }

        // ---- The color picker ----

        private static NoteRecord Rack() => NoteStore.List<NoteRecord>().Single();

        private static void OpenPicker(Phone phone)
        {
            Sheets.Note(phone.App, Rack());
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Dlg_PickColor"]);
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
                OpenPicker(phone);
                Assert.Equal("#12AB9F", ((TextBox)phone.Find("Hex color")).Text);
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
                Sheets.Theme(phone.App);
                phone.Picture("65-theme");
                phone.Tap("Magenta");
                Assert.Equal("Magenta", phone.App.Kit.P.Accent);
                phone.Picture("65-theme-magenta");
                Assert.InRange(phone.Middle(phone.Find("Magenta")).Y, 60, Width - 40);   // the chosen one is in sight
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
