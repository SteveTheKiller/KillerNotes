using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Models;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>What the pages take from the rows, tabs and menus they show. A native build reads only what it knows the type of.</summary>
    public sealed class PageBindingTests
    {
        [Fact]
        public Task ATabFollowsItsStrip() => RealWindow.Run(async real =>
        {
            real.WriteNote("one tab");
            real.WriteNote("another tab");
            var strip = real.Find<NoteTabStrip>().Single();
            NoteTabFace? Open() => real.Find<NoteTabFace>().SingleOrDefault(f => f.DataContext is NoteTab { IsActive: true });
            await real.Until(() => strip.IsVisible && Open() != null, "the open note's tab");
            var tab = Open() ?? throw new InvalidOperationException("The open note has no tab.");
            var (min, max, blend, ink) = (strip.TabMin, strip.TabMax, strip.ActiveBlend, strip.ActiveInkBrush);
            try
            {
                Assert.Equal((min, max, blend, ink), (tab.MinWidth, tab.MaxWidth, tab.BlendProgress, tab.InkBrushKey));
                Assert.NotNull(tab.FootEdge);
                Assert.Same(strip.FootEdge, tab.FootEdge);
                Assert.Same(strip.FootShade, tab.FootShade);

                (strip.TabMin, strip.TabMax, strip.ActiveBlend, strip.ActiveInkBrush) = (111, 222, 0.25, "BgFlyout");
                Assert.Equal((111, 222, 0.25, "BgFlyout"), (tab.MinWidth, tab.MaxWidth, tab.BlendProgress, tab.InkBrushKey));
            }
            finally { (strip.TabMin, strip.TabMax, strip.ActiveBlend, strip.ActiveInkBrush) = (min, max, blend, ink); }
        });

        [Fact]
        public Task AColoredNotesTitleKeepsItsColorInTheListOfTabsThatDoNotFit() => RealWindow.Run(real =>
        {
            var tab = new NoteTab(1) { TitleColor = "#123456" };
            var title = NoteTabStrip.OverflowTitle(tab, new Button { Background = Brushes.White });
            Assert.Equal(Color.Parse("#123456"), (title.Foreground as ISolidColorBrush)?.Color);
            tab.TitleColor = "#654321";
            Assert.Equal(Color.Parse("#654321"), (title.Foreground as ISolidColorBrush)?.Color);
        });

        [Fact]
        public Task ARowInTheNotesListIsNamedAfterItsNoteOrGroup() => RealWindow.Run(async real =>
        {
            var list = real.Named<ListBox>("NotesList");
            List<ListBoxItem> Rows() => [.. list.GetRealizedContainers().OfType<ListBoxItem>()];
            await real.Until(() =>
            {
                // Other tests leave notes behind, and only the rows in view are made.
                var items = list.Items.ToList();
                int group = Enumerable.Range(0, Math.Max(0, items.Count - 1)).FirstOrDefault(i => items[i] is GroupHeader && items[i + 1] is Note, -1);
                if (group >= 0) list.ScrollIntoView(group);
                return Rows().Any(r => r.DataContext is GroupHeader) && Rows().Any(r => r.DataContext is Note);
            }, "a group and a note in the list");
            foreach (var row in Rows())
            {
                if (row.DataContext is Note note) Assert.Equal(note.Title, AutomationProperties.GetName(row));
                if (row.DataContext is GroupHeader group) Assert.Equal(group.Name, AutomationProperties.GetName(row));
            }

            // The stripe beside a group wears the group's color, and changes with it.
            var first = Rows().First(r => r.DataContext is GroupHeader);
            var header = first.DataContext as GroupHeader ?? throw new InvalidOperationException("The row lost its group.");
            string was = header.NameColor;
            try
            {
                header.NameColor = "#123456";
                await real.Until(() => first.GetVisualDescendants().OfType<Border>().Any(b => b.Width == 3 && b.IsVisible
                    && b.Background is ISolidColorBrush { Color: var c } && c == Color.Parse("#123456")), "the stripe to take the group's color");
            }
            finally { header.NameColor = was; }
        });

        [Fact]
        public Task ThePreviewPickerFindsItsChoiceByTag() => RealWindow.Run(real =>
        {
            foreach (string name in new[] { "PreviewModeBtn", "PreviewTitleBtn" })
            {
                var picker = real.Named<ComboBox>(name);
                Assert.Equal(3, picker.Items.Count);
                Assert.NotNull(picker.SelectedValue);
                Assert.Equal((picker.SelectedItem as ComboBoxItem)?.Tag, picker.SelectedValue);
            }
        });

        [Fact]
        public Task AThemeMenuRowIsNamedAfterItsHeader() => RealWindow.Run(async real =>
        {
            real.Click(real.Named<Button>("ThemeButton"));
            await real.Until(() => RealWindow.Shown<MenuItem>().Any(), "the theme menu");
            try
            {
                int named = 0;
                foreach (var row in RealWindow.Shown<MenuItem>())
                {
                    if (row.Header is not Control header || AutomationProperties.GetName(header) is not { Length: > 0 } name) continue;
                    Assert.Equal(name, AutomationProperties.GetName(row));
                    named++;
                }
                Assert.True(named > 0, "No row of the theme menu has a header with a name.");
            }
            finally
            {
                real.Press(Key.Escape);
                await real.Until(() => !RealWindow.Shown<MenuItem>().Any(), "the theme menu to close");
            }
        });
    }
}
