using System.Collections.Generic;
using System.Linq;
using System.Windows.Documents;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The caret stored with a note is WPF's count of text symbols. The Linux app counts them
    /// without WPF, so WPF says here what stands at each count.</summary>
    public class NoteSymbolsTests
    {
        [Fact]
        public void EveryCharacterIsWhereWpfCountsIt() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            int checkedCharacters = 0;
            foreach (var stored in NoteCorpus.Build())
            {
                var note = NotePackage.Read(stored.Value);
                var start = NoteCorpus.Load(stored.Value).ContentStart;
                var blocks = NoteTree.BlocksOf(note);
                // Counting starts at the top of the note every time, so a long one is only sampled.
                int step = 1 + blocks.Sum(b => b.Length) / 80, seen = 0;
                for (int b = 0; b < blocks.Count; b++)
                {
                    if (!blocks[b].IsParagraph) continue;
                    string text = NoteInlines.Text(blocks[b].Node);
                    for (int i = 0; i < text.Length; i++)
                    {
                        if (text[i] == NoteInlines.Object || seen++ % step != 0) continue;
                        int symbol = NoteSymbols.Of(note, new NotePosition(b, i));
                        string there = start.GetPositionAtOffset(symbol)?.GetTextInRun(LogicalDirection.Forward) ?? "";
                        checkedCharacters++;
                        if (there.Length == 0 || there[0] != text[i]) { wrong.Add($"{stored.Key} block {b} at {i}, symbol {symbol}"); break; }
                        if (NoteSymbols.At(note, symbol) != new NotePosition(b, i)) { wrong.Add($"{stored.Key} block {b} at {i} comes back as {NoteSymbols.At(note, symbol)}"); break; }
                    }
                }
            }
            Assert.True(checkedCharacters > 1000, "only " + checkedCharacters + " characters were compared");
            Assert.True(wrong.Count == 0, wrong.Count + " differ\n" + string.Join("\n", wrong));
        });

        [Fact]
        public void ACountPastTheEndIsTheEndOfTheNote()
        {
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("one")), NoteNode.Paragraph(NoteNode.Run("two")));
            Assert.Equal(new NotePosition(1, 3), NoteSymbols.At(note, 9999));
            Assert.Equal(default, NoteSymbols.At(note, 0));
            Assert.Equal(2, NoteSymbols.Of(note, default));   // into the paragraph, into the run
        }
    }
}
