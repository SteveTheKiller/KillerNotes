using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The real window: the sidebar and the editor go through OpenNote, so every way of opening a note
    // lands on the same tab, and the rows of notes open in a background tab carry the outline flag.
    [Collection("Application resources")]
    public sealed class NoteTabWindowTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static NoteTabSet Tabs(MainWindow window) => (NoteTabSet)typeof(MainWindow).GetField("_tabs", Any)!.GetValue(window)!;
        private static void Call(MainWindow window, string name, params object[] args) => typeof(MainWindow).GetMethod(name, Any)!.Invoke(window, args);
        private static void Pump(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        private static long[] Ids(MainWindow window) => Tabs(window).Tabs.Select(t => t.NoteId).ToArray();

        private static Note Row(MainWindow window, long id)
            => ((ListBox)window.FindName("NotesList")).Items.OfType<Note>().Single(n => n.Id == id);

        [Fact]
        public void EveryWayOfOpeningANoteSharesOneTabAndTheSidebarMarksTheOpenOnes() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Tab A"), b = NoteStore.Create("Tab B"), c = NoteStore.Create("Tab C");
            Call(window, "RefreshList", false);
            var list = (ListBox)window.FindName("NotesList");
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");

            host.OpenNote(a);
            list.SelectedItem = Row(window, b);   // the sidebar opens a second note in a new tab
            Pump(window);
            host.OpenNote(a);                     // an open note switches to its tab, never a copy
            Pump(window);
            int before = Ids(window).Length;
            list.SelectedItem = Row(window, a);
            Pump(window);

            Assert.Equal(before, Ids(window).Length);
            Assert.Equal(1, Ids(window).Count(id => id == a));
            Assert.Contains(b, Ids(window));
            Assert.Equal(a, Tabs(window).ActiveId);
            Assert.Equal(Visibility.Visible, strip.Visibility);
            Assert.True(Row(window, b).IsOpenInTab);
            Assert.False(Row(window, c).IsOpenInTab);

            // Closing the active tab hands the editor to its neighbour and drops the outline.
            Call(window, "CloseTab", a);
            Pump(window);
            Assert.DoesNotContain(a, Ids(window));
            Assert.Equal(b, Tabs(window).ActiveId);
            Assert.False(Row(window, a).IsOpenInTab);
            Assert.Equal("Tab B", ((TextBox)window.FindName("TitleBox")).Text);
        });

        [Fact]
        public void NotesOpenedBackToBackBeforeTheStripLaysOutEachGetATab() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            // A tab opened this instant has no template yet; reading its face for the chrome must not throw.
            window.Width = 1100; window.Height = 720;
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Quick A"), b = NoteStore.Create("Quick B"), c = NoteStore.Create("Quick C");
            Call(window, "RefreshList", false);
            // One note laid out first, so the floating bar has a width and the seal looks for the tab's face.
            host.OpenNote(a);
            Pump(window);
            Assert.True(((FrameworkElement)window.FindName("FormatBar")).ActualWidth > 0);
            host.OpenNote(b);
            host.OpenNote(c);
            host.OpenNote(b);
            Pump(window);
            Assert.Equal(new[] { a, b, c }, Ids(window));
            Assert.Equal(b, Tabs(window).ActiveId);
        });

        [Fact]
        public void ARestoredStripDropsMissingNotesTakesItsTitlesFromTheDatabaseAndKeepsItsOrder() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            // What a restart does after RestoreTabsForDatabase read the setting (NoteTabSetTests covers
            // the setting itself): the sidebar refresh prunes and names the tabs, then a note opens.
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Restored A"), b = NoteStore.Create("Restored B");
            const long gone = 987654321;
            Tabs(window).Restore(new[] { a, gone, b });
            Call(window, "RefreshList", false);
            Pump(window);
            Assert.DoesNotContain(gone, Ids(window));
            Assert.Equal("Restored A", Tabs(window).Find(a)!.Title);
            Assert.True(Row(window, a).IsOpenInTab);

            host.OpenNote(b);
            Pump(window);
            long[] ids = Ids(window);
            Assert.Equal(1, ids.Count(id => id == b));
            Assert.True(System.Array.IndexOf(ids, a) < System.Array.IndexOf(ids, b), "the saved order holds");
            Assert.Equal(b, Tabs(window).ActiveId);
        });

        [Fact]
        public void TheStripMovesBelowTheCardAndTheCardMakesRoomOnThatSide() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Placed");
            Call(window, "RefreshList", false);
            host.OpenNote(a);
            Pump(window);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            var card = (FrameworkElement)window.FindName("NotePaneFace");
            try
            {
                Call(window, "SetTabPlacement", false);
                Pump(window);
                Assert.Equal(VerticalAlignment.Top, strip.VerticalAlignment);
                Assert.True(card.Margin.Top > strip.Margin.Top + strip.ActualHeight - 4, "the card starts under the strip");

                Call(window, "SetTabPlacement", true);
                Pump(window);
                Assert.Equal(VerticalAlignment.Bottom, strip.VerticalAlignment);
                Assert.True(card.Margin.Bottom > strip.Margin.Bottom + strip.ActualHeight - 4, "the card ends above the strip");
                Assert.True(card.Margin.Top < strip.ActualHeight, "the top gives its room back");
            }
            finally { Call(window, "SetTabPlacement", false); }
        });
    }
}
