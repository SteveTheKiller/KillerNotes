using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// What the editing commands do, written as small notes. KillerNotes.Tests checks the ones a
    /// RichTextBox will run without a window against the RichTextBox itself; here are the rest, and
    /// these run on every system.
    /// </summary>
    public class NoteEditorTests
    {
        // ---- Typing ----

        [Fact]
        public void TypedTextTakesTheFormatBeforeIt()
        {
            var e = Open("<P>a<B>bold</B>c</P>", 0, 5);
            e.Insert("!");
            Is(e, "<P>a<B>bold!</B>c</P>");
        }

        [Fact]
        public void TypingAtTheEdgeOfALinkStaysOutsideIt()
        {
            var e = Open("<P><A>link</A></P>", 0, 4);
            e.Insert(" more");
            Is(e, "<P><A>link</A> more</P>");
            e.MoveTo(new(0, 0));
            e.Insert("a ");
            Is(e, "<P>a <A>link</A> more</P>");
            e.MoveTo(new(0, 4));
            e.Insert("X");
            Is(e, "<P>a <A>liXnk</A> more</P>");
        }

        [Fact]
        public void AFormatPickedWithNothingSelectedAppliesToWhatIsTypedNext()
        {
            var e = Open("<P>ab</P>", 0, 1);
            e.ToggleBold();
            e.Insert("X");
            e.Insert("Y");
            Is(e, "<P>a<B>XY</B>b</P>");
            e.ToggleBold();
            e.Insert("z");
            Is(e, "<P>a<B>XY</B>zb</P>");
        }

        [Fact]
        public void PastedLinesBecomeParagraphs()
        {
            var e = Open("<P>ab</P>", 0, 1);
            e.Insert("1\r\n2\n3");
            Is(e, "<P>a1</P><P>2</P><P>3b</P>");
            Assert.Equal(new NotePosition(2, 1), e.Caret);
            e.Undo();
            Is(e, "<P>ab</P>");
        }

        [Fact]
        public void TypingReplacesTheSelectionInOneUndoStep()
        {
            var e = Open("<P>one</P><P>two</P>", 0, 1, 1, 2);
            e.Insert("-");
            Is(e, "<P>o-o</P>");
            e.Undo();
            Is(e, "<P>one</P><P>two</P>");
            Assert.Equal((new NotePosition(0, 1), new NotePosition(1, 2)), (e.Start, e.End));
        }

        // ---- Enter ----

        [Theory]
        [InlineData(0, "<P></P><P>abc</P>")]
        [InlineData(1, "<P>a</P><P>bc</P>")]
        [InlineData(3, "<P>abc</P><P></P>")]
        public void EnterSplitsALine(int at, string want)
        {
            var e = Open("<P>abc</P>", 0, at);
            e.BreakParagraph();
            Is(e, want);
            Assert.Equal(new NotePosition(1, 0), e.Caret);
        }

        [Fact]
        public void TheNewLineKeepsTheFormatBeingTyped()
        {
            var e = Open("<P><B>abc</B></P>", 0, 3);
            e.BreakParagraph();
            e.Insert("d");
            Is(e, "<P><B>abc</B></P><P><B>d</B></P>");
        }

        [Fact]
        public void EnterInAListMakesANewItemAndEnterInAnEmptyOneLeavesTheList()
        {
            var e = Open("<L><I><P>ab</P></I><I><P>c</P></I></L>", 0, 2);
            e.BreakParagraph();
            Is(e, "<L><I><P>ab</P></I><I><P></P></I><I><P>c</P></I></L>");
            e.BreakParagraph();
            Is(e, "<L><I><P>ab</P></I></L><P></P><L><I><P>c</P></I></L>");
            Assert.Equal(new NotePosition(1, 0), e.Caret);
        }

        [Fact]
        public void SplittingAnItemTakesItsNestedListAlong()
        {
            var e = Open("<L><I><P>ab</P><L><I><P>x</P></I></L></I></L>", 0, 1);
            e.BreakParagraph();
            Is(e, "<L><I><P>a</P></I><I><P>b</P><L><I><P>x</P></I></L></I></L>");
        }

        [Fact]
        public void ShiftEnterStaysInTheParagraph()
        {
            var e = Open("<P>ab</P>", 0, 1);
            e.BreakLine();
            e.Insert("c");
            Is(e, "<P>a<BR/>cb</P>");
        }

        // ---- Deleting ----

        [Fact]
        public void BackspaceTakesAWholeEmojiButOnlyOneAccent()
        {
            const string family = "\U0001F469‍\U0001F4BB", thumb = "\U0001F44D\U0001F3FD", flag = "\U0001F1E9\U0001F1EA";
            foreach (string one in new[] { "\U0001F525", family, thumb, flag, "❤️" })
            {
                var e = Open($"<P>a{one}b</P>", 0, 1 + one.Length);
                e.Backspace();
                Is(e, "<P>ab</P>");
                e = Open($"<P>a{one}b</P>", 0, 1);
                e.DeleteForward();
                Is(e, "<P>ab</P>");
            }
            var accent = Open("<P>aé</P>", 0, 3);
            accent.Backspace();
            Is(accent, "<P>ae</P>");
        }

        [Fact]
        public void TwoFlagsInARowAreTwoCharacters()
        {
            var e = Open("<P>\U0001F1E9\U0001F1EA\U0001F1EB\U0001F1F7</P>", 0, 8);
            e.Backspace();
            Is(e, "<P>\U0001F1E9\U0001F1EA</P>");
        }

        [Fact]
        public void SelectingAWholeTableDeletesIt()
        {
            const string table = "<T><R><C><P>a</P></C><C><P>b</P></C></R></T>";
            var e = Open("<P>x</P>" + table + "<P>y</P>", 1, 0, 2, 1);
            e.DeleteSelection();
            Is(e, "<P>x</P><P>y</P>");
            e = Open("<P>xx</P>" + table + "<P>yy</P>", 0, 1, 3, 1);
            e.DeleteSelection();
            Is(e, "<P>xy</P>");
        }

        [Fact]
        public void ARangeThatEndsInsideATableEmptiesItsCellsAndJoinsNothing()
        {
            var e = Open("<P>xx</P><T><R><C><P>ab</P></C><C><P>cd</P></C></R></T>", 0, 1, 2, 1);
            e.DeleteSelection();
            Is(e, "<P>x</P><T><R><C><P></P></C><C><P>d</P></C></R></T>");
        }

        [Fact]
        public void BackspaceAtTheStartOfACellDoesNothing()
        {
            var e = Open("<T><R><C><P>ab</P></C><C><P>cd</P></C></R></T>", 1, 0);
            Assert.False(e.Backspace());
            Assert.False(e.CanUndo);
        }

        [Fact]
        public void DeletingEverythingLeavesOneEmptyLine()
        {
            var e = Open("<L><I><P>a</P></I></L><T><R><C><P>b</P></C></R></T><P>c</P>", 0, 0);
            e.SelectAll();
            e.DeleteSelection();
            Assert.Equal("", NoteText.Of(e.Note).Replace("•\t", "").Trim());
            Assert.Single(e.Blocks);
            e.Insert("new");
            Assert.Contains("new", NoteText.Of(e.Note));
        }

        // ---- Formatting ----

        [Fact]
        public void UnderliningStruckTextKeepsTheStrike()
        {
            var e = Open("<P><S>abc</S></P>", 0, 0, 0, 3);
            e.ToggleDecoration("Underline");
            Assert.Equal(["Strikethrough", "Underline"], e.DecorationsAtStart().OrderBy(d => d));
            e.ToggleDecoration("Strikethrough");
            Is(e, "<P><U>abc</U></P>");
        }

        [Fact]
        public void PartOfAnUnderlinedSpanCanLoseItsUnderline()
        {
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Create(NodeKind.Underline, NoteNode.Run("abc"))));
            var e = new NoteEditor(note);
            e.Select(new(0, 1), new(0, 2));
            e.ToggleDecoration("Underline");
            bool Underlined(int at) { e.Select(new(0, at), new(0, at + 1)); return e.DecorationsAtStart().Contains("Underline"); }
            Assert.Equal([true, false, true], new[] { Underlined(0), Underlined(1), Underlined(2) });
        }

        [Fact]
        public void ASelectionWithNothingInItIsStillGoneAfterDelete()
        {
            var e = Open("<P>a</P><T><R><C><P>b</P></C></R></T>", 0, 1, 1, 0);
            e.BreakParagraph();
            Is(e, "<P>a</P><P></P><T><R><C><P>b</P></C></R></T>");
        }

        [Fact]
        public void ALinkCanBeMadeAndTakenOff()
        {
            var e = Open("<P>see <B>this</B> page</P>", 0, 4, 0, 13);
            e.SetLink("https://example.com/");
            Is(e, "<P>see <A><B>this</B> page</A></P>");
            e.MoveTo(new(0, 6));
            e.SetLink(null);
            Is(e, "<P>see <B>this</B> page</P>");
        }

        [Fact]
        public void ParagraphFormatsCoverEverySelectedLineButNotTheOneTheSelectionStopsAt()
        {
            var e = Open("<P>a</P><P>b</P><P>c</P>", 0, 0, 2, 0);
            e.SetParagraphFormat("TextAlignment", "Center");
            Assert.Equal(["Center", "Center", null], e.Blocks.Select(b => b.Node["TextAlignment"]));
        }

        // ---- Lists ----

        [Fact]
        public void IndentAndOutdentKeepTheOrderAndComeBackToTheStart()
        {
            const string flat = "<L><I><P>a</P></I><I><P>b</P></I><I><P>c</P></I><I><P>d</P></I></L>";
            var e = Open(flat, 1, 0, 2, 1);
            e.Indent();
            Is(e, "<L><I><P>a</P><L><I><P>b</P></I><I><P>c</P></I></L></I><I><P>d</P></I></L>");
            e.Outdent();
            Is(e, flat);
            e.Undo();
            e.Undo();
            Is(e, flat);
            Assert.False(e.CanUndo);
        }

        [Fact]
        public void TheFirstItemHasNothingToGoUnder()
        {
            var e = Open("<L><I><P>a</P></I><I><P>b</P></I></L>", 0, 0);
            Assert.False(e.Indent());
            Assert.False(e.CanUndo);
        }

        [Fact]
        public void OutdentingAnItemKeepsTheOnesBelowItUnderIt()
        {
            var e = Open("<L><I><P>a</P><L><I><P>b</P></I><I><P>c</P></I></L></I></L>", 1, 0);
            e.Outdent();
            Is(e, "<L><I><P>a</P></I><I><P>b</P><L><I><P>c</P></I></L></I></L>");
        }

        [Fact]
        public void AListInACellIsNotMixedUpWithAListAroundTheTable()
        {
            var e = Open("<L><I><P>a</P><T><R><C><P>b</P></C></R></T></I></L>", 1, 0);
            Assert.False(e.Outdent());
            e.ToggleList("Disc");
            Is(e, "<L><I><P>a</P><T><R><C><L><I><P>b</P></I></L></C></R></T></I></L>");
            e.ToggleList("Disc");
            Is(e, "<L><I><P>a</P><T><R><C><P>b</P></C></R></T></I></L>");
        }

        // ---- Tables ----

        private const string Grid = "<T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P>d</P></C></R></T><P></P>";

        [Fact]
        public void RowsAndColumnsAreAddedBesideTheCaret()
        {
            var e = Open(Grid, 1, 0);
            e.InsertRow(below: true);
            Is(e, "<T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P></P></C><C><P></P></C></R><R><C><P>c</P></C><C><P>d</P></C></R></T><P></P>");
            Assert.Equal(new NotePosition(3, 0), e.Caret);
            e.Undo();
            e.InsertColumn(after: false);
            Is(e, "<T><R><C><P>a</P></C><C><P></P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P></P></C><C><P>d</P></C></R></T><P></P>");
            Assert.Equal(new NotePosition(1, 0), e.Caret);
        }

        [Fact]
        public void RowsAndColumnsAreDeletedAndTheLastOneTakesTheTable()
        {
            var e = Open(Grid, 3, 0);
            e.DeleteRow();
            Is(e, "<T><R><C><P>a</P></C><C><P>b</P></C></R></T><P></P>");
            Assert.Equal(new NotePosition(1, 0), e.Caret);
            e.DeleteColumn();
            Is(e, "<T><R><C><P>a</P></C></R></T><P></P>");
            e.DeleteColumn();
            Is(e, "<P></P>");
        }

        [Fact]
        public void ANewColumnTakesTheWidthOfTheOneBesideIt()
        {
            var note = NotePackage.Read(Packages.With("<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Table><Table.Columns>" +
                "<TableColumn Width=\"120\"/><TableColumn Width=\"2*\"/></Table.Columns><TableRowGroup><TableRow>" +
                "<TableCell ColumnSpan=\"1\" Background=\"#FF112233\"><Paragraph><Run FontWeight=\"Bold\">a</Run></Paragraph></TableCell><TableCell><Paragraph/></TableCell></TableRow></TableRowGroup></Table></Section>"));
            var e = new NoteEditor(note);
            e.InsertColumn(after: false);
            e.Insert("new");
            var table = e.Note.Children[0];
            Assert.Equal(["120", "120", "2*"], table.Property("Columns")!.Element.Elements().Select(c => (string?)c.Attribute("Width")));
            var cell = table.Children[0].Children[0].Children[0];
            Assert.Equal(("#FF112233", null), (cell["Background"], cell["ColumnSpan"]));
            Assert.Equal(("new", "Bold"), (cell.Children[0].Children[0].Text, cell.Children[0].Children[0]["FontWeight"]));
        }

        [Fact]
        public void ANewTableGoesUnderTheLineAndLeavesSomewhereToTypeAfterIt()
        {
            var e = Open("<L><I><P>a</P></I></L>", 0, 1);
            e.InsertTable(1, 2);
            Is(e, "<L><I><P>a</P></I></L><T><R><C><P></P></C><C><P></P></C></R></T><P></P>");
            Assert.Equal(new NotePosition(1, 0), e.Caret);
        }

        // ---- Copy and paste ----

        [Fact]
        public void ASelectionFromOneCellToAnotherCopiesTheBlockOfCellsBetweenThem()
        {
            // From the top right cell down to the bottom right one: the right column, without the left one's c.
            var e = Open(Grid, 1, 0, 3, 1);
            Assert.Equal("<T><R><C><P>b</P></C></R><R><C><P>d</P></C></R></T>", Notes.Show(e.Copy()));
        }

        [Fact]
        public void ABlockOfCellsCopiesWithTheWidthsOfItsOwnColumns()
        {
            var note = Notes.From(Grid);
            var table = note.Children[0];
            var e = new NoteEditor(note.WithChildren([NoteTableStyle.WithWidths(table, [100, 200]), note.Children[1]]));
            e.Select(new(1, 0), new(3, 1));
            var copy = e.Copy().Children[0];
            Assert.Equal([200.0], NoteTableStyle.Widths(copy));
        }

        [Fact]
        public void AnEmptiedCellKeepsTheLookOfItsFirstLineForWhatIsTypedNext()
        {
            var e = Open("<T><R><C><P>a</P></C><C><P><B>b</B></P></C></R><R><C><P>c</P></C><C><P>d</P></C></R></T><P></P>", 1, 0, 3, 1);
            e.DeleteSelection();
            e.Insert("x");
            Is(e, "<T><R><C><P>a</P></C><C><P><B>x</B></P></C></R><R><C><P>c</P></C><C><P></P></C></R></T><P></P>");
        }

        [Fact]
        public void AKeyboardThatReplacesABlockOfCellsEmptiesThemAndTypesInTheFirst()
        {
            const string three = "<T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P>d</P></C></R><R><C><P>e</P></C><C><P>f</P></C></R></T><P></P>";
            var e = Open(three, 1, 0, 3, 1);
            e.DeleteToReplace();
            e.Insert("x");
            Is(e, "<T><R><C><P>a</P></C><C><P>x</P></C></R><R><C><P>c</P></C><C><P></P></C></R><R><C><P>e</P></C><C><P>f</P></C></R></T><P></P>");
            e.Undo();
            Is(e, three);
        }

        [Fact]
        public void AfterABlockOfCellsIsEmptiedTheCaretIsInItsFirstCell()
        {
            // From the top right cell to the bottom left one: the top left cell, with two lines, is in the block too.
            var e = Open("<T><R><C><P>a1</P><P>a2</P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P>d</P></C></R><R><C><P>e</P></C><C><P>f</P></C></R></T><P></P>", 2, 0, 3, 1);
            e.DeleteSelection();
            Assert.Equal(new NotePosition(0, 0), e.Caret);
        }

        [Fact]
        public void DeletingABlockOfCellsEmptiesOnlyThoseCells()
        {
            var e = Open(Grid, 1, 0, 3, 1);
            e.DeleteSelection();
            Is(e, "<T><R><C><P>a</P></C><C><P></P></C></R><R><C><P>c</P></C><C><P></P></C></R></T><P></P>");
            e.Undo();
            Is(e, Grid);
        }

        [Fact]
        public void AWordCopiedOutOfAListPastesWithoutTheBullet()
        {
            var e = Open("<L><I><P>one <B>two</B></P></I></L><P>x</P>", 0, 2, 0, 6);
            var copy = e.Copy();
            e.MoveTo(new(1, 1));
            e.Paste(copy);
            Is(e, "<L><I><P>one <B>two</B></P></I></L><P>xe <B>tw</B></P>");
        }

        [Fact]
        public void SeveralLinesPastedInTheMiddleSplitTheLine()
        {
            var e = Open("<P>one</P><L><I><P>two</P></I></L><P>three</P><P>ab</P>", 0, 1, 2, 2);
            var copy = e.Copy();
            e.MoveTo(new(3, 1));
            e.Paste(copy);
            Is(e, "<P>one</P><L><I><P>two</P></I></L><P>three</P><P>ane</P><L><I><P>two</P></I></L><P>thb</P>");
            Assert.Equal(new NotePosition(5, 2), e.Caret);
        }

        // ---- Undo ----

        [Fact]
        public void TypingIsOneUndoStepUntilTheCaretMoves()
        {
            var e = Open("<P></P>", 0, 0);
            foreach (char c in "hello") e.Insert(c.ToString());
            e.MoveTo(new(0, 0));
            foreach (char c in "oh ") e.Insert(c.ToString());
            Is(e, "<P>oh hello</P>");
            e.Undo();
            Is(e, "<P>hello</P>");
            e.Undo();
            Is(e, "<P></P>");
            Assert.False(e.Undo());
            e.Redo();
            e.Redo();
            Is(e, "<P>oh hello</P>");
            Assert.False(e.Redo());
        }

        [Fact]
        public void EditingLeavesEveryOtherBlockTheSameObject()
        {
            var e = Open("<P>a</P><L><I><P>b</P></I></L><P>c</P>", 2, 1);
            var before = e.Blocks.Select(b => b.Node).ToList();
            e.Insert("!");
            Assert.Same(before[0], e.Blocks[0].Node);
            Assert.Same(before[1], e.Blocks[1].Node);
            Assert.NotSame(before[2], e.Blocks[2].Node);
        }

        // ---- Any edit at all ----

        /// <summary>Thousands of random commands. Whatever happens, undoing all of it must give back
        /// the very note it began with, and every note on the way must save and load.</summary>
        [Fact]
        public void NoSequenceOfEditsBreaksANoteOrItsUndo()
        {
            const string start = "<P>one <B>two</B> <A>three</A></P><L><I><P>a</P><L><I><P>b</P></I><I><P>c</P></I></L></I><I><P>d</P></I></L>" +
                "<T><R><C><P>e</P></C><C><L><I><P>f</P></I></L></C></R><R><C><P>g</P></C><C><P></P></C></R></T><P>last\U0001F525</P>";
            for (int seed = 0; seed < 60; seed++)
            {
                var random = new Random(seed);
                var e = Open(start, 0, 0);
                var original = e.Note;
                var log = new List<string>();
                NotePosition Anywhere() { int b = random.Next(e.Blocks.Count); return new(b, random.Next(e.Blocks[b].Length + 1)); }
                (string Name, Action Do)[] commands =
                [
                    ("move", () => e.MoveTo(Anywhere())), ("select", () => e.Select(Anywhere(), Anywhere())), ("select", () => e.Select(Anywhere(), Anywhere())),
                    ("type", () => e.Insert("x")), ("paste", () => e.Insert("p\nq\nr")), ("enter", () => e.BreakParagraph()), ("enter", () => e.BreakParagraph()),
                    ("line", () => e.BreakLine()), ("back", () => e.Backspace()), ("back", () => e.Backspace()), ("delete", () => e.DeleteForward()),
                    ("bold", () => e.ToggleBold()), ("strike", () => e.ToggleDecoration("Strikethrough")), ("color", () => e.SetFormat("Foreground", "#FFDD504B")),
                    ("link", () => e.SetLink("https://example.com/")), ("unlink", () => e.SetLink(null)), ("bullets", () => e.ToggleList("Disc")),
                    ("numbers", () => e.ToggleList("Decimal")), ("indent", () => e.Indent()), ("outdent", () => e.Outdent()),
                    ("picture", () => e.InsertInline(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture([1, 2, 3], "png"))))),
                    ("copy", () =>
                    {
                        if (!e.HasSelection || e.CellBlock != null) return;
                        string text = Flat(e), taken = text.Substring(FlatAt(e, e.Start), FlatAt(e, e.End) - FlatAt(e, e.Start));
                        var copy = e.Copy();
                        Assert.Equal(taken, Flat(new NoteEditor(copy)));
                        e.MoveTo(Anywhere());
                        int at = FlatAt(e, e.Caret);
                        e.Paste(copy);
                        Assert.Equal(text.Insert(at, taken), Flat(e));
                        Assert.Equal(at + taken.Length, FlatAt(e, e.Caret));
                    }),
                    ("table", () => e.InsertTable(2, 2)), ("row", () => e.InsertRow(below: true)), ("column", () => e.InsertColumn(after: true)),
                    ("no row", () => e.DeleteRow()), ("no column", () => e.DeleteColumn()),
                ];
                for (int step = 0; step < 120; step++)
                {
                    var (name, run) = commands[random.Next(commands.Length)];
                    log.Add($"{name} at {e.Start.Block},{e.Start.Offset} to {e.End.Block},{e.End.Offset}");
                    try
                    {
                        // The text each command should leave, worked out on the plain characters.
                        string text = Flat(e);
                        int from = FlatAt(e, e.Start), to = FlatAt(e, e.End);
                        string? Typed(string s) => text.Substring(0, from) + s + text.Substring(to);
                        string? want = name switch
                        {
                            // A block of cells is not a stretch of the plain text; its own tests cover it.
                            _ when e.CellBlock != null && name is "type" or "paste" or "enter" or "line" or "picture" or "back" or "delete" => null,
                            "type" => Typed("x"), "paste" => Typed("pqr"), "enter" => Typed(""), "line" or "picture" => Typed("￼"),
                            "back" or "delete" when e.HasSelection => Typed(""),
                            "copy" or "back" or "delete" or "no row" or "no column" => null,
                            _ => text,
                        };
                        run();
                        Check(e);
                        if (want != null) Assert.Equal(want, Flat(e));
                    }
                    catch (Exception ex) { Assert.Fail($"seed {seed}: {ex}\n{string.Join("\n", log.Skip(Math.Max(0, log.Count - 6)))}\n{Notes.Show(e.Note)}"); }
                }
                string end = Notes.Show(e.Note);
                int undone = 0;
                while (e.Undo()) undone++;
                Assert.Same(original, e.Note);
                while (undone-- > 0) Assert.True(e.Redo());
                Assert.Equal(end, Notes.Show(e.Note));
            }
        }

        private static string Flat(NoteEditor e) => string.Concat(e.Blocks.Select(b => NoteInlines.Text(b.Node)));
        private static int FlatAt(NoteEditor e, NotePosition p) => e.Blocks.Take(p.Block).Sum(b => b.Length) + p.Offset;

        private static void Check(NoteEditor e)
        {
            Assert.NotEmpty(e.Blocks);
            foreach (var p in new[] { e.Anchor, e.Caret })
            {
                Assert.InRange(p.Block, 0, e.Blocks.Count - 1);
                Assert.InRange(p.Offset, 0, e.Blocks[p.Block].Length);
            }
            foreach (var node in e.Note.Descendants())
            {
                if (NoteTree.Holds(node.Kind)) Assert.NotEmpty(node.Children);
                foreach (var child in node.Children)
                    Assert.True(Fits(node.Kind, child.Kind), child.Kind + " inside " + node.Kind);
            }
            Assert.Equal(Notes.Show(e.Note), Notes.Show(NotePackage.Read(NotePackage.Write(e.Note))));
        }

        private static bool Fits(NodeKind parent, NodeKind child) => parent switch
        {
            NodeKind.List => child == NodeKind.ListItem,
            NodeKind.Table => child == NodeKind.TableRowGroup,
            NodeKind.TableRowGroup => child == NodeKind.TableRow,
            NodeKind.TableRow => child == NodeKind.TableCell,
            NodeKind.Section or NodeKind.ListItem or NodeKind.TableCell =>
                child is NodeKind.Paragraph or NodeKind.List or NodeKind.Table or NodeKind.Section or NodeKind.BlockUIContainer,
            NodeKind.Hyperlink => child is NodeKind.Run or NodeKind.Span or NodeKind.LineBreak or NodeKind.InlineUIContainer,   // never a link in a link
            NodeKind.Paragraph or NodeKind.Span => child is NodeKind.Run or NodeKind.Span or NodeKind.Hyperlink or NodeKind.LineBreak or NodeKind.InlineUIContainer,
            _ => true,
        };

        // ---- Subscript and superscript ----

        // Stored as WPF's editor and RTF store them, BaselineAlignment and a size two thirds of the text's, so every
        // version on every system draws them. Off gives back the size the text had, and again on doesn't shrink it more.
        [Theory]
        [InlineData(null, null, "8", null)]            // the note's 12
        [InlineData("24", null, "16", null)]           // a heading's paragraph size
        [InlineData(null, "18", "12", "18")]           // a size of its own
        public void SubscriptIsSmallerAndLowAndOffGivesTheSizeBack(string? line, string? own, string on, string? off)
        {
            var run = NoteNode.Run("2");
            if (own != null) run = run.With("FontSize", own);
            var p = NoteNode.Paragraph(NoteNode.Run("H"), run, NoteNode.Run("O"));
            if (line != null) p = p.With("FontSize", line);
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, p).With("FontSize", "12"));
            e.Select(new(0, 1), new(0, 2));
            NoteNode Two() => e.Note.Children[0].Children.First(r => r.Text.Contains('2'));   // off joins it to the H and O

            Assert.True(e.ToggleSubscript());
            Assert.Equal(("Subscript", on), (Two()["BaselineAlignment"], Two()["FontSize"]));
            Assert.True(e.ToggleSuperscript());
            Assert.Equal(("Superscript", on), (Two()["BaselineAlignment"], Two()["FontSize"]));
            Assert.True(e.ToggleSuperscript());
            Assert.Equal((null, off), (Two()["BaselineAlignment"], Two()["FontSize"]));
            for (int i = 0; i < 4; i++) e.ToggleSubscript();
            Assert.Equal((null, off), (Two()["BaselineAlignment"], Two()["FontSize"]));
        }

        // With nothing selected, what is typed next has the same sizes, however often it was switched.
        [Fact]
        public void WithNothingSelectedTheNextTextGetsTheSameSizes()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("H"))).With("FontSize", "12"));
            e.MoveTo(new(0, 1));
            NoteNode Typed(string text) => e.Note.Children[0].Children.First(r => r.Text.Contains(text));

            e.ToggleSubscript();
            e.Insert("2");
            Assert.Equal(("Subscript", "8"), (Typed("2")["BaselineAlignment"], Typed("2")["FontSize"]));
            e.ToggleSuperscript();
            e.Insert("3");
            Assert.Equal(("Superscript", "8"), (Typed("3")["BaselineAlignment"], Typed("3")["FontSize"]));
            e.ToggleSuperscript();
            e.Insert("O");
            Assert.Null(Typed("O")["BaselineAlignment"]);
            Assert.Equal("12", Typed("O")["FontSize"] ?? "12");
        }

        // A 2.0.0 note holds Ctrl+= as Typography.Variants. It counts as subscript, and off takes it away.
        [Fact]
        public void OldSubscriptCountsAsSubscriptAndGoesOff()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section,
                NoteNode.Paragraph(NoteNode.Run("H"), NoteNode.Run("2").With(NoteEditor.Variants, "Subscript"))).With("FontSize", "12"));
            e.Select(new(0, 1), new(0, 2));
            Assert.True(e.IsShifted("Subscript"));
            e.ToggleSubscript();
            var two = e.Note.Children[0].Children.First(r => r.Text.Contains('2'));
            Assert.Equal((null, null, null), (two[NoteEditor.Variants], two["BaselineAlignment"], two["FontSize"]));
        }

        private static NoteEditor Open(string note, int line, int at) => Open(note, line, at, line, at);

        private static NoteEditor Open(string note, int fromLine, int from, int toLine, int to)
        {
            var e = new NoteEditor(Notes.From(note));
            e.Select(new(fromLine, from), new(toLine, to));
            return e;
        }

        private static void Is(NoteEditor e, string want) => Assert.Equal(want, Notes.Show(e.Note));
    }
}
