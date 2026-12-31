using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerFamily.Theming;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note's name on a stroke in its title color: in the list, over the open note and in the open tab.</summary>
    public sealed class NameStrokeTests
    {
        private static readonly string[] Colors = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#9A6AE8", "#E85CA8", "#9A9A9A", "#2B2B2B"];

        private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
        private static NameStroke[] Strokes(Visual inside) => [.. inside.GetVisualDescendants().OfType<NameStroke>().Where(m => m.Ink != null && m.IsEffectivelyVisible)];
        private static Rect In(RealWindow real, Visual c) => new(c.TranslatePoint(new Point(), real.Window)!.Value, c.Bounds.Size);
        private static TextBlock Name(ListBox list, Note note) => list.ContainerFromItem(note)!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "NoteName");

        private static double Contrast(Color a, Color b)
        {
            static double Light(Color c)
            {
                static double One(byte v) { double n = v / 255.0; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
                return .2126 * One(c.R) + .7152 * One(c.G) + .0722 * One(c.B);
            }
            double first = Light(a), second = Light(b);
            return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
        }

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        public Task ANameWithAColorStandsOnAStrokeInItAndNothingMoves(Theme theme) => InList(theme, (real, list, note) =>
        {
            var name = Name(list, note);
            Rect was = In(real, name), row = In(real, list.ContainerFromItem(note)!);
            Assert.Empty(Strokes(list.ContainerFromItem(note)!));
            foreach (string color in Colors)
            {
                note.TitleColor = color;
                real.Settle();
                var stroke = Assert.Single(Strokes(list.ContainerFromItem(note)!));
                Assert.Equal(Color.Parse(color), ColorOf(stroke.Ink));
                var letters = ColorOf(name.Foreground);
                Assert.True(letters == Avalonia.Media.Colors.White || letters == Color.Parse("#111111"), $"{letters}");
                Assert.True(Contrast(letters, Color.Parse(color)) >= Contrast(letters == Avalonia.Media.Colors.White ? Color.Parse("#111111") : Avalonia.Media.Colors.White, Color.Parse(color)));
                Assert.Equal((was, row), (In(real, name), In(real, list.ContainerFromItem(note)!)));
                Rect at = In(real, stroke);
                var snippet = list.ContainerFromItem(note)!.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize == 11 && t.IsEffectivelyVisible && In(real, t).Top > was.Top);
                Assert.True(at.Top >= row.Top && at.Bottom <= In(real, snippet).Top + 2, $"stroke {at}, row {row}, line under it {In(real, snippet)}");
            }
        });

        [Fact]
        public Task Windows98HasLettersInTheColorAndNoStroke() => InList(Theme.SE98, (real, list, note) =>
        {
            note.TitleColor = "#DD504B";
            real.Settle();
            Assert.Empty(Strokes(list.ContainerFromItem(note)!));
            Assert.Contains(ColorOf(Name(list, note).Foreground), new[] { Color.Parse("#DD504B"), Darker(Color.Parse("#DD504B"), ColorOf(Name(list, note).Foreground)) });
        });

        // The converter darkens a color step by step, so it stays redder than it is green or blue.
        private static Color Darker(Color own, Color drawn) => drawn.R <= own.R && drawn.R > drawn.G && drawn.R > drawn.B ? drawn : own;

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        public Task AStrokeInTheSelectionsColorHasARim(Theme theme) => InList(theme, (real, list, note) =>
        {
            var fill = Assert.IsAssignableFrom<IGradientBrush>(KillerFamily.Compat.WpfExtensions.TryFindResource(Application.Current!, "SelectionBg"));
            var same = fill.GradientStops[^1].Color;
            note.TitleColor = $"#{same.R:X2}{same.G:X2}{same.B:X2}";
            real.Settle();
            Assert.Null(Assert.Single(Strokes(list.ContainerFromItem(note)!)).Rim);
            list.SelectedItem = note;
            real.Settle();
            real.Shoot($"name-on-selection-{theme}");
            var stroke = Assert.Single(Strokes(list.ContainerFromItem(note)!));
            Assert.Equal(same, ColorOf(stroke.Ink));
            Assert.True(Contrast(ColorOf(stroke.Rim), same) > 3);
            list.SelectedItem = null;
            real.Settle();
            Assert.Null(Assert.Single(Strokes(list.ContainerFromItem(note)!)).Rim);
        });

        // The list makes only the rows in view and uses them again for other notes.
        [Fact]
        public Task NoRowKeepsTheStrokeOfTheNoteItShowedBefore() => RealWindow.Run(async real =>
        {
            var list = real.Named<ListBox>("NotesList");
            var notes = list.Items.OfType<Note>().ToArray();
            var had = notes.Select(n => n.TitleColor).ToArray();
            try
            {
                for (int i = 0; i < notes.Length; i++) notes[i].TitleColor = i % 3 == 2 ? "" : Colors[i % Colors.Length];
                foreach (int at in new[] { list.ItemCount - 1, 0, list.ItemCount / 2, 0 })
                {
                    list.ScrollIntoView(at);
                    for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                    var rows = list.GetRealizedContainers().Where(c => c.DataContext is Note && c.IsEffectivelyVisible).ToArray();
                    Assert.NotEmpty(rows);
                    foreach (var row in rows)
                    {
                        var note = (Note)row.DataContext!;
                        var strokes = Strokes(row);
                        if (!note.HasTitleColor) { Assert.Empty(strokes); continue; }
                        var stroke = Assert.Single(strokes);
                        Assert.Equal((Color.Parse(note.TitleColor), "note " + note.Id), (ColorOf(stroke.Ink), stroke.Owner));
                    }
                }
            }
            finally
            {
                for (int i = 0; i < notes.Length; i++) notes[i].TitleColor = had[i];
                real.Settle();
            }
        });

        [Fact]
        public Task ALongNamesStrokeEndsWithTheName() => InList(Theme.Dark, (real, list, note) =>
        {
            string was = note.Title;
            try
            {
                note.TitleColor = "#50AEE8";
                note.Title = "A name far too long for the list it is in, so it ends in three dots";
                real.Settle();
                var name = Name(list, note);
                Assert.True(name.TextLayout.TextLines[0].HasCollapsed);
                Rect stroke = In(real, Assert.Single(Strokes(list.ContainerFromItem(note)!))), row = In(real, list.ContainerFromItem(note)!);
                Assert.True(stroke.Right <= row.Right && stroke.Right >= In(real, name).Right, $"stroke {stroke}, name {In(real, name)}, row {row}");
            }
            finally { note.Title = was; }
        });

        [Fact]
        public Task TheOpenNotesTitleHasItsStrokeExceptWhileItIsTyped() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.Dark);
                real.WriteNote("body");
                var box = real.Named<TextBox>("TitleBox");
                real.Click(box);
                real.Type("Colored over the note");
                real.Click(real.Surface);
                var stroke = real.Named<NameOnStroke>("TitleStroke");
                var plain = ColorOf(box.Foreground);
                Rect was = In(real, box);
                Assert.Empty(Strokes(stroke));

                Color_(real, "#E8D44B");
                Assert.Equal(Color.Parse("#E8D44B"), ColorOf(Assert.Single(Strokes(stroke)).Ink));
                // The open tab is filled by one in the same color.
                Assert.Contains(real.Find<MarkerBack>(), m => m.Name == "tabOwnMark" && m.IsEffectivelyVisible && ColorOf(m.Ink as IBrush) == Color.Parse("#E8D44B"));
                Assert.Equal(Color.Parse("#111111"), ColorOf(box.Foreground));
                Assert.Equal(was, In(real, box));
                real.Shoot("title-stroke");

                real.Click(box);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                Assert.Empty(Strokes(stroke));
                Assert.Equal(plain, ColorOf(box.Foreground));
                real.Click(real.Surface);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                Assert.Single(Strokes(stroke));

                ThemeManager.Apply(Theme.SE98);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                Assert.Empty(Strokes(stroke));
                Assert.Equal(Color.Parse("#E8D44B"), ColorOf(box.Foreground));

                ThemeManager.Apply(Theme.Light);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                Assert.Single(Strokes(stroke));
                Color_(real, "");
                Assert.Empty(Strokes(stroke));
            }
            finally { ThemeManager.Apply(previous); real.Settle(); }
        });

        private static void Color_(RealWindow real, string color)
        {
            var notes = (List<Note>)typeof(Shell.MainWindow).GetField("_notes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(real.Window)!;
            typeof(Shell.MainWindow).GetMethod("ApplyTitleColorToNotes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(real.Window, [new List<Note> { notes.First(n => n.Id == real.NoteId) }, color]);
            for (int i = 0; i < 3; i++) real.Settle();
        }

        private static Task InList(Theme theme, Action<RealWindow, ListBox, Note> look) => RealWindow.Run(real =>
        {
            var previous = ThemeManager.Current;
            var list = real.Named<ListBox>("NotesList");
            object? selected = list.SelectedItem;
            var note = list.Items.OfType<Note>().First(n => n.Snippet.Length > 0 && !n.HasTitleColor);
            try
            {
                ThemeManager.Apply(theme);
                list.SelectedItem = null;
                list.ScrollIntoView(note);
                for (int i = 0; i < 3; i++) real.Settle();
                look(real, list, note);
            }
            finally
            {
                note.TitleColor = "";
                list.SelectedItem = selected;
                ThemeManager.Apply(previous);
                real.Settle();
            }
        });
    }
}
