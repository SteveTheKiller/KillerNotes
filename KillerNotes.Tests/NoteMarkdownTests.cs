using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Converting a note to markdown has to give the same file on Windows, which reads it with WPF, and
    /// on Linux, which does not.</summary>
    public class NoteMarkdownTests
    {
        [Fact]
        public void EveryNoteOfTheCorpusGivesTheSameMarkdownAndLosses() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (var note in NoteCorpus.Build()) Compare(note.Key, note.Value, wrong);
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
        });

        [Fact]
        public void FormattingInsideFormattingGivesTheSameMarkdown() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            var bold = new Bold(new Run("bold "));
            bold.Inlines.Add(new Italic(new Run(" and italic ")));
            bold.Inlines.Add(new Run("end"));
            var struck = new Span(new Run("gone")) { TextDecorations = TextDecorations.Strikethrough };
            struck.Inlines.Add(new Bold(new Run(" loud")));
            var line = new Paragraph(new Run("# not a heading, 2 * 3, snake_case, [[Other note]] and [x] "));
            line.Inlines.Add(bold);
            line.Inlines.Add(new Run("   ") { FontWeight = FontWeights.Bold });
            line.Inlines.Add(struck);
            line.Inlines.Add(new LineBreak());
            line.Inlines.Add(new Run("- second line") { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new Hyperlink(new Run("docs")) { NavigateUri = new Uri("https://example.com/a b") });
            line.Inlines.Add(new Hyperlink(new Run("share")) { NavigateUri = new Uri("file://host/x") });
            Compare("inlines", NoteCorpus.Save(new FlowDocument(line)), wrong);

            var numbers = new List { MarkerStyle = TextMarkerStyle.Decimal, StartIndex = 4 };
            numbers.ListItems.Add(new ListItem(new Paragraph(new Run("☐ open"))));
            numbers.ListItems.Add(new ListItem(new Paragraph(new Run("plain"))));
            var inside = new List { MarkerStyle = TextMarkerStyle.Disc };
            inside.ListItems.Add(new ListItem(new Paragraph(new Run("☑ done"))));
            inside.ListItems.Add(new ListItem(new Paragraph(new Run("under"))));
            numbers.ListItems.LastListItem!.Blocks.Add(inside);
            Compare("lists", NoteCorpus.Save(new FlowDocument(numbers)), wrong);

            foreach (string source in new[]
            {
                "# One\n\n## Two\n\n### Three\n\n#### Four\n\ntext", "- [ ] a\n  - [x] b\n    - [ ] c\n- [x] d", "> quote\n>\n> - item\n>\n> > deeper",
                "a\n\n---\n\nb", "| a | b |\n|---|---|\n| **1** | 2 |", "***both*** and `code` and ~~old~~", "```\nx = 1\n# y\n```",
            })
                Compare(source, NoteCorpus.Save(MarkdownConvert.ToDocument(source, 13, tables: true)), wrong);
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
        });

        private static void Compare(string name, byte[] blob, List<string> wrong)
        {
            var document = NoteCorpus.Load(blob);
            var note = NotePackage.Read(blob);
            string want = MarkdownConvert.FromDocument(document), got = NoteMarkdown.Of(note);
            if (want != got)
            {
                string[] a = want.Split('\n'), b = got.Split('\n');
                int at = Enumerable.Range(0, Math.Max(a.Length, b.Length)).First(i => i >= a.Length || i >= b.Length || a[i] != b[i]);
                wrong.Add($"{name}, line {at}\n  want {(at < a.Length ? a[at] : "(end)")}\n  got  {(at < b.Length ? b[at] : "(end)")}");
            }
            var losses = MarkdownConvert.Losses(document);
            if (!losses.SequenceEqual(NoteMarkdown.Losses(note)))
                wrong.Add($"{name} loses {string.Join(", ", losses)} and not {string.Join(", ", NoteMarkdown.Losses(note))}");
        }
    }
}
