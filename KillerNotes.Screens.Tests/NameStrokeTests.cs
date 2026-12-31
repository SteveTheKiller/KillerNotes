using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>A note's name on a stroke in its title color, in the list and over the open note.</summary>
    public sealed class NameStrokeTests : WithDatabase
    {
        private const string Long = "A name that goes on for so long that it needs three lines over the note and ends in dots in the list";

        // Every title color, and a gray, with a selected row and a long name.
        private void Start(string theme, string language = "EnUS", string open = "#E8D44B", string title = "Rack")
        {
            NoteStore.AddGroup("Admin");
            NoteStore.SetGroupColor("Admin", "#7D93B2");
            string[] colors = [.. Sheets.TitleColors, "#2B2B2B"];
            for (int i = 0; i < colors.Length; i++)
            {
                long one = Add(i == 2 ? Long : i == 3 ? "خطة النسخ" : "Color " + i, Notes.From("<P>words</P>"));
                NoteStore.SetTitleColor(one, colors[i]);
                if (i < 3) NoteStore.SetNoteGroup(one, "Admin");
            }
            Add("Plain", Notes.From("<P>words</P>"));
            long id = Add(title, Notes.From("<P>cables</P>"));
            NoteStore.SetTitleColor(id, open);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        private static Color? ColorOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color;
        private static NameStroke[] Strokes(Avalonia.Visual within) => [.. within.GetVisualDescendants().OfType<NameStroke>().Where(s => s.Ink != null)];

        [Theory]
        [InlineData("Dark", "EnUS", "#1EA54C")]
        [InlineData("Light", "EnUS", "#5CC44F")]
        [InlineData("Black", "EnUS", "#E8D44B")]
        [InlineData("TrashPolka", "EnUS", "#D7263D")]
        [InlineData("Dark", "Ar", "#E8D44B")]
        public async Task AColoredNameStandsOnAStrokeAndAPlainOneDoesNot(string theme, string language, string open)
        {
            Start(theme, language, open);
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture($"80-{theme}-{language}-list");
                TextBlock Name(string text) => phone.App.Side.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
                Assert.Equal(Color.Parse(open), Assert.Single(Strokes(Name("Rack").GetVisualParent()!)).Ink);
                Assert.Contains(ColorOf(Name("Rack").Foreground), new Color?[] { Colors.White, Color.Parse("#111111") });
                Assert.Empty(((Avalonia.Visual)Name("Plain").GetVisualParent()!).GetVisualChildren().OfType<NameStroke>());
                Assert.True(Palette.Contrast(ColorOf(Name("Admin").Foreground)!.Value, phone.App.Kit.P.Color("BackgroundBrush")) >= 4.5);
            });
        }

        [Fact]
        public async Task Windows98HasLettersInTheColor()
        {
            Start("98SE");
            await Phone.Run(Folder, phone =>
            {
                Assert.Empty(Strokes(phone.App.Note));
                Assert.Equal(Color.Parse("#E8D44B"), ColorOf(phone.App.Note.Title!.Foreground));
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture("80-98SE-list");
                Assert.Empty(Strokes(phone.App.Side));
            });
        }

        [Theory]
        [InlineData("Dark", Long)]
        [InlineData("Light", "Rack")]
        [InlineData("Dark", "خطة النسخ الاحتياطي")]
        public async Task TheTitleHasItsStrokeExceptWhileItIsTyped(string theme, string title)
        {
            Start(theme, title: title);
            await Phone.Run(Folder, phone =>
            {
                var box = phone.App.Note.Title!;
                Assert.Equal(Color.Parse("#E8D44B"), Assert.Single(Strokes(phone.App.Note)).Ink);
                Assert.Equal(Color.Parse("#111111"), ColorOf(box.Foreground));
                phone.Picture($"81-{theme}-{title.Length}-title");
                // The stroke is under the words, whichever side they start from.
                using (var frame = phone.Window.CaptureRenderedFrame()!)
                {
                    var words = box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
                    var line = words.TextLayout.TextLines[0];
                    // Above the letters and under the frayed edge.
                    Assert.True(new[] { 3, line.Width - 3 }.All(x => Yellow(words.TranslatePoint(new(line.Start + x, 6), phone.Window)!.Value)), "the stroke is not under the whole name");
                    bool Yellow(Avalonia.Point at)
                    {
                        using var pixels = frame.Lock();
                        var p = new byte[4];
                        System.Runtime.InteropServices.Marshal.Copy(pixels.Address + (int)at.Y * pixels.RowBytes + (int)at.X * 4, p, 0, 4);
                        return Math.Max(p[0], p[2]) > 150 && p[1] > 150 && Math.Min(p[0], p[2]) < 120;
                    }
                }
                var place = box.Bounds;
                Kit.Focus(box);
                phone.Settle();
                Assert.Empty(Strokes(phone.App.Note));
                Assert.Equal(phone.App.Kit.P.Color("TextBrush"), ColorOf(box.Foreground));
                Assert.Equal(place, box.Bounds);
                phone.App.Note.HideKeyboard();
                phone.Settle();
                Assert.Single(Strokes(phone.App.Note));
                phone.App.Note.ColorTitle("");
                Assert.Empty(Strokes(phone.App.Note));
                Assert.Equal(phone.App.Kit.P.Color("TextBrush"), ColorOf(box.Foreground));
            });
        }
    }
}
