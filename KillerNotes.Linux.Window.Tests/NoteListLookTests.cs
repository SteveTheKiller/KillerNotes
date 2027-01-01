using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The rows of the note list, in the window file that Windows and Linux share.</summary>
    public sealed class NoteListLookTests
    {
        [Theory]
        [InlineData(Theme.Dark, 0)]
        [InlineData(Theme.Light, 0)]
        [InlineData(Theme.TrashPolka, 0)]
        [InlineData(Theme.SE98, 1.5)]
        public Task TheColoredLinesBesideGroupsHaveSquareEnds(Theme theme, double round) => RealWindow.Run(real =>
        {
            In(theme, real, list =>
            {
                // A group's first row, and the last one of a nested group, where the lines of both end.
                foreach (object row in new object[] { list.Items.OfType<GroupHeader>().First(g => g.Path.Length > 0), list.Items.OfType<Note>().First(n => n.Rails.Any(r => r.IsLast)) })
                {
                    list.ScrollIntoView(row);
                    real.Settle();
                    real.Shoot($"group-lines-{theme}-{row.GetType().Name}");
                    var ends = list.ContainerFromItem(row)!.GetVisualDescendants().OfType<Avalonia.Controls.Border>()
                        .Where(b => b.Width == 3 && b.IsEffectivelyVisible && b.DataContext is not GroupRail { IsLast: false }).ToArray();
                    Assert.True(ends.Length >= (row is Note ? 2 : 1), $"{ends.Length} lines end at {row}");
                    Assert.All(ends, b => Assert.Equal(round, new[] { b.CornerRadius.TopLeft, b.CornerRadius.TopRight, b.CornerRadius.BottomLeft, b.CornerRadius.BottomRight }.Max()));
                }
            });
        });

        // The words under the title are the selection's text color, a little fainter. The title is near black or white on its
        // stroke, and in 98SE, which has none, the selection's text color.
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        [InlineData(Theme.SE98)]
        public Task TheSelectedNotesTitleIsTheStrongestTextInItsRow(Theme theme) => RealWindow.Run(real =>
        {
            In(theme, real, list =>
            {
                var note = list.Items.OfType<Note>().First(n => !n.HasTitleColor && n.Snippet.Length > 0);
                list.SelectedItem = note;
                list.ScrollIntoView(note);
                real.Settle();
                real.Shoot($"selected-title-{theme}");
                var words = list.ContainerFromItem(note)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToArray();
                var title = words.Single(t => t.FontSize == 15);
                Assert.True(KillerFamily.Compat.WpfExtensions.TryFindResource(Application.Current!, "SelectionFg") is ISolidColorBrush);
                var strongest = (ISolidColorBrush)KillerFamily.Compat.WpfExtensions.TryFindResource(Application.Current!, "SelectionFg")!;
                Assert.Equal(1, title.Opacity);
                if (theme != Theme.SE98)
                {
                    // The stroke of a plain name is dark in Light and light in the others.
                    Assert.Equal(theme == Theme.Light ? Avalonia.Media.Colors.White : Avalonia.Media.Color.Parse("#111111"), ((ISolidColorBrush)title.Foreground!).Color);
                    return;
                }
                Assert.Equal(strongest.Color, ((ISolidColorBrush)title.Foreground!).Color);

                // One with a color of its own keeps it, as far as that can be read there.
                note.TitleColor = "#22BB56";
                real.Settle();
                var own = ((ISolidColorBrush)title.Foreground!).Color;
                note.TitleColor = "";
                real.Settle();
                Assert.NotEqual(strongest.Color, own);
                Assert.Equal(strongest.Color, ((ISolidColorBrush)title.Foreground!).Color);
            });
        });

        // A theme or one of its colors can name a color for lists that are panes of their own, as Delirium's teal does. The notes
        // have none: the window behind them shows, with its color and its grain.
        [Theory]
        [InlineData(Accent.Red)]
        [InlineData(Accent.Teal)]
        public Task OnlyIn98SeTheNotesHaveAColorBehindThem(Accent accent) => RealWindow.Run(real =>
        {
            foreach (Theme theme in System.Enum.GetValues(typeof(Theme)))
            {
                var colors = new System.Windows.ResourceDictionary { ["ListPaneBrush"] = new SolidColorBrush(Avalonia.Media.Color.Parse("#303638")) };
                ThemeManager.AppTokens!(colors, theme, accent);
                Assert.Equal((theme, theme == Theme.SE98 ? Avalonia.Media.Colors.White : Avalonia.Media.Color.Parse("#00ffffff")), (theme, ((ISolidColorBrush)colors["ListPaneBrush"]!).Color));
                In(theme, real, list => Assert.Equal((theme, theme != Theme.SE98), (theme, list.Background is ISolidColorBrush { Color.A: 0 })));
            }
        });

        private static void In(Theme theme, RealWindow real, System.Action<ListBox> look)
        {
            var previous = ThemeManager.Current;
            var list = real.Named<ListBox>("NotesList");
            object? selected = list.SelectedItem;
            try { ThemeManager.Apply(theme); real.Settle(); look(list); }
            finally { list.SelectedItem = selected; ThemeManager.Apply(previous); real.Settle(); }
        }
    }
}
