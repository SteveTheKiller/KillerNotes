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
    /// <summary>The names of notes and groups on a stroke in their color or in gray, in the list and over the open note.</summary>
    public sealed class NameStrokeTests : WithDatabase
    {
        private const string Long = "A name that goes on for so long that it needs three lines over the note and ends in dots in the list";

        // Every title color, and a gray, with a selected row and a long name.
        private void Start(string theme, string language = "EnUS", string open = "#E8D44B", string title = "Rack")
        {
            NoteStore.AddGroup("Admin");
            NoteStore.SetGroupColor("Admin", "#7D93B2");
            string inner = "Admin" + NoteStore.GroupSep + "Inner";
            NoteStore.AddGroup(inner, "Admin");
            NoteStore.SetNoteGroup(Add("In the plain one", Notes.From("<P>words</P>")), inner);
            string[] colors = [.. Sheets.TitleColors, "#2B2B2B"];
            for (int i = 0; i < colors.Length; i++)
            {
                long one = Add(i == 2 ? Long : i == 3 ? "خطة النسخ" : "Color " + i, Notes.From("<P>words</P>"));
                NoteStore.SetTitleColor(one, colors[i]);
                if (i < 3) NoteStore.SetNoteGroup(one, "Admin");
            }
            Add("Plain", Notes.From("<P>words</P>"));
            Add("", Notes.From("<P>words</P>"));
            long id = Add(title, Notes.From("<P>cables</P>"));
            NoteStore.SetTitleColor(id, open);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        [Fact]
        public async Task InTheTrashAStrokeIsFaint()
        {
            Add("Kept", Notes.From("<P>words</P>"));
            NoteStore.Trash(Add("Thrown away", Notes.From("<P>words</P>")));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = "Dark", ["TrashCollapsed"] = "0" };
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture("80-trash");
                Panel Of(string text) => Assert.IsType<Panel>(phone.App.Side.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text).GetVisualParent());
                Assert.Equal((1.0, 0.55), (Of("Kept").Opacity, Of("Thrown away").Opacity));
                Assert.Equal(phone.App.Kit.P.PlainStroke, Assert.Single(Strokes(Of("Thrown away"))).Ink);
            });
        }

        private static Color? ColorOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color;
        private static NameStroke[] Strokes(Avalonia.Visual within) => [.. within.GetVisualDescendants().OfType<NameStroke>().Where(s => s.Ink != null)];

        [Theory]
        [InlineData("Dark", "EnUS", "#1EA54C")]
        [InlineData("Light", "EnUS", "#5CC44F")]
        [InlineData("Black", "EnUS", "#E8D44B")]
        [InlineData("TrashPolka", "EnUS", "#D7263D")]
        [InlineData("Greed", "EnUS", "#E8D44B")]
        [InlineData("Decay", "EnUS", "#E8D44B")]
        [InlineData("Dark", "Ar", "#E8D44B")]
        public async Task EveryNameStandsOnAStrokeThatCanBeToldFromWhatItLiesOn(string theme, string language, string open)
        {
            Start(theme, language, open);
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture($"80-{theme}-{language}-list");
                TextBlock Name(string text) => phone.App.Side.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
                NameStroke Under(string text) => Assert.Single(Strokes(Name(text).GetVisualParent()!));
                var palette = phone.App.Kit.P;
                Assert.Equal((palette.PlainStroke, palette.PlainStroke, Color.Parse("#7D93B2")), (Under("Plain").Ink!.Value, Under("Inner").Ink!.Value, Under("Admin").Ink!.Value));
                Assert.Equal(Color.Parse(Sheets.TitleColors[1]), Under("Color 1").Ink);
                foreach (string text in new[] { "Rack", "Plain", "Admin", "Inner", "Color 8" })
                {
                    Color ink = Under(text).Ink!.Value, letters = ColorOf(Name(text).Foreground)!.Value;
                    Assert.Contains(letters, new[] { Colors.White, Color.Parse("#111111") });
                    Assert.True(Palette.Contrast(letters, ink) >= 4.4, $"{text}: {letters} on {ink}");
                }
                // The open note's lies on the selection, and the last color is nearly the dark page's.
                var fill = Assert.IsAssignableFrom<IGradientBrush>(palette["SelectionBg"]);
                if (open is "#1EA54C" or "#5CC44F") Assert.True(fill.GradientStops.All(s => Palette.Contrast(Under("Rack").Ink!.Value, s.Color) >= 1.5), $"{Under("Rack").Ink}");
                if (theme == "Light") Assert.True(ColorOf(Name("Rack").Foreground) == Colors.White && Palette.Contrast(Under("Rack").Ink!.Value, Colors.White) >= 7, $"{Under("Rack").Ink}");
                if (theme == "Dark") Assert.True(Palette.Contrast(Under("Color 8").Ink!.Value, palette.Color("BackgroundBrush")) >= 1.5);
                Assert.Equal(palette.PlainStroke, Under(phone.App.Kit.W["Untitled"]).Ink);
                // A group's name is larger, and its number stays clear of the stroke.
                Assert.True(Name("Admin").FontSize > Name("Plain").FontSize * 1.3);
            });
        }


        // The windows shade a stroke with the same code (Controls/StrokeColor.cs).
        [Fact]
        public void AStrokeThatHasToMoveStandsOutAndIsEasyToReadInEveryThemeAndAccent()
        {
            var wrong = new List<string>();
            foreach (string theme in Palette.Themes.Where(t => t != "98SE"))
                foreach (string accent in Palette.HasAccents(theme) ? Palette.Accents : [""])
                {
                    var palette = new Palette(theme, accent);
                    foreach (string ground in new[] { "BackgroundBrush", "PaneBrush", "SelectionBg" })
                    {
                        Color[] under = palette[ground] is IGradientBrush ramp ? [.. ramp.GradientStops.Select(s => s.Color)] : [palette.Color(ground)];
                        foreach (var own in Sheets.TitleColors.Select(Color.Parse).Concat(under).Concat([palette.PlainStroke, Color.Parse("#2B2B2B"), Color.Parse("#D4D4D4"), Colors.White, Colors.Black, Color.Parse("#FAFAFF")]))
                        {
                            var (ink, letters) = palette.Stroke(own, ground);
                            if (ink == own) continue;
                            double read = Palette.Contrast(ink, letters), apart = under.Min(u => Palette.Contrast(ink, u));
                            double hue = Math.Abs(ink.ToHsl().H - own.ToHsl().H);
                            string said = $"{theme} {accent} {ground}: {own} became {ink}, letters {read:0.0}, apart {apart:0.0}, hue {hue:0}";
                            if (read < 7 || apart < 1.5 || own.ToHsl().S > .2 && own.ToHsl().L is > .1 and < .9 && Math.Min(hue, 360 - hue) > 6) wrong.Add(said);
                        }
                    }
                }
            Assert.True(wrong.Count == 0, wrong.Count + "\n" + string.Join("\n", wrong.Take(12)));
        }

        // An empty title over the note has no words a stroke could be under.
        [Fact]
        public async Task AnEmptyTitleHasNoStroke()
        {
            Start("Dark", open: "", title: "");
            await Phone.Run(Folder, phone =>
            {
                Assert.Empty(Strokes(phone.App.Note));
                phone.App.Note.Title!.Text = "Typed";
                phone.Settle();
                Assert.Equal(phone.App.Kit.P.PlainStroke, Assert.Single(Strokes(phone.App.Note)).Ink);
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
                Assert.Equal(phone.App.Kit.P.PlainStroke, Assert.Single(Strokes(phone.App.Note)).Ink);
                Assert.Equal(theme == "Light" ? Colors.White : Color.Parse("#111111"), ColorOf(box.Foreground));
            });
        }
    }
}
