using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Full screen on a phone with a camera in the screen. Android counts the whole strip beside the
    /// camera as covered, also while the status bar is hidden.</summary>
    public sealed class CameraTests : WithDatabase
    {
        private const string Body = "<P>First line of the note</P><P>Second line of the note</P>";

        private void Prepare(string title, string theme = "Dark", string language = "EnUS")
        {
            long id = Add(title, Notes.From(Body));
            _ = new Settings(Path.Combine(Folder, "settings.json"))
            {
                ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language, ["FullScreen"] = "1",
            };
        }

        private static void Put(Phone phone, Rect hole)
        {
            (phone.Host.Edges, phone.Host.Hole) = (new(0, hole.Bottom, 0, 0), hole);
            phone.App.ApplyFullScreen();
            phone.Settle();
        }

        private static Rect Place(Phone phone, Control control) =>
            new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(phone.Window)!.Value);

        private static double Top(Phone phone, string key) => Place(phone, phone.Find(phone.App.Kit.W.Name(key))).Y;

        // The empty rim of a button may touch the camera's edge, what is drawn may not.
        private static void IsClear(Phone phone, Rect hole, Control inside, string picture)
        {
            phone.Picture("hole-" + picture);
            foreach (var one in inside.GetVisualDescendants().OfType<Control>())
            {
                if (!one.IsEffectivelyVisible || one is not (TextBlock { Text.Length: > 0 } or TextPresenter { Text.Length: > 0 } or Avalonia.Controls.Shapes.Path)) continue;
                var place = Place(phone, one);
                if (one is TextPresenter text) place = text.TextLayout.HitTestTextRange(0, text.Text!.Length).Select(r => r.TransformToAABB(text.TransformToVisual(phone.Window)!.Value)).Aggregate((a, b) => a.Union(b));
                Assert.False(place.Intersects(hole.Deflate(new Thickness(7, 0))), $"{picture}: {(one as TextBlock)?.Text ?? one.GetType().Name} {place} {hole}");
            }
        }

        // A Pixel 8a in two of its display sizes, a narrow phone, and a camera to one side.
        [Theory]
        [InlineData(485, 218, 268, "EnUS", "Dark")]
        [InlineData(411, 185, 227, "De", "Light")]
        [InlineData(411, 185, 227, "Ar", "98SE")]
        [InlineData(411, 185, 227, "HuHU", "TrashPolka")]
        [InlineData(360, 160, 200, "EnUS", "Black")]
        [InlineData(600, 290, 330, "EnUS", "Blood")]
        public async Task TheTopLineGoesAroundTheCamera(int width, int left, int right, string language, string theme)
        {
            Prepare("Printers", theme, language);
            var hole = new Rect(left, 0, right - left, 54);
            string name = $"{width}-{language}-";
            await Phone.Run(Folder, phone =>
            {
                Put(phone, hole);
                Assert.True(Top(phone, "TT_ExpandSidebar") < 54);
                foreach (string key in new[] { "Phone_Undo", "Phone_Redo", "TT_FindRail", "Card_NewNote" }) Assert.True(Top(phone, key) < 54, key);
                Assert.True(Place(phone, phone.App.Note.Title!).Y >= 54);
                IsClear(phone, hole, phone.App.Note, name + "note");

                phone.App.OpenPanel();
                phone.Settle();
                IsClear(phone, hole, phone.App.Side, name + "panel");
                phone.App.ClosePanel();

                foreach (var (what, page) in new (string, Page)[]
                {
                    ("settings", new SettingsPage(phone.App)), ("databases", new DatabasesPage(phone.App)), ("about", new AboutPage(phone.App)),
                    ("speech", new SpeechPage(phone.App)), ("sketch", new SketchPage(phone.App, phone.App.Note)), ("record", new DictationPage(phone.App, phone.App.Note)),
                })
                {
                    phone.App.Show(page);
                    phone.Settle();
                    Assert.True(Top(phone, "Ctx_NavBack") < 54, what);
                    IsClear(phone, hole, page, name + what);
                    phone.App.Close(page);
                }

                // An opening screen has no such line and keeps the space.
                var welcome = new WelcomePage(phone.App);
                phone.App.Show(welcome);
                Assert.Equal(54, welcome.Padding.Top);
                phone.App.Close(welcome);
            }, width, 900);
        }

        // Out of full screen there is no such line, and the button of the panel stands before the title.
        [Theory]
        [InlineData("Northwind Dental - quarterly review of the year", "EnUS", false)]
        [InlineData("Northwind Dental - quarterly review of the year", "HeIL", false)]
        [InlineData("סקירה רבעונית של המרפאה בצפון העיר ובדרומה", "EnUS", false)]
        [InlineData("Printers", "HeIL", true)]
        [InlineData("", "EnUS", true)]
        public async Task ThePanelButtonIsOnThePanelsSideAndScrollsAwayWithTheTitle(string title, string language, bool numbers)
        {
            Prepare(title, language: language);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["FullScreen"] = "0", ["LineNumbers"] = numbers ? "1" : "0" };
            await Phone.Run(Folder, phone =>
            {
                string open = phone.App.Kit.W.Name("TT_ExpandSidebar");
                phone.Picture($"chevron-{title.Length}-{language}");
                var button = Place(phone, phone.Find(open));
                Assert.True(language == "HeIL" ? button.Right > 395 : button.X < 16, button.ToString());
                var text = phone.App.Note.Title!.GetVisualDescendants().OfType<TextPresenter>().Single();
                if (title.Length > 0)
                    foreach (var line in text.TextLayout.HitTestTextRange(0, title.Length))
                        Assert.False(line.TransformToAABB(text.TransformToVisual(phone.Window)!.Value).Intersects(button), $"{line} {button}");
                Assert.Throws<InvalidOperationException>(() => phone.Find(phone.App.Kit.W.Name("TT_FindRail")));

                phone.App.Note.Editor!.MoveTo(new(1, 0));
                phone.App.Note.Editor!.Insert(string.Concat(Enumerable.Repeat("More of it\n", 80)));
                phone.Settle();
                var scroll = phone.App.Note.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Content is KillerNotes.Surface.NoteSurface);
                scroll.Offset = new(0, 300);
                phone.Settle();
                Assert.True(Place(phone, phone.Find(open)).Bottom < 0);
                phone.Picture($"chevron-scrolled-{title.Length}-{language}");
                scroll.Offset = default;
                phone.Settle();
                phone.Tap(open);
                Assert.True(phone.App.IsPanelOpen);
            }, 411, 900);
        }

        [Fact]
        public async Task TheLineInFullScreenUndoesFindsAndMakesNotes()
        {
            Prepare("Printers");
            await Phone.Run(Folder, phone =>
            {
                Put(phone, new Rect(185, 0, 42, 54));
                var note = phone.App.Note;
                Assert.False(phone.Find("Undo").IsEnabled);
                Assert.False(phone.Find("Redo").IsEnabled);
                note.Editor!.Insert("More ");
                phone.Settle();
                phone.Tap("Undo");
                Assert.DoesNotContain("More", NoteInlines.Text(note.Editor!.Blocks[0].Node));
                phone.Tap("Redo");
                Assert.Contains("More", NoteInlines.Text(note.Editor!.Blocks[0].Node));
                Assert.False(phone.Find("Redo").IsEnabled);

                string find = phone.App.Kit.W.Name("TT_FindRail"), make = phone.App.Kit.W["Card_NewNote"];
                var at = phone.Middle(phone.Find(find));   // the box it opens has the same name
                phone.Tap(at);
                Assert.NotNull(note.Find);
                phone.Tap(at);
                Assert.Null(note.Find);

                long was = note.Current!.Id;
                phone.Tap(make);
                Assert.NotEqual(was, note.Current!.Id);
                Assert.False(phone.Find("Undo").IsEnabled);

                // The line stays where it is while the note scrolls under it.
                note.Editor!.Insert(string.Concat(Enumerable.Repeat("More of it\n", 80)));
                phone.Settle();
                Assert.True(Top(phone, "TT_ExpandSidebar") is >= 0 and < 54);
                phone.Picture("line-scrolled");

                phone.App.Settings.Set("FullScreen", false);
                phone.App.ApplyFullScreen();
                phone.Settle();
                Assert.Throws<InvalidOperationException>(() => phone.Find(make));
            }, 411, 900);
        }

        // A phone on its side has no height to give away.
        [Fact]
        public async Task OnItsSideThereIsNoSuchLine()
        {
            Prepare("Printers");
            await Phone.Run(Folder, phone =>
            {
                phone.Host.Edges = new(40, 0, 0, 0);
                phone.App.ApplyFullScreen();
                phone.Settle();
                phone.Picture("line-side");
                Assert.Throws<InvalidOperationException>(() => phone.Find("Undo"));
                Assert.NotNull(phone.Find("Expand sidebar"));
            }, 900, 411);
        }

        [Fact]
        public async Task TheFindBarStaysBelowTheCamera()
        {
            Prepare("Printers");
            var hole = new Rect(185, 0, 42, 54);
            await Phone.Run(Folder, phone =>
            {
                Put(phone, hole);
                phone.App.Note.OpenFind();
                phone.Settle();
                Assert.True(Place(phone, phone.App.Note.Find!).Y >= 54);
                IsClear(phone, hole, phone.App.Note, "find");
                Assert.Equal(0, phone.App.Note.Margin.Top);   // the line keeps its place
            }, 411, 900);
        }

        // Nothing fits beside a wide notch, or with the camera in a corner.
        [Theory]
        [InlineData(80, 200, 40)]
        [InlineData(20, 40, 54)]
        [InlineData(185, 42, 90)]
        public async Task WhereNothingFitsBesideItTheSpaceStaysFree(int left, int width, int height)
        {
            Prepare("Printers");
            await Phone.Run(Folder, phone =>
            {
                Put(phone, new Rect(left, 0, width, height));
                Assert.Equal(height, phone.App.Note.Margin.Top);
                Assert.True(Top(phone, "TT_ExpandSidebar") >= height);

                // Out of full screen the status bar is there, and its space is Android's to tell.
                phone.Host.Hole = new Rect(185, 0, 42, 54);
                phone.App.Settings.Set("FullScreen", false);
                phone.App.ApplyFullScreen();
                Assert.Null(phone.App.Hole);
            }, 411, 900);
        }
    }
}
