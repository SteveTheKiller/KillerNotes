using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Features.Security;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Edits that could not be saved before an automatic lock: held, off screen, until their own note is back.</summary>
    public sealed class LockedEditsTests
    {
        private NoteNode _shown = Notes.From("<P>Saved line</P>");

        private NoteContent Open => new(() => _shown, note => _shown = note);

        [Fact]
        public void WhatWasTypedLastIsHeldAndLeavesTheScreen()
        {
            var open = Open;
            // Typed after the note was opened, with a picture under it.
            _shown = NoteNode.Create(NodeKind.Section,
                [.. Notes.From("<P>Saved line <B>plus late words</B></P>").Children, NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer))]);
            var held = LockedEdits.Capture(open, 7, "Set list", "db-a", 0);
            Assert.DoesNotContain("line", Notes.Show(_shown));

            _shown = Notes.From("<P>Saved line</P>");   // what the unlock loads
            Assert.True(held.TryRestore(open, 7, "db-a"));
            Assert.Equal("<P>Saved line <B>plus late words</B></P><P><X/></P>", Notes.Show(_shown));
        }

        [Theory]
        [InlineData(8, "db-a")]
        [InlineData(7, "db-b")]
        [InlineData(7, null)]
        public void AnotherNoteOrNotepadGetsNothingAndTheEditsStayHeld(long note, string? database)
        {
            var open = Open;
            var held = LockedEdits.Capture(open, 7, "Set list", "db-a", 0);
            _shown = Notes.From("<P>Somebody else</P>");
            Assert.False(held.TryRestore(open, note, database));
            Assert.Equal("<P>Somebody else</P>", Notes.Show(_shown));

            Assert.True(held.TryRestore(open, 7, "db-a"));
            Assert.Equal("<P>Saved line</P>", Notes.Show(_shown));
        }
    }
}
