using System.Linq;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Library search and wikilink resolution ignore case for every script, not only ASCII, and
    /// treat a precomposed accent and the same letter plus a combining accent as equal. Casing is
    /// the invariant culture's (no Turkish dotless-i rule), the same folding in-note Find uses.
    /// </summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class UnicodeSearchTests
    {
        [Theory]
        [InlineData("CAFÉ AU LAIT", "café")]
        [InlineData("ΩMEGA plan", "ωmega")]
        [InlineData("ПРИВЕТ мир", "привет")]
        [InlineData("Café decomposed", "CAFÉ")]
        [InlineData("café composed", "café")]
        [InlineData("plain ascii", "ASCII")]
        [InlineData("Σίσυφος", "ΣΊΣΥΦΟΣ")]
        [InlineData("ΣΊΣΥΦΟΣ", "σίσυφος")]
        public void TitlesMatchAcrossCaseAndComposition(string title, string query)
        {
            using var store = new TempStore();
            long id = NoteStore.Create(title);
            NoteStore.Create("unrelated");
            Assert.Equal(id, Assert.Single(NoteStore.List(query)).Id);
        }

        [Fact]
        public void BodyAndTagsMatchAndEveryWordMustAppear()
        {
            using var store = new TempStore();
            long body = NoteStore.Create("one");
            NoteStore.Save(body, "one", new byte[] { 1 }, "Notes about ÄRGER and ZÜRICH");
            long tagged = NoteStore.Create("two");
            NoteStore.SetNoteTags(tagged, "Ελλάδα");

            Assert.Equal(body, Assert.Single(NoteStore.List("ärger zürich")).Id);
            Assert.Empty(NoteStore.List("ärger missing"));
            Assert.Equal(tagged, Assert.Single(NoteStore.List("ΕΛΛΆΔΑ")).Id);
        }

        [Fact]
        public void SearchStaysRightWhenAnOlderVersionChangesANote()
        {
            using var store = new TempStore();
            long id = NoteStore.Create("n");
            NoteStore.Save(id, "n", new byte[] { 1 }, "first ZÜRICH");
            Assert.Single(NoteStore.List("zürich"));

            // An older KillerNotes has no fold triggers: it changes the text and the stamp only.
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = store.DbPath, Pooling = false }.ConnectionString))
            {
                raw.Open();
                using var cmd = raw.CreateCommand();
                cmd.CommandText = "UPDATE notes SET plain = 'now GENÈVE', modified = '2099-01-01 00:00:00' WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            Assert.Single(NoteStore.List("genève"));
            Assert.Empty(NoteStore.List("zürich"));
        }

        [Theory]
        [InlineData("ο Σίσυφος εδώ", 7)]
        [InlineData("ο Σίσυφος εδώ", 8)]   // the accent typed apart from its letter
        public void FindInANoteMatchesTheGreekFinalSigma(string text, int length) =>
            Assert.Equal((2, length), Assert.Single(TextFold.FindAll(text, "ΣΊΣΥΦΟΣ")));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BodiesAnOlderVersionIndexedAreFoundByTheCurrentRule(bool reopened)
        {
            using var store = new TempStore();
            long id = NoteStore.Create("n");
            NoteStore.Save(id, "n", new byte[] { 1 }, "ο Σίσυφος");

            // What 1.8.2 stores for this body: the final sigma left in lower case, stamped with
            // the note's own modified time.
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = store.DbPath, Pooling = false }.ConnectionString))
            {
                raw.Open();
                using var cmd = raw.CreateCommand();
                cmd.CommandText = "INSERT OR REPLACE INTO note_fold(id, modified, plain_fold) SELECT id, modified, 'Ο ΣΊΣΥΦΟς' FROM notes WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            if (reopened) { NoteStore.Close(); NoteStore.Open(); }

            Assert.Equal(id, Assert.Single(NoteStore.List("ΣΊΣΥΦΟΣ")).Id);
            Assert.Equal(id, Assert.Single(NoteStore.List("σίσυφος")).Id);
            Assert.Equal(id, Assert.Single(NoteStore.UnlinkedMentions("ΣΊΣΥΦΟΣ")).Id);
        }

        [Fact]
        public void LinkResolutionFollowsRenamesFromAnyConnection()
        {
            using var store = new TempStore();
            long id = NoteStore.Create("Before");
            Assert.Equal(id, NoteStore.ResolveTitle("before"));

            NoteStore.Save(id, "Après", new byte[] { 1 }, "");
            Assert.Equal(-1, NoteStore.ResolveTitle("before"));
            Assert.Equal(id, NoteStore.ResolveTitle("APRÈS"));

            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = store.DbPath, Pooling = false }.ConnectionString))
            {
                raw.Open();
                using var cmd = raw.CreateCommand();
                cmd.CommandText = "UPDATE notes SET title = 'Elsewhere' WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            Assert.Equal(-1, NoteStore.ResolveTitle("après"));
            Assert.Equal(id, NoteStore.ResolveTitle("ELSEWHERE"));

            NoteStore.Trash(id);
            Assert.Equal(-1, NoteStore.ResolveTitle("elsewhere"));
        }

        [Fact]
        public void WikilinksResolveAcrossCase()
        {
            using var store = new TempStore();
            long target = NoteStore.Create("Ünïcode Ωmega");
            long source = NoteStore.Create("source");
            NoteStore.SetLinks(source, WikiLinks.Parse("[[ünïcode ωMEGA]]"));

            Assert.Equal(target, Assert.Single(NoteStore.OutgoingLinks(source)).Id);
            Assert.Contains(NoteStore.Backlinks("ÜNÏCODE ΩMEGA"), b => b.Id == source);
        }
    }
}
