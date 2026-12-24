using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>In a notepad with sync, the open note never replaces a text that arrived while it was open. The one in the
    /// editor stays there too.</summary>
    public sealed class ChangedMeanwhileTests
    {
        [Fact]
        public Task ASaveKeepsBothTexts() => RealWindow.Run(real =>
        {
            NoteStore.CreateSyncIds();
            try
            {
                real.WriteNote("mine");
                foreach (string more in new[] { " and more", " again" })
                {
                    real.Press(Key.S, RawInputModifiers.Control);
                    Assert.Equal("Saved", real.Status);
                    real.Type(more);
                }
                var note = NoteStore.GetNote<NoteRecord>(real.NoteId) ?? throw new InvalidOperationException("The note is gone.");
                NoteStore.Save(note.Id, note.Title, NotePackage.Write(MarkdownNote.ToNote("arrived")), "arrived");

                real.Press(Key.S, RawInputModifiers.Control);
                Assert.NotEqual("Saved", real.Status);
                Assert.Equal("arrived", NoteStore.LoadPlain(note.Id));
                Assert.Equal("mine and more again", NoteText.Of(real.Editor.Engine.Note).Trim());
            }
            finally
            {
                NoteStore.RemoveSyncIds();
                real.Press(Key.S, RawInputModifiers.Control);   // so that the next test can leave the note
            }
        });
    }
}
