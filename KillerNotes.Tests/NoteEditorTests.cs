using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The engine's editing commands against the RichTextBox they will replace. Each test makes the
    /// same edit in both and compares the notes that come out. Enter, Tab and typing are missing
    /// here because a RichTextBox only takes them with the keyboard focus; the engine's own tests
    /// cover those.
    /// </summary>
    public class NoteEditorTests
    {
        /// <summary>One note open in both editors, with the same selection.</summary>
        private sealed class Both
        {
            private readonly RichTextBox _box;
            private readonly NoteEditor _editor;

            internal Both(FlowDocument note)
            {
                byte[] blob = NoteCorpus.Save(note);
                _box = new RichTextBox { Document = NoteCorpus.Load(blob) };
                _editor = new NoteEditor(NotePackage.Read(blob));
            }

            internal Both Select(int fromLine, int from, int toLine, int to)
            {
                _box.Selection.Select(Place(fromLine, from), Place(toLine, to));
                _editor.Select(new(fromLine, from), new(toLine, to));
                return this;
            }

            internal Both Caret(int line, int at) => Select(line, at, line, at);

            internal Both Do(System.Windows.Input.RoutedCommand wpf, Func<NoteEditor, bool> ours, string what)
            {
                wpf.Execute(null, _box);
                ours(_editor);
                string want = Normal(NoteCorpus.Save(_box.Document)), got = Normal(NotePackage.Write(_editor.Note));
                Assert.True(want == got, $"{what}\nwant {want}\ngot  {got}");
                return this;
            }

            /// <summary>What the note shows once WPF has loaded it: its blocks, and the format of
            /// every character. One note can be spelled several ways in XAML, so comparing that
            /// would report differences nobody could see.</summary>
            private static string Normal(byte[] note)
            {
                var box = new RichTextBox { Document = NoteCorpus.Load(note) };
                var text = new System.Text.StringBuilder();
                Walk(box.Document.Blocks);
                return text.ToString();

                void Walk(System.Collections.IEnumerable elements)
                {
                    foreach (TextElement e in elements)
                        switch (e)
                        {
                            case Paragraph p:
                                string format = "";
                                text.Append("\n  P ").Append(p.TextAlignment);
                                Inlines(p.Inlines, "", ref format);
                                break;
                            case List l: text.Append("\n  List ").Append(l.MarkerStyle).Append(l.StartIndex).Append(" ["); Walk(l.ListItems); text.Append("]"); break;
                            case ListItem i: text.Append(" Item ("); Walk(i.Blocks); text.Append(")"); break;
                            case Section s: Walk(s.Blocks); break;
                            case Table t: text.Append("\n  Table ["); Walk(t.RowGroups); text.Append("]"); break;
                            case TableRowGroup g: Walk(g.Rows); break;
                            case TableRow r: text.Append(" Row ("); Walk(r.Cells); text.Append(")"); break;
                            case TableCell c: text.Append(" Cell ("); Walk(c.Blocks); text.Append(")"); break;
                        }
                }

                void Inlines(InlineCollection inlines, string lines, ref string format)
                {
                    foreach (var i in inlines)
                    {
                        string drawn = string.Join(",", lines.Split(',').Concat(i.TextDecorations.Select(d => d.Location.ToString())).Where(d => d.Length > 0).Distinct());
                        if (i is Span s) { Inlines(s.Inlines, drawn, ref format); continue; }
                        if (i is Run { Text.Length: 0 }) continue;
                        string now = $" <{i.FontWeight} {i.FontStyle} {i.FontFamily} {i.FontSize} {i.Foreground} {i.Background} {drawn}>";
                        if (now != format) text.Append(format = now);
                        text.Append(i is Run r ? r.Text : "{" + i.GetType().Name + "}");
                    }
                }
            }

            private TextPointer Place(int line, int at)
            {
                var place = Paragraphs(_box.Document.Blocks).ElementAt(line).ContentStart.GetInsertionPosition(LogicalDirection.Forward);
                for (int i = 0; i < at; i++) place = place.GetNextInsertionPosition(LogicalDirection.Forward);
                return place;
            }

            private static IEnumerable<Paragraph> Paragraphs(IEnumerable<Block> blocks) => blocks.SelectMany(b => b switch
            {
                Paragraph p => [p],
                List l => l.ListItems.SelectMany(i => Paragraphs(i.Blocks)),
                Section s => Paragraphs(s.Blocks),
                Table t => t.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => Paragraphs(c.Blocks)),
                _ => Enumerable.Empty<Paragraph>(),
            });
        }

        private static Both Lines(params string[] lines)
        {
            var d = new FlowDocument();
            foreach (string line in lines) d.Blocks.Add(line.Length == 0 ? new Paragraph() : new Paragraph(new Run(line)));
            return new Both(d);
        }

        private static Both Formatted()
        {
            var first = new Paragraph(new Run("plain ")) { TextAlignment = TextAlignment.Center };
            first.Inlines.Add(new Bold(new Run("bold ")));
            first.Inlines.Add(new Italic(new Run("italic ")));
            first.Inlines.Add(new Run("red") { Foreground = System.Windows.Media.Brushes.Red });
            var second = new Paragraph(new Run("second line")) { TextAlignment = TextAlignment.Right };
            return new Both(new FlowDocument { Blocks = { first, new Paragraph(), second } });
        }

        private static readonly Func<NoteEditor, bool> Back = e => e.Backspace(), Delete = e => e.DeleteForward(),
            Bullets = e => e.ToggleList("Disc"), Numbers = e => e.ToggleList("Decimal");

        [Fact]
        public void CharactersAreFormattedTheSameWay() => Sta.Run(() =>
        {
            Formatted().Select(0, 2, 0, 9).Do(EditingCommands.ToggleBold, e => e.ToggleBold(), "bold on")
                .Do(EditingCommands.ToggleBold, e => e.ToggleBold(), "bold off");
            Formatted().Select(0, 6, 0, 18).Do(EditingCommands.ToggleBold, e => e.ToggleBold(), "bold off where it starts bold");
            Formatted().Select(0, 8, 2, 4).Do(EditingCommands.ToggleItalic, e => e.ToggleItalic(), "italic over three lines")
                .Do(EditingCommands.ToggleUnderline, e => e.ToggleDecoration("Underline"), "underline over three lines")
                .Do(EditingCommands.ToggleUnderline, e => e.ToggleDecoration("Underline"), "underline off again");
        });

        [Fact]
        public void TextIsDeletedTheSameWay() => Sta.Run(() =>
        {
            Formatted().Caret(0, 8).Do(EditingCommands.Backspace, Back, "backspace in bold").Do(EditingCommands.Delete, Delete, "delete in bold");
            Formatted().Select(0, 3, 0, 14).Do(EditingCommands.Delete, Delete, "delete across formats");
            Formatted().Select(0, 8, 2, 4).Do(EditingCommands.Delete, Delete, "delete across lines");
            Formatted().Caret(2, 0).Do(EditingCommands.Backspace, Back, "backspace into an empty line")
                .Do(EditingCommands.Backspace, Back, "backspace into text");
            Formatted().Caret(1, 0).Do(EditingCommands.Delete, Delete, "delete an empty line");
            Formatted().Caret(0, 21).Do(EditingCommands.Delete, Delete, "delete at the end of a line");
        });

        [Fact]
        public void ListsAreMadeAndUndoneTheSameWay() => Sta.Run(() =>
        {
            Lines("a", "b", "c", "d").Select(0, 0, 3, 1).Do(EditingCommands.ToggleNumbering, Numbers, "number four lines")
                .Caret(1, 0).Do(EditingCommands.ToggleNumbering, Numbers, "take the second out")
                .Do(EditingCommands.ToggleNumbering, Numbers, "and number it again");
            Lines("a", "b", "c").Select(0, 0, 2, 1).Do(EditingCommands.ToggleNumbering, Numbers, "number")
                .Caret(1, 0).Do(EditingCommands.ToggleBullets, Bullets, "numbers to bullets");
            Lines("a", "b", "c").Select(0, 0, 2, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets")
                .Do(EditingCommands.ToggleBullets, Bullets, "bullets off");
            Lines("a", "b", "c").Select(0, 0, 1, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets on two")
                .Caret(2, 0).Do(EditingCommands.ToggleBullets, Bullets, "bullets on the line below them");
        });

        [Fact]
        public void BackspaceAndDeleteWorkTheSameInALists() => Sta.Run(() =>
        {
            Lines("a", "b", "c").Select(0, 0, 2, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets")
                .Caret(1, 0).Do(EditingCommands.Backspace, Back, "backspace takes the bullet")
                .Do(EditingCommands.Backspace, Back, "then the line out of the list")
                .Do(EditingCommands.Backspace, Back, "then joins the lines");
            Lines("a", "b", "c").Select(0, 0, 2, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets")
                .Caret(0, 0).Do(EditingCommands.Backspace, Back, "backspace in the first item");
            Lines("a", "b", "c").Select(0, 0, 2, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets")
                .Caret(0, 1).Do(EditingCommands.Delete, Delete, "delete at the end of an item");
            Lines("abc", "def", "ghi").Select(0, 0, 2, 1).Do(EditingCommands.ToggleBullets, Bullets, "bullets")
                .Select(0, 1, 2, 2).Do(EditingCommands.Delete, Delete, "delete across items");
        });

        [Fact]
        public void ClearingPartOfATableKeepsTheGrid() => Sta.Run(() =>
        {
            static FlowDocument Note()
            {
                var g = new TableRowGroup();
                foreach (var row in new[] { new[] { "ab", "cd" }, ["ef", "gh"] })
                {
                    var r = new TableRow();
                    foreach (string cell in row) r.Cells.Add(new TableCell(new Paragraph(new Run(cell))));
                    g.Rows.Add(r);
                }
                return new FlowDocument { Blocks = { new Paragraph(new Run("before")), new Table { RowGroups = { g } }, new Paragraph(new Run("after")) } };
            }
            new Both(Note()).Select(1, 0, 2, 2).Do(EditingCommands.Delete, Delete, "a row of cells");
            new Both(Note()).Select(1, 1, 1, 2).Do(EditingCommands.Delete, Delete, "inside one cell");
        });
    }
}
