using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>In a notepad with sync, the open note never replaces a text that arrived while it was open. The one in the
    /// editor stays there too.</summary>
    public sealed class ChangedMeanwhileTests
    {
        /// <summary>Or the editor would still have the other text, and the next save would bring it back.</summary>
        [Fact]
        public Task AnUndoneLinkOrConversionIsUndoneInTheOpenNoteToo() => RealWindow.Run(real =>
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Call(string method, params object?[] with) => typeof(MainWindow).GetMethod(method, own)!.Invoke(real.Window, with);
            string Shown() => NoteText.Of(real.Editor.Engine.Note).Trim();

            real.WriteNote("see the rack plan");
            real.Press(Key.S, RawInputModifiers.Control);
            Call("LinkMention", real.NoteId, "rack plan");
            Call("OpenNote", real.NoteId);
            Assert.Equal("see the [[rack plan]]", Shown());
            Call("PerformActionUndo");
            Assert.Equal("see the rack plan", Shown());

            var note = NoteStore.GetNote(real.NoteId)!;
            Call("PushConvertUndo", note, NoteRecord.FormatMarkdown, MarkdownNote.Encode("as *it* was"), "as *it* was");
            var search = real.Named<Avalonia.Controls.TextBox>("SearchBox");
            search.Text = "nothing has this";
            try
            {
                Call("RefreshList", false);
                Call("PerformActionUndo");
                Assert.Equal("as *it* was", Shown());
            }
            finally { search.Text = ""; real.Settle(); }
        });

        /// <summary>The undo loads the open note again, so what no autosave has stored yet has to count as a later edit.</summary>
        [Fact]
        public Task AnUndoneLinkKeepsWhatWasJustTyped() => RealWindow.Run(real =>
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Call(string method, params object?[] with) => typeof(MainWindow).GetMethod(method, own)!.Invoke(real.Window, with);

            real.WriteNote("see the rack plan");
            real.Press(Key.S, RawInputModifiers.Control);
            Call("LinkMention", real.NoteId, "rack plan");
            Call("OpenNote", real.NoteId);
            real.Type("not saved yet ");
            Call("PerformActionUndo");

            Assert.Contains("not saved yet", NoteText.Of(real.Editor.Engine.Note));
            real.Press(Key.S, RawInputModifiers.Control);
            Assert.Contains("not saved yet", NoteStore.LoadPlain(real.NoteId));

            // The same for a title, in a note whose text is as the link left it.
            real.WriteNote("see the rack plan");
            real.Press(Key.S, RawInputModifiers.Control);
            Call("LinkMention", real.NoteId, "rack plan");
            Assert.Contains("[[", NoteStore.LoadPlain(real.NoteId));
            Call("OpenNote", real.NoteId);
            var title = real.Named<Avalonia.Controls.TextBox>("TitleBox");
            title.Text = "typed a moment ago";
            real.Settle();
            Call("PerformActionUndo");
            Assert.Equal("typed a moment ago", title.Text);
            Assert.Equal("typed a moment ago", NoteStore.GetNote(real.NoteId)!.Title);
        });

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
