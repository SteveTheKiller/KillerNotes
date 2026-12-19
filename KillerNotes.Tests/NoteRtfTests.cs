using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Rich Text on Linux, which has no WPF to read and write it. Both directions are held to WPF's own.</summary>
    public class NoteRtfTests
    {
        private static NoteNode Read(string rtf) => NoteRtf.Read(Encoding.ASCII.GetBytes(rtf));
        private static FlowDocument InWpf(NoteNode note) => NoteCorpus.Load(NotePackage.Write(note));

        private static byte[] Write(NoteNode note)
        {
            using var file = new MemoryStream();
            NoteRtf.Write(note, file);
            return file.ToArray();
        }

        private static byte[] WpfWrites(FlowDocument document)
        {
            using var file = new MemoryStream();
            new TextRange(document.ContentStart, document.ContentEnd).Save(file, DataFormats.Rtf);
            return file.ToArray();
        }

        private static FlowDocument WpfReads(byte[] rtf)
        {
            var document = new FlowDocument();
            using var file = new MemoryStream(rtf);
            new TextRange(document.ContentStart, document.ContentEnd).Load(file, DataFormats.Rtf);
            return document;
        }

        /// <summary>A document's blocks and its text with what the letters look like, one line for each block.</summary>
        private static string Show(FlowDocument document)
        {
            var lines = new List<string>();
            Blocks(document.Blocks, "");
            while (lines.Count > 0 && lines[lines.Count - 1] == "P ") lines.RemoveAt(lines.Count - 1);
            return string.Join("\n", lines);

            void Blocks(IEnumerable<Block> blocks, string inside)
            {
                foreach (var block in blocks)
                    switch (block)
                    {
                        case Paragraph p: lines.Add(inside + "P " + string.Concat(Pieces(p.Inlines))); break;
                        case List l: foreach (var item in l.ListItems) Blocks(item.Blocks, inside + (item == l.ListItems.FirstListItem ? l.MarkerStyle + " " : ". ")); break;
                        case Section s: Blocks(s.Blocks, inside); break;
                        case Table t:
                            foreach (var row in t.RowGroups.SelectMany(g => g.Rows))
                                foreach (var cell in row.Cells)
                                    Blocks(cell.Blocks, inside + $"cell{(cell.ColumnSpan > 1 ? " wide" + cell.ColumnSpan : "")}{(cell.RowSpan > 1 ? " tall" + cell.RowSpan : "")} ");
                            break;
                        default: lines.Add(inside + "picture"); break;
                    }
            }

            static IEnumerable<string> Pieces(InlineCollection inlines)
            {
                string look = "", text = "";
                foreach (var (letters, its) in Runs(inlines, "", false, false))
                {
                    if (its != look && text.Length > 0) { yield return look + "'" + text + "'"; text = ""; }
                    (look, text) = (its, text + letters);
                }
                if (text.Length > 0) yield return look + "'" + text + "'";
            }

            static IEnumerable<(string, string)> Runs(InlineCollection inlines, string link, bool under, bool strike)
            {
                foreach (var inline in inlines)
                {
                    bool u = under || link.Length == 0 && inline is not Hyperlink && Has(inline, TextDecorationLocation.Underline), s = strike || Has(inline, TextDecorationLocation.Strikethrough);
                    switch (inline)
                    {
                        case Run r:
                            string look = (r.FontWeight.ToOpenTypeWeight() >= 600 ? "b" : "") + (r.FontStyle == FontStyles.Italic ? "i" : "") + (u && link.Length == 0 ? "u" : "") + (s ? "s" : "") + link;
                            if (r.Text.Length > 0) yield return (r.Text, look);
                            break;
                        case LineBreak: yield return ("|", ""); break;
                        case InlineUIContainer: yield return ("#", ""); break;
                        case Span span:
                            string to = span is Hyperlink { NavigateUri: { } uri } ? "<" + uri.AbsoluteUri + ">" : link;
                            foreach (var run in Runs(span.Inlines, to, u, s)) yield return run;
                            break;
                    }
                }
            }

            static bool Has(Inline inline, TextDecorationLocation at) => inline.TextDecorations?.Any(d => d.Location == at) == true;
        }

        private static void AllAlike(Func<byte[], (FlowDocument Want, FlowDocument Got)> both)
        {
            var wrong = new List<string>();
            foreach (var note in NoteCorpus.Build().Where(n => n.Key != "long"))
            {
                var (want, got) = both(note.Value);
                string[] a = Show(want).Split('\n'), b = Show(got).Split('\n');
                // A table inside a table becomes lines of the cell it was in, and an item with nothing but a list in it
                // becomes that list, so of the note that has them only the words count.
                if (note.Key.EndsWith("odd", StringComparison.Ordinal)) (a, b) = (Words(a), Words(b));
                int at = Enumerable.Range(0, Math.Max(a.Length, b.Length)).FirstOrDefault(i => i >= a.Length || i >= b.Length || a[i] != b[i]);
                if (!a.SequenceEqual(b)) wrong.Add($"{note.Key}, line {at}\n  want {string.Join("\n       ", a.Skip(at).Take(4))}\n  got  {string.Join("\n       ", b.Skip(at).Take(4))}");
            }
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));

            static string[] Words(string[] lines) => [.. lines.Select(l => l.Substring(l.IndexOf("P ", StringComparison.Ordinal) + 2)).Where(l => l.Length > 0)];
        }

        /// <summary>Semibold is not a thing in Rich Text. WPF drops it and the app writes bold, as its HTML does. WPF
        /// also forgets the weight of a whole cell.</summary>
        private static NoteNode Bold(NoteNode node)
        {
            node = node.WithChildren([.. node.Children.Select(Bold)]);
            if (node.Kind is NodeKind.TableCell or NodeKind.TableRow) return node.With("FontWeight", null);
            return node["FontWeight"] == "SemiBold" ? node.With("FontWeight", "Bold") : node;
        }

        [Fact]
        public void AFileOfWpfsIsReadAsWpfReadsIt() => Sta.Run(() => AllAlike(note =>
        {
            byte[] rtf = WpfWrites(NoteCorpus.Load(note));
            return (WpfReads(rtf), InWpf(NoteRtf.Read(rtf)));
        }));

        [Fact]
        public void WpfReadsOurFileAsItReadsItsOwn() => Sta.Run(() => AllAlike(note =>
        {
            var bold = Bold(NotePackage.Read(note));
            // WPF moves a floated picture behind the text beside it, so here it is in the line.
            bold = bold.WithChildren([.. bold.Children.Where(b => !b.Descendants().Any(n => n.Kind is NodeKind.Floater or NodeKind.Figure))]);
            return (WpfReads(WpfWrites(InWpf(bold))), WpfReads(Write(bold)));
        }));

        [Fact]
        public void LettersOfEveryKindAreRead()
        {
            var note = Read(@"{\rtf1\ansi\ansicpg1252{\fonttbl{\f0 Arial;}{\f1\fcharset204 Tahoma;}}{\*\generator x;}Hello \b bold\b0  caf\u233?\'e9 {\f1\'cf\'f0} \u-10179?\u-8923? {\v hidden}\{a\\b\}\tab c\par\uc2\u8364 ab.}");

            Assert.Equal(["Hello bold caf\u00e9\u00e9 \u041f\u0440 \U0001F525 {a\\b}\tc", "\u20ac."], note.Children.Select(NoteInlines.Text));
            Assert.Equal("bold", Assert.Single(note.Descendants(), n => n["FontWeight"] == "Bold").Text);
        }

        [Fact]
        public void AFieldIsALinkOnlyWhereTheAppWouldOpenIt()
        {
            string Link(string to) => string.Join(",", Read(@"{\rtf1 a {\field{\*\fldinst HYPERLINK """ + to + @"""}{\fldrslt here}} b}").Descendants()
                .Where(n => n.Kind == NodeKind.Hyperlink).Select(n => n["NavigateUri"] + " " + NoteInlines.Text(n)));
            Assert.Equal("https://example.com/a here", Link("https://example.com/a"));
            Assert.Equal("", Link("file:///C:/Windows/system32/calc.exe"));
            Assert.Equal("", Link("javascript:alert(1)"));
        }

        [Theory]
        [InlineData(@"{\rtf1 cut \b short")]
        [InlineData(@"{\rtf1 cut \'4")]
        [InlineData(@"{\rtf1 cut {\pict\pngblip 8950")]
        [InlineData(@"{\rtf1 cut}}}}}\par }{")]
        [InlineData(@"{\rtf1 cut\trowd\cellx10\intbl a\cell")]
        [InlineData(@"{\rtf1 cut\row\cell\row\nestcell\ls9\ilvl99 x\par\bin99999999999 ")]
        [InlineData(@"{\rtf1 cut\fs-5\li-99999999\cf999999\f-3\u99999999 ?\fi2147483648}")]
        public void ADamagedFileGivesWhatCouldBeRead(string rtf)
        {
            var note = Read(rtf);
            Assert.StartsWith("cut", NoteText.Of(note));
            Sta.Run(() => InWpf(note));   // what came of it is still a note that opens
        }

        [Fact]
        public void GroupsInsideGroupsWithoutEndAreOnlyLong() =>
            Assert.Equal("x\r\n", NoteText.Of(Read(@"{\rtf1 " + new string('{', 200_000) + "x")));

        [Fact]
        public void WhatIsNotRichTextIsRefused() => Assert.Throws<InvalidDataException>(() => Read("plain words"));

        [Fact]
        public void ColorsSizesAndPicturesComeBack()
        {
            var picture = NoteNode.Image(new NotePicture(NoteCorpus.Png(4, 3, false), "png")).With("Width", "80").With("Height", "60");
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(
                NoteNode.Run("red").With("Foreground", "#FFDD504B").With("FontSize", "20").With("FontFamily", "Georgia"),
                NoteNode.Run("marked").With("Background", "#FFFFE45C"),
                NoteNode.Run("2").With("BaselineAlignment", "Superscript").With("FontSize", "9"),
                NoteNode.Create(NodeKind.InlineUIContainer, picture)).With("TextAlignment", "Center"));

            var line = Assert.Single(NoteRtf.Read(Write(note)).Children);

            Assert.Equal("Center", line["TextAlignment"]);
            Assert.Equal(("#FFDD504B", "20", "Georgia"), (line.Children[0]["Foreground"], line.Children[0]["FontSize"], line.Children[0]["FontFamily"]));
            Assert.Equal("#FFFFE45C", line.Children[1]["Background"]);
            Assert.Equal("Superscript", line.Children[2]["BaselineAlignment"]);
            var back = TextLook.PictureIn(line.Children[3])!;
            Assert.Equal(picture.Picture!.Bytes, back.Picture!.Bytes);
            Assert.Equal(("80", "60"), (back["Width"], back["Height"]));
        }
    }
}
