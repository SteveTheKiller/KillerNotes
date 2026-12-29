using Avalonia;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Surface;
using Xunit;
using Preview = KillerNotes.Screens.NotePane.Preview;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The source and how it looks beside each other, where the note has the width for both.</summary>
    public sealed class SideBySideTests : WithDatabase
    {
        private const string Source = "# Failover\n\nCall **first**, then [the host](https://example.com).\n\n- one\n- two";

        private long Start(string? mode = "Split", string source = Source, string theme = "Black", string language = "EnUS")
        {
            long id = NoteStore.Create("Runbook", NoteRecord.FormatMarkdown);
            NoteStore.SaveMarkdown(id, "Runbook", MarkdownNote.Encode(source), source);
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Locale"] = language, ["Theme"] = theme };
            if (mode != null) settings["PreviewMode"] = mode;
            return id;
        }

        private static List<NoteSurface> OnScreen(Phone phone)
        {
            phone.Settle();
            return [.. phone.App.GetVisualDescendants().OfType<NoteSurface>().Where(s => s.IsEffectivelyVisible).OrderBy(s => phone.Middle(s).X)];
        }

        private static string Text(NoteSurface surface) => NoteText.Of(surface.Editor.Note).ReplaceLineEndings("\n").Trim();

        private static void Turn(Phone phone, double width, double height)
        {
            (phone.Window.Width, phone.Window.Height) = (width, height);
            phone.Settle();
            phone.Settle();
        }

        private static bool Offers(Phone phone, string name)
        {
            phone.Settle();
            try { return phone.Find(name) != null; }
            catch (InvalidOperationException) { return false; }
        }

        // The buttons stand in the note's far corner, and nothing of the rendered half is behind them.
        [Fact]
        public async Task TheButtonsLeaveTheRenderedHalfReadable()
        {
            Start(source: "# A heading that is long enough to reach the other end of its half\n\nCall.");
            await Phone.Run(Folder, phone =>
            {
                var drawn = OnScreen(phone)[1];
                double line = drawn.TranslatePoint(drawn.CaretRect(default).TopLeft, phone.Window)!.Value.Y;
                foreach (string name in new[] { "Rendered", "Source" })
                {
                    var button = phone.Find(name);
                    Assert.True(phone.Middle(button).X > 650);
                    Assert.True(button.TranslatePoint(new(0, button.Bounds.Height), phone.Window)!.Value.Y <= line);
                }
                drawn.Offset = new(0, 0);
                phone.Tap("Source");
                Assert.Equal(Preview.Source, phone.App.Note.View);
                Assert.Equal("Source", phone.App.Settings["PreviewMode"]);
            }, 800, 360);
        }

        [Fact]
        public async Task OnItsSideAPhoneShowsBothAndUprightOnlyOne()
        {
            long id = Start(mode: null);
            await Phone.Run(Folder, phone =>
            {
                Assert.False(Offers(phone, "Split"));
                Assert.True(Offers(phone, "Rendered"));
                Turn(phone, 720, 360);
                Assert.True(Offers(phone, "Rendered"));
                phone.Tap("Split");
                Assert.Equal("Split", phone.App.Settings["PreviewMode"]);
                var both = OnScreen(phone);
                Assert.Equal(2, both.Count);
                Assert.Contains("**first**", Text(both[0]));
                Assert.Contains("Call first, then the host.", Text(both[1]));
                Assert.InRange(Math.Abs(both[0].Bounds.Width - both[1].Bounds.Width), 0, 2);
                // One can still be looked at alone.
                Assert.True(Offers(phone, "Rendered") && Offers(phone, "Source") && !Offers(phone, "Split"));

                // Upright there is one, and it can be written in. On its side both are back.
                phone.App.Note.Editor!.Insert("Now: ");
                Turn(phone, 360, 720);
                Assert.Contains("**first**", Text(Assert.Single(OnScreen(phone))));
                Assert.True(Offers(phone, "Rendered"));
                Assert.Equal("Split", phone.App.Settings["PreviewMode"]);
                Assert.True(phone.App.Note.Editor.CanUndo);
                Turn(phone, 720, 360);
                Assert.Equal(2, OnScreen(phone).Count);
                phone.App.Note.Editor.Undo();
                Assert.True(phone.App.Note.SaveNow());
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
            Assert.Equal(Source, MarkdownNote.Decode(NoteStore.LoadContent(id)).ReplaceLineEndings("\n").TrimEnd('\n'));
        }

        [Fact]
        public async Task ATabletShowsBothOnceThePanelLeavesRoom()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                Assert.Single(OnScreen(phone));   // 450 beside the panel
                phone.App.ClosePanel();
                Assert.Equal(2, OnScreen(phone).Count);
                phone.App.OpenPanel();
                Assert.Single(OnScreen(phone));
                Turn(phone, 1280, 800);
                Assert.Equal(2, OnScreen(phone).Count);
                phone.Picture("70-split-tablet");
            }, 800, 1280);
        }

        [Fact]
        public async Task TypingIsFollowedAndKeepsTheKeyboardAndThePlace()
        {
            Start(source: string.Concat(Enumerable.Repeat("words\n\n", 60)) + "the end");
            await Phone.Run(Folder, async phone =>
            {
                var both = OnScreen(phone);
                var source = both[0];
                both[1].Offset = new(0, 300);
                source.Focus();
                phone.Settle();
                Assert.True(phone.App.Note.Bar!.IsVisible);
                source.Editor.MoveTo(default);
                phone.Keys("**new** ");
                await Task.Delay(600);
                both = OnScreen(phone);
                Assert.Same(source, both[0]);
                Assert.True(source.IsFocused);
                Assert.StartsWith("new words", Text(both[1]));
                Assert.InRange(both[1].Offset.Y, 250, 350);
            }, 800, 500);
        }

        [Fact]
        public async Task ALinkInTheRenderedHalfIsTheOneThatIsTapped()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                var drawn = OnScreen(phone)[1];
                int line = Enumerable.Range(0, drawn.Editor.Blocks.Count).First(b => NoteInlines.Text(drawn.Editor.Blocks[b].Node).StartsWith("Call", StringComparison.Ordinal));
                var at = drawn.CaretRect(new(line, "Call first, then the h".Length));
                phone.Tap(drawn.TranslatePoint(at.Center, phone.Window)!.Value);
                Assert.Equal("https://example.com/", phone.App.Note.LinkHere()?.Text);
                var bar = phone.App.GetVisualDescendants().OfType<SelectionBar>().Single();
                Assert.InRange(bar.TranslatePoint(new(0, 0), phone.Window)!.Value.X, 400, 800);
                phone.Picture("71-split-link");
                // And the source is the source again as soon as that is touched.
                phone.Tap(phone.Middle(OnScreen(phone)[0]));
                Assert.Null(phone.App.Note.LinkHere());
            }, 800, 400);
        }

        [Fact]
        public async Task TheOutlineGoesToTheHeadingInWhateverIsShown()
        {
            Start("Rendered", string.Concat(Enumerable.Repeat("words\n\n", 60)) + "## Rollback\n\nUndo it.\n\n" + string.Concat(Enumerable.Repeat("words\n\n", 60)));
            await Phone.Run(Folder, phone =>
            {
                foreach (var view in new[] { Preview.Rendered, Preview.Split, Preview.Source })
                {
                    phone.App.Note.Show(view);
                    phone.Settle();
                    foreach (var surface in OnScreen(phone)) surface.Offset = default;
                    Sheets.Outline(phone.App);
                    phone.Settle();
                    phone.Tap("Rollback");
                    Assert.Equal(view, phone.App.Note.View);
                    foreach (var surface in OnScreen(phone))
                    {
                        int line = Enumerable.Range(0, surface.Editor.Blocks.Count).First(b => NoteInlines.Text(surface.Editor.Blocks[b].Node).EndsWith("Rollback", StringComparison.Ordinal));
                        Assert.InRange(surface.CaretRect(new(line, 0)).Y, 0, surface.Bounds.Height);
                    }
                }
            }, 800, 500);
        }

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("98SE", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        [InlineData("Dark", "HeIL")]
        public async Task ItIsDrawnInEveryTheme(string theme, string language)
        {
            Start(theme: theme, language: language, source: Source + "\n\n```sh\nping -c 3 10.0.0.1\n```\n\n| Port | What |\n|---|---|\n| 12 | Printer |");
            await Phone.Run(Folder, async phone =>
            {
                Assert.Equal(2, OnScreen(phone).Count);
                if (theme == "TrashPolka") await phone.Until(() => phone.App.Background is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });
                phone.Picture($"72-split-{theme}-{language}");
                phone.App.OpenPanel();
                phone.Picture($"73-split-panel-{theme}-{language}");
                Assert.Empty(phone.Host.Problems);
            }, 800, 400);
        }
    }
}
