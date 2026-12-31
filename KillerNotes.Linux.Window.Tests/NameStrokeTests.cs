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
    /// <summary>The names of notes and groups on a stroke in their color or in gray: in the list, over the open note and in the open tab.</summary>
    public sealed class NameStrokeTests
    {
        private static readonly string[] Colors = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#9A6AE8", "#E85CA8", "#9A9A9A"];
        private static readonly Color White = Avalonia.Media.Colors.White, NearBlack = Color.Parse("#111111");

        private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
        private static object? Theme_(string key) => KillerFamily.Compat.WpfExtensions.TryFindResource(Application.Current!, key);
        private static Color Gray => ColorOf(Theme_("PlainStrokeBrush") as IBrush);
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

        private static void BestLetters(TextBlock name, NameStroke stroke)
        {
            Color letters = ColorOf(name.Foreground), ink = ColorOf(stroke.Ink);
            Assert.True(letters == White || letters == NearBlack, $"{letters}");
            Assert.True(Contrast(letters, ink) >= Contrast(letters == White ? NearBlack : White, ink), $"{letters} on {ink}");
        }

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        [InlineData(Theme.Greed)]
        public Task EveryNameStandsOnAStrokeInItsColorOrInGrayAndNothingMoves(Theme theme) => InList(theme, (real, list, note) =>
        {
            var name = Name(list, note);
            Rect was = In(real, name), row = In(real, list.ContainerFromItem(note)!);
            var gray = Assert.Single(Strokes(list.ContainerFromItem(note)!));
            Assert.Equal(Gray, ColorOf(gray.Ink));
            Assert.True(Gray.R == Gray.G && Gray.G == Gray.B, $"{Gray}");
            BestLetters(name, gray);
            foreach (string color in Colors)
            {
                note.TitleColor = color;
                real.Settle();
                var stroke = Assert.Single(Strokes(list.ContainerFromItem(note)!));
                Assert.Equal(Color.Parse(color), ColorOf(stroke.Ink));
                BestLetters(name, stroke);
                Assert.Equal((was, row), (In(real, name), In(real, list.ContainerFromItem(note)!)));
                Rect at = In(real, stroke);
                var snippet = list.ContainerFromItem(note)!.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize == 11 && t.IsEffectivelyVisible && In(real, t).Top > was.Top);
                Assert.True(at.Top >= row.Top && at.Bottom <= In(real, snippet).Top + 2, $"stroke {at}, row {row}, line under it {In(real, snippet)}");
            }
        });

        [Fact]
        public Task Windows98HasLettersInTheColorAndNoStroke() => InList(Theme.SE98, (real, list, note) =>
        {
            Assert.Empty(Strokes(list));
            Assert.Equal(ColorOf(Theme_("TextBrush") as IBrush), ColorOf(Name(list, note).Foreground));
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
        [InlineData(Theme.Greed)]
        public Task AStrokeInTheSelectionsColorTakesAnotherShadeWhileItIsSelected(Theme theme) => InList(theme, (real, list, note) =>
        {
            var fill = Assert.IsAssignableFrom<IGradientBrush>(Theme_("SelectionBg"));
            var same = fill.GradientStops[^1].Color;
            note.TitleColor = $"#{same.R:X2}{same.G:X2}{same.B:X2}";
            real.Settle();
            var before = ColorOf(Assert.Single(Strokes(list.ContainerFromItem(note)!)).Ink);
            list.SelectedItem = note;
            real.Settle();
            real.Shoot($"name-on-selection-{theme}");
            var stroke = Assert.Single(Strokes(list.ContainerFromItem(note)!));
            foreach (var stop in fill.GradientStops) Assert.True(Contrast(ColorOf(stroke.Ink), stop.Color) >= 1.5, $"{ColorOf(stroke.Ink)} on {stop.Color}");
            BestLetters(Name(list, note), stroke);
            list.SelectedItem = null;
            real.Settle();
            Assert.Equal(before, ColorOf(Assert.Single(Strokes(list.ContainerFromItem(note)!)).Ink));
        });

        [Theory]
        [InlineData(Theme.Dark, "#2B2B2B")]
        [InlineData(Theme.Light, "#D4D4D4")]
        public Task AStrokeInThePagesColorTakesAnotherShade(Theme theme, string color) => InList(theme, (real, list, note) =>
        {
            note.TitleColor = color;
            real.Settle();
            var stroke = Assert.Single(Strokes(list.ContainerFromItem(note)!));
            Assert.True(Contrast(ColorOf(stroke.Ink), ColorOf(Theme_("BackgroundBrush") as IBrush)) >= 1.5, $"{ColorOf(stroke.Ink)}");
            BestLetters(Name(list, note), stroke);
        });

        [Fact]
        public Task ANameNobodyHasTypedYetHasNoStroke() => InList(Theme.Dark, (real, list, note) =>
        {
            string was = note.Title;
            try
            {
                note.Title = LocaleManager.Loc("Str_Untitled");
                real.Settle();
                Assert.Empty(Strokes(list.ContainerFromItem(note)!));
                Assert.Equal(ColorOf(Theme_("TextBrush") as IBrush), ColorOf(Name(list, note).Foreground));
                note.Title = "Typed";
                real.Settle();
                Assert.Single(Strokes(list.ContainerFromItem(note)!));
            }
            finally { note.Title = was; }
        });

        // A group and the first note in it often have the same color.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public Task AGroupsNameIsLargerOnItsStrokeAndClearOfEverythingAroundIt(int density) => RealWindow.Run(async real =>
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var field = typeof(Shell.MainWindow).GetField("_density", Any)!;
            var (previous, dense) = (ThemeManager.Current, field.GetValue(real.Window));
            var list = real.Named<ListBox>("NotesList");
            string outer = "Stroke outer", inner = outer + NoteStore.GroupSep + "Stroke inner";
            long id = NoteStore.Create("In the group");
            async Task Look(Theme theme)
            {
                ThemeManager.Apply(theme);
                typeof(Shell.MainWindow).GetMethod("RefreshList", Any)!.Invoke(real.Window, [false]);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
                list.ScrollIntoView(list.Items.OfType<Note>().First(n => n.Id == id));
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); }
            }
            Control Row(string group) => list.ContainerFromItem(list.Items.OfType<GroupHeader>().First(g => g.Path == group))!;
            try
            {
                NoteStore.AddGroup(outer);
                NoteStore.AddGroup(inner, outer);
                NoteStore.SetGroupColor(inner, "#2BB6A3");
                NoteStore.SetNoteGroup(id, inner);
                NoteStore.SetTitleColor(id, "#2BB6A3");
                field.SetValue(real.Window, density);
                await Look(Theme.SE98);
                Assert.Empty(Strokes(list));
                TextBlock Text(Control row) => row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "GroupNameText");
                double size = Text(Row(inner)).FontSize;
                await Look(Theme.Dark);
                real.Shoot($"group-strokes-{density}");
                Control outerRow = Row(outer), innerRow = Row(inner), noteRow = list.ContainerFromItem(list.Items.OfType<Note>().First(n => n.Id == id))!;
                NameStroke first = Assert.Single(Strokes(outerRow)), second = Assert.Single(Strokes(innerRow)), note = Assert.Single(Strokes(noteRow));
                Assert.Equal((Gray, Color.Parse("#2BB6A3")), (ColorOf(first.Ink), ColorOf(second.Ink)));
                Assert.Equal(size * 1.14, Text(innerRow).FontSize, 3);
                Assert.Equal(outerRow.Bounds.Height, innerRow.Bounds.Height);
                Assert.True(In(real, second).Top - In(real, first).Bottom >= 3.9, $"{In(real, first)} and {In(real, second)}");
                Assert.True(In(real, note).Top - In(real, second).Bottom >= 3.9, $"{In(real, second)} and {In(real, note)}");
                var arrow = innerRow.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize == 9);
                var count = innerRow.GetVisualDescendants().OfType<Border>().Single(b => b.Child is TextBlock { FontSize: 10 });
                Assert.True(In(real, arrow).Right <= In(real, second).Left && In(real, count).Left >= In(real, second).Right + 4, $"arrow {In(real, arrow)}, stroke {In(real, second)}, count {In(real, count)}");
                Assert.Equal(default, count.CornerRadius);
            }
            finally
            {
                NoteStore.DeleteForever(id);
                NoteStore.DeleteGroup(inner);
                NoteStore.DeleteGroup(outer);
                field.SetValue(real.Window, dense);
                await Look_(real, previous);
            }
        });

        private static async Task Look_(RealWindow real, Theme theme)
        {
            ThemeManager.Apply(theme);
            typeof(Shell.MainWindow).GetMethod("RefreshList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, [false]);
            for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(10); }
        }

        // The list makes only the rows in view and uses them again for other notes.
        [Fact]
        public Task NoRowKeepsTheStrokeOfTheNoteItShowedBefore() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            var list = real.Named<ListBox>("NotesList");
            var notes = list.Items.OfType<Note>().ToArray();
            var had = notes.Select(n => n.TitleColor).ToArray();
            object? selected = list.SelectedItem;
            try
            {
                ThemeManager.Apply(Theme.Dark);
                list.SelectedItem = null;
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
                        if (note.IsUnnamed && !note.HasTitleColor) { Assert.Empty(Strokes(row)); continue; }
                        var stroke = Assert.Single(Strokes(row));
                        Assert.Equal((note.HasTitleColor ? Color.Parse(note.TitleColor) : Gray, "note " + note.Id), (ColorOf(stroke.Ink), stroke.Owner));
                    }
                }
            }
            finally
            {
                for (int i = 0; i < notes.Length; i++) notes[i].TitleColor = had[i];
                list.SelectedItem = selected;
                ThemeManager.Apply(previous);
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
            async Task Settle() { for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(10); } }
            try
            {
                ThemeManager.Apply(Theme.Dark);
                real.WriteNote("body");
                var box = real.Named<TextBox>("TitleBox");
                var stroke = real.Named<NameOnStroke>("TitleStroke");
                real.Click(real.Surface);
                await Settle();
                var plain = ColorOf(Theme_("TextBrush") as IBrush);
                box.Text = LocaleManager.Loc("Str_Untitled");
                await Settle();
                Assert.Empty(Strokes(stroke));
                Assert.Equal(plain, ColorOf(box.Foreground));

                real.Click(box);
                real.Type("Colored over the note");
                Assert.Empty(Strokes(stroke));
                real.Click(real.Surface);
                await Settle();
                Assert.Equal(Gray, ColorOf(Assert.Single(Strokes(stroke)).Ink));
                Assert.Equal(NearBlack, ColorOf(box.Foreground));
                Rect was = In(real, box);

                Color_(real, "#E8D44B");
                Assert.Equal(Color.Parse("#E8D44B"), ColorOf(Assert.Single(Strokes(stroke)).Ink));
                // The open tab is filled by one in the same color.
                Assert.Contains(real.Find<MarkerBack>(), m => m.Name == "tabOwnMark" && m.IsEffectivelyVisible && ColorOf(m.Ink as IBrush) == Color.Parse("#E8D44B"));
                Assert.Equal(NearBlack, ColorOf(box.Foreground));
                Assert.Equal(was, In(real, box));
                real.Shoot("title-stroke");

                real.Click(box);
                await Settle();
                Assert.Empty(Strokes(stroke));
                Assert.Equal(plain, ColorOf(box.Foreground));
                real.Click(real.Surface);
                await Settle();
                Assert.Single(Strokes(stroke));

                ThemeManager.Apply(Theme.SE98);
                await Settle();
                Assert.Empty(Strokes(stroke));
                Assert.Equal(Color.Parse("#E8D44B"), ColorOf(box.Foreground));

                ThemeManager.Apply(Theme.Light);
                await Settle();
                Assert.Single(Strokes(stroke));
                Color_(real, "");
                Assert.Equal(Gray, ColorOf(Assert.Single(Strokes(stroke)).Ink));
                Assert.Equal(White, ColorOf(box.Foreground));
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
            var note = list.Items.OfType<Note>().First(n => n.Snippet.Length > 0 && !n.HasTitleColor && !n.IsUnnamed);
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
