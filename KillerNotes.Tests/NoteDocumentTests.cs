using System.Collections.Generic;
using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The engine's own note document against WPF. Both read the same stored notes, so WPF says what
    /// each one holds and the engine has to agree.
    /// </summary>
    public class NoteDocumentTests
    {
        [Fact]
        public void EveryNoteIsWrittenBackExactlyAsWpfWroteIt() => Sta.Run(() =>
        {
            var notes = NoteCorpus.Build();
            Assert.True(notes.Count > 50, "only " + notes.Count + " notes were built");
            var wrong = new List<string>();
            foreach (var note in notes)
            {
                byte[] written = NotePackage.Write(NotePackage.Read(note.Value));
                if (NoteCorpus.Xaml(written) != NoteCorpus.Xaml(note.Value)) wrong.Add(note.Key + " is different XAML");
                // Loaded and saved again by WPF, which also decodes every picture.
                if (NoteCorpus.Xaml(NoteCorpus.Save(NoteCorpus.Load(written))) != NoteCorpus.Xaml(NoteCorpus.Save(NoteCorpus.Load(note.Value))))
                    wrong.Add(note.Key + " loads differently");
            }
            Assert.Empty(wrong);
        });

        /// <summary>Search, snippets and wikilinks all come from this text, and the first save of a
        /// note replaces what WPF stored. Any difference would change them without anyone typing.</summary>
        [Fact]
        public void EveryNoteReadsAsTheSameTextWpfSearches() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (var note in NoteCorpus.Build())
            {
                string want = NoteCorpus.Text(NoteCorpus.Load(note.Value)), got = NoteText.Of(NotePackage.Read(note.Value));
                if (want == got) continue;
                int at = 0;
                while (at < want.Length && at < got.Length && want[at] == got[at]) at++;
                wrong.Add($"{note.Key} at {at}: want {Around(want, at)} got {Around(got, at)}");
            }
            Assert.True(wrong.Count == 0, wrong.Count + " differ\n" + string.Join("\n", wrong));
        });

        private static string Around(string s, int at)
        {
            int from = System.Math.Max(0, at - 30);
            return "\"" + s.Substring(from, System.Math.Min(60, s.Length - from)).Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
        }
    }
}
