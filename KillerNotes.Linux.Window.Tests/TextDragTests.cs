using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Surface;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Text dragged out of a note and text dropped in from other apps, as a WPF RichTextBox does on Windows.
    /// The platform's half of a drag, the pointer grab, is what the stand-in drag replaces: a headless window has none.</summary>
    public sealed class TextDragTests
    {
        private static IEnumerable<NoteNode> Runs(NoteNode node) =>
            node.Kind == NodeKind.Run ? [node] : node.Children.SelectMany(Runs);

        private static Point At(RealWindow real, NotePosition position)
        {
            var caret = real.Surface.CaretRect(position);
            return real.Surface.TranslatePoint(new Point(caret.X + 1, caret.Center.Y), real.Window)!.Value;
        }

        private static void Drop(RealWindow real, Point at, IDataTransfer parcel, DragDropEffects allowed, RawInputModifiers with = RawInputModifiers.None)
        {
            real.Window.DragDrop(at, RawDragEventType.DragEnter, parcel, allowed, with);
            real.Window.DragDrop(at, RawDragEventType.DragOver, parcel, allowed, with);
            real.Window.DragDrop(at, RawDragEventType.Drop, parcel, allowed, with);
            real.Settle();
        }

        [Fact]
        public Task TextDroppedFromAnotherAppLandsWhereItWasLetGoWithItsFormatting() => RealWindow.Run(async real =>
        {
            real.WriteNote("one two");
            var item = new DataTransferItem();
            item.Set(DataFormat.Text, "bold ");
            item.Set(DataFormat.CreateBytesPlatformFormat("text/html"), Encoding.UTF8.GetBytes("<b>bold </b>"));
            var parcel = new DataTransfer();
            parcel.Add(item);
            Drop(real, At(real, new NotePosition(0, 4)), parcel, DragDropEffects.Copy | DragDropEffects.Move);
            await real.Until(() => NoteText.Of(real.Editor.Engine.Note).StartsWith("one bold two"), "the dropped text");
            Assert.Equal("Bold", Runs(real.Editor.Engine.Note).Single(r => r.Text.Contains("bold"))["FontWeight"]);
        });

        [Fact]
        public Task TextFromAnotherAppIsNotOfferedANoteThatCannotTakeIt() => RealWindow.Run(async real =>
        {
            real.WriteNote("one two");
            var failed = typeof(Shell.MainWindow).GetField("_loadFailed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            failed.SetValue(real.Window, true);   // a note that did not load whole is only to be read
            DragDropEffects? shown = null;
            void Read(object? sender, DragEventArgs e) => shown = e.DragEffects;
            real.Window.AddHandler(DragDrop.DragOverEvent, Read, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            try
            {
                var parcel = new DataTransfer();
                parcel.Add(DataTransferItem.Create(DataFormat.Text, "three "));
                var at = At(real, new NotePosition(0, 4));
                real.Window.DragDrop(at, RawDragEventType.DragEnter, parcel, DragDropEffects.Copy, RawInputModifiers.None);
                real.Window.DragDrop(at, RawDragEventType.DragOver, parcel, DragDropEffects.Copy, RawInputModifiers.None);
                real.Window.DragDrop(at, RawDragEventType.DragLeave, parcel, DragDropEffects.Copy, RawInputModifiers.None);
                real.Settle();
                await Task.Yield();
            }
            finally
            {
                real.Window.RemoveHandler(DragDrop.DragOverEvent, Read);
                failed.SetValue(real.Window, false);
            }
            Assert.Equal(DragDropEffects.None, shown);
        });

        [Fact]
        public Task PlainTextDroppedFromAnotherAppIsTyped() => RealWindow.Run(async real =>
        {
            real.WriteNote("one two");
            var parcel = new DataTransfer();
            parcel.Add(DataTransferItem.Create(DataFormat.Text, "three "));
            Drop(real, At(real, new NotePosition(0, 4)), parcel, DragDropEffects.Copy);
            await real.Until(() => NoteText.Of(real.Editor.Engine.Note).StartsWith("one three two"), "the dropped text");
        });

        /// <summary>Presses in the selection and drags it to a place. The stand-in plays the platform: it drops the parcel
        /// where the drag ends, in this window or, with outside set, in another app that takes it as it says.</summary>
        private static async Task<DragDropEffects?> DragSelection(RealWindow real, Point to, RawInputModifiers with, DragDropEffects? outside = null)
        {
            var start = real.Editor.Engine.Start;
            var from = At(real, new NotePosition(start.Block, start.Offset + 1));
            DragDropEffects? offered = null;
            var was = NoteSurface.StartDrag;
            NoteSurface.StartDrag = (_, parcel, allowed) =>
            {
                offered = allowed;
                if (outside is { } taken) return Task.FromResult(taken & allowed);
                Drop(real, to, parcel, allowed, with);
                return Task.FromResult(with.HasFlag(RawInputModifiers.Control) ? DragDropEffects.Copy : DragDropEffects.Move);
            };
            try
            {
                await Task.Delay(700);   // an earlier test's press in the same place would make this one a double-click
                real.Window.MouseMove(from);
                real.Window.MouseDown(from, MouseButton.Left);
                real.Window.MouseMove(new Point(from.X + 20, from.Y), with);
                real.Window.MouseMove(to, with);
                real.Window.MouseUp(to, MouseButton.Left, with);
                real.Settle();
                await Task.Yield();
                real.Settle();
            }
            finally { NoteSurface.StartDrag = was; }
            Assert.True(offered != null, "the press in the selection started no drag");
            return offered;
        }

        [Fact]
        public Task ASelectionDraggedInsideTheNoteMovesThereAndOneUndoPutsItBack() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            var offered = await DragSelection(real, At(real, new NotePosition(0, 16)), RawInputModifiers.None);
            Assert.Equal(DragDropEffects.Copy | DragDropEffects.Move, offered);
            Assert.Equal("alpha gammabeta ", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
            Assert.Equal("beta ", real.Editor.Engine.Copy() is var copy ? NoteText.Of(copy).TrimEnd('\r', '\n') : null);
            real.Editor.Engine.Undo();
            Assert.Equal("alpha beta gamma", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
        });

        [Fact]
        public Task WholeLinesDraggedFurtherDownLandWhereTheyWereLetGo() => RealWindow.Run(async real =>
        {
            real.WriteNote("aa");
            real.Press(Key.Enter); real.Type("bb");
            real.Press(Key.Enter); real.Type("cc");
            real.Press(Key.Enter); real.Type("dd");
            // Both lines whole: nothing of them is left to join, so the lines below move up by a different count.
            real.Editor.Engine.Select(new NotePosition(0, 0), new NotePosition(1, 2));
            await DragSelection(real, At(real, new NotePosition(3, 1)), RawInputModifiers.None);
            string text = NoteText.Of(real.Editor.Engine.Note).Replace("\r\n", "\n");
            Assert.Contains("cc\nd" + "aa\nbb" + "d", text);
            Assert.Equal(1, text.Split("aa").Length - 1);
        });

        [Fact]
        public Task TextDraggedFromTwoTableCellsToALineBelowLandsWhereItWasLetGo() => RealWindow.Run(async real =>
        {
            real.WriteNote("");
            real.Editor.Engine.Paste(NoteHtml.ToNote("<table><tr><td>aa</td><td>bb</td></tr></table><p>ddd</p>"));
            int Block(string text) => real.Editor.Engine.Blocks.Select((b, i) => (b, i)).First(x => x.b.IsParagraph && NoteInlines.Text(x.b.Node) == text).i;
            // From one cell into the next takes the two cells whole, as a block of cells.
            real.Editor.Engine.Select(new NotePosition(Block("aa"), 1), new NotePosition(Block("bb"), 1));
            int dd = Block("ddd");
            await DragSelection(real, At(real, new NotePosition(dd, 1)), RawInputModifiers.None);
            var lines = real.Editor.Engine.Blocks.Where(b => b.IsParagraph).Select(b => NoteInlines.Text(b.Node)).ToList();
            // The cells they came from are left empty, and they go in as cells, splitting the line where they were let go.
            Assert.Equal(["d", "aa", "bb", "dd"], lines.Where(l => l.Length > 0));
        });

        // The left two columns are selected. The third column's first cell lies between their first and last cell in the
        // note, but it is not one of them, so the cells can go there.
        [Fact]
        public Task CellsDraggedToACellBesideThemLandInIt() => RealWindow.Run(async real =>
        {
            real.WriteNote("");
            real.Editor.Engine.Paste(NoteHtml.ToNote("<table><tr><td>aa</td><td>bb</td><td>cc</td></tr><tr><td>dd</td><td>ee</td><td>ff</td></tr></table>"));
            int Block(string text) => real.Editor.Engine.Blocks.Select((b, i) => (b, i)).First(x => x.b.IsParagraph && NoteInlines.Text(x.b.Node) == text).i;
            real.Editor.Engine.Select(new NotePosition(Block("aa"), 0), new NotePosition(Block("ee"), 2));
            await DragSelection(real, At(real, new NotePosition(Block("cc"), 2)), RawInputModifiers.None);
            var lines = real.Editor.Engine.Blocks.Where(b => b.IsParagraph).Select(b => NoteInlines.Text(b.Node)).Where(l => l.Length > 0);
            Assert.Equal(["cc", "aa", "bb", "dd", "ee", "ff"], lines);
        });

        [Fact]
        public Task TheMouseGoesAsFarAsTheDesktopSaysBeforeADragStarts() => RealWindow.Run(async real =>
        {
            string config = System.IO.Directory.CreateTempSubdirectory("kn-drag-").FullName;
            string? was = System.Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var startDrag = NoteSurface.StartDrag;
            // The setting is read again every ten seconds.
            async Task Read(double distance)
            {
                for (int i = 0; i < 120 && System.Windows.SystemParameters.MinimumHorizontalDragDistance != distance; i++) await Task.Delay(100);
                Assert.Equal(distance, System.Windows.SystemParameters.MinimumHorizontalDragDistance);
            }
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(config, "kdeglobals"), "[KDE]\nStartDragDist=30\n");
                System.Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", config);
                await Read(30);
                bool started = false;
                NoteSurface.StartDrag = (_, _, _) => { started = true; return Task.FromResult(DragDropEffects.None); };
                real.WriteNote("alpha beta gamma");
                real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
                var from = At(real, new NotePosition(0, 7));
                await Task.Delay(700);
                real.Window.MouseMove(from);
                real.Window.MouseDown(from, MouseButton.Left);
                real.Window.MouseMove(new Point(from.X + 25, from.Y));
                Assert.False(started);
                real.Window.MouseMove(new Point(from.X + 35, from.Y));
                Assert.True(started);
                real.Window.MouseUp(from, MouseButton.Left);
                real.Settle();
            }
            finally
            {
                NoteSurface.StartDrag = startDrag;
                System.Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", was);
                System.IO.Directory.Delete(config, true);
                await Read(4);
            }
        });

        [Fact]
        public Task ControlCopiesTheDraggedSelectionInsteadOfMovingIt() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            await DragSelection(real, At(real, new NotePosition(0, 16)), RawInputModifiers.Control);
            Assert.Equal("alpha beta gammabeta ", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
        });

        [Fact]
        public Task ASelectionDraggedToAnotherAppThatCopiesItStaysInTheNote() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            await DragSelection(real, new Point(2, 2), RawInputModifiers.None, outside: DragDropEffects.Copy);
            Assert.Equal("alpha beta gamma", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
        });

        [Fact]
        public Task ASelectionMovedToAnotherAppLeavesTheNote() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            await DragSelection(real, new Point(2, 2), RawInputModifiers.None, outside: DragDropEffects.Move);
            Assert.Equal("alpha gamma", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
        });

        [Fact]
        public Task ASelectionLetGoInTheWindowOutsideTheNoteStaysInTheNote() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            // The notes list takes drops, but not of text. The platform reports Move for a drag that allows it when
            // nothing says otherwise.
            var list = real.Named<Avalonia.Controls.ListBox>("NotesList");
            var edge = list.TranslatePoint(new Rect(list.Bounds.Size).Center, real.Window)!.Value;
            var was = NoteSurface.StartDrag;
            NoteSurface.StartDrag = (_, parcel, allowed) =>
            {
                Drop(real, edge, parcel, allowed);
                return Task.FromResult(DragDropEffects.Move);
            };
            try
            {
                var start = real.Editor.Engine.Start;
                var from = At(real, new NotePosition(start.Block, start.Offset + 1));
                await Task.Delay(700);
                real.Window.MouseMove(from);
                real.Window.MouseDown(from, MouseButton.Left);
                real.Window.MouseMove(new Point(from.X + 20, from.Y));
                real.Window.MouseUp(new Point(from.X + 20, from.Y), MouseButton.Left);
                real.Settle();
                await Task.Yield();
                real.Settle();
            }
            finally { NoteSurface.StartDrag = was; }
            Assert.Equal("alpha beta gamma", NoteText.Of(real.Editor.Engine.Note).TrimEnd('\r', '\n'));
        });

        [Fact]
        public Task AnotherButtonLetGoWhileTheLeftIsHeldInTheSelectionLeavesItSelected() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            var at = At(real, new NotePosition(0, 8));
            await Task.Delay(700);
            real.Window.MouseMove(at);
            real.Window.MouseDown(at, MouseButton.Left);
            real.Window.MouseDown(at, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            real.Window.MouseUp(at, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            real.Settle();
            Assert.Equal((new NotePosition(0, 6), new NotePosition(0, 11)), (real.Editor.Engine.Start, real.Editor.Engine.End));
            real.Window.MouseUp(at, MouseButton.Left);
            real.Settle();
        });

        [Fact]
        public Task AClickInTheSelectionWithoutADragPutsTheCaretThere() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha beta gamma");
            real.Editor.Engine.Select(new NotePosition(0, 6), new NotePosition(0, 11));
            var started = false;
            var was = NoteSurface.StartDrag;
            NoteSurface.StartDrag = (_, _, _) => { started = true; return Task.FromResult(DragDropEffects.None); };
            try
            {
                var at = At(real, new NotePosition(0, 8));
                await Task.Delay(700);   // as above
                real.Window.MouseMove(at);
                real.Window.MouseDown(at, MouseButton.Left);
                real.Window.MouseUp(at, MouseButton.Left);
                real.Settle();
                await Task.Yield();
            }
            finally { NoteSurface.StartDrag = was; }
            Assert.False(started);
            Assert.False(real.Editor.Engine.HasSelection);
            Assert.Equal(new NotePosition(0, 8), real.Editor.Engine.Caret);
        });
    }
}
