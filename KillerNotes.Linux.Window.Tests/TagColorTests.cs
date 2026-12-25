using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    public sealed class TagColorTests
    {
        /// <summary>The Tags window stores the color and has the list read again. A row whose note didn't change stayed as it was,
        /// with the old color.</summary>
        [Fact]
        public Task ATagsNewColorIsInTheNotesList() => RealWindow.Run(real =>
        {
            real.WriteNote("tagged");
            NoteStore.AddTag("rack", "#112233");
            NoteStore.SetNoteTags(real.NoteId, "rack");
            void Refresh() => typeof(MainWindow).GetMethod("RefreshList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, [false]);
            string Color() => ((SolidColorBrush)real.Named<ListBox>("NotesList").Items.OfType<Note>().Single(n => n.Id == real.NoteId).Chips.Single().Background).Color.ToString();
            try
            {
                Refresh();
                Assert.Equal("#ff112233", Color());
                NoteStore.SetTagColor("rack", "#445566");
                Refresh();
                Assert.Equal("#ff445566", Color());
            }
            finally { NoteStore.DeleteTag("rack"); Refresh(); }
        });
    }
}
