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

                NoteStore.SetNoteTags(note.Id, "gear");

                // What was typed goes on in a note of its own, and the editor doesn't even blink.
                real.Press(Key.S, RawInputModifiers.Control);
                Assert.Equal("Saved", real.Status);
                Assert.Equal("arrived", NoteStore.LoadPlain(note.Id));
                Assert.NotEqual(note.Id, real.NoteId);
                Assert.Equal("mine and more again", NoteText.Of(real.Editor.Engine.Note).Trim());
                Assert.Equal("mine and more again", NoteStore.LoadPlain(real.NoteId).Trim());
                Assert.Equal("gear", NoteStore.GetNote<NoteRecord>(real.NoteId)?.Tags);
                real.Type("!");
                real.Press(Key.S, RawInputModifiers.Control);
                Assert.Equal("Saved", real.Status);
                Assert.Equal("mine and more again!", NoteStore.LoadPlain(real.NoteId).Trim());
                Assert.Equal("arrived", NoteStore.LoadPlain(note.Id));
            }
            finally
            {
                NoteStore.RemoveSyncIds();
                real.Press(Key.S, RawInputModifiers.Control);   // so that the next test can leave the note
            }
        });
    }
}
