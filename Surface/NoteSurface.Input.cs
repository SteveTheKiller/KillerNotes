using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Surface
{
    // Mouse, touch, keys and the clipboard.
    internal sealed partial class NoteSurface
    {
        private bool _selecting;
        private double? _column;   // where Up and Down are heading, kept while only they are pressed

        /// <summary>Hands a drag to the platform and returns what the other side did with it. A test stands in for it.
        /// Null where the platform has no drag and drop, as on Android: there a press in the selection selects from there.</summary>
        internal static Func<PointerEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>>? StartDrag { get; set; } =
            OperatingSystem.IsAndroid() ? null : (press, parcel, allowed) => DragDrop.DoDragDropAsync((PointerPressedEventArgs)press, parcel, allowed);

        private void ConnectInput()
        {
            AddHandler(TappedEvent, OnTapped);
            AddHandler(HoldingEvent, OnHolding);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
            DragDrop.SetAllowDrop(this, true);
            _composer = new Composer(this);
            AddHandler(TextInputMethodClientRequestedEvent, (_, e) => { if (IsOwn(e)) e.Client = IsReadOnly ? null : _composer; });
            Avalonia.Input.TextInput.TextInputOptions.SetMultiline(this, true);
            Avalonia.Input.TextInput.TextInputOptions.SetAutoCapitalization(this, true);
            Avalonia.Input.TextInput.TextInputOptions.SetShowSuggestions(this, true);
        }

        /// <summary>Not something that was meant for the header and passed on by it.</summary>
        private bool IsOwn(Avalonia.Interactivity.RoutedEventArgs e) => _header == null || ReferenceEquals(e.Source, this);

        protected override void OnGotFocus(FocusChangedEventArgs e)
        {
            base.OnGotFocus(e);
            if (!IsOwn(e)) return;
            _caretOn = true;
            _blink.Start();
            InvalidateVisual();
        }

        protected override void OnLostFocus(FocusChangedEventArgs e)
        {
            base.OnLostFocus(e);
            _blink.Stop();
            InvalidateVisual();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _attached = false;
            _blink.Stop();
        }

        // ---- Mouse ----

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            // A finger scrolls. Its taps come in below.
            if (!IsOwn(e)) return;
            _finger = e.Pointer.Type == PointerType.Touch ? e.Pointer : null;
            if (_finger != null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            Focus();
            _column = null;
            if (PressPicture(e) || PressWall(e)) { e.Handled = true; return; }
            var at = PositionAt(e.GetPosition(this));
            if (e.ClickCount == 1 && StartDrag != null && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) && InSelection(at))
            {
                // It may be the start of a drag. A press that goes nowhere puts the caret there when it is let go.
                _dragFrom = (e, e.GetPosition(this), at);
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
            _byWhole = null;
            if (e.ClickCount >= 2)
            {
                if (e.ClickCount == 2) SelectWord(at);
                else Editor.Select(new(at.Block, 0), new(at.Block, int.MaxValue));
                _byWhole = (Editor.Start, Editor.End, e.ClickCount >= 3);
            }
            else Editor.Select(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? Editor.Anchor : at, at);
            _selecting = true;
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_dragFrom is { } from)
            {
                var moved = e.GetPosition(this) - from.Point;
                if (Math.Max(Math.Abs(moved.X), Math.Abs(moved.Y)) > DragDistance())
                {
                    _dragFrom = null;
                    e.Pointer.Capture(null);
                    _ = DragSelection(from.Press);
                }
                return;
            }
            if (MovePicture(e) || MoveWall(e) || !_selecting) return;
            var at = PositionAt(e.GetPosition(this));
            if (_byWhole != null) ExtendWhole(at);
            else if (at != Editor.Caret) Editor.Select(Editor.Anchor, at);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_dragFrom is { } from)
            {
                _dragFrom = null;
                e.Pointer.Capture(null);
                Editor.MoveTo(from.At);
                e.Handled = true;
                return;
            }
            if (e.InitialPressMouseButton == MouseButton.Left && ReleasePicture()) { e.Handled = true; return; }
            if (e.InitialPressMouseButton == MouseButton.Left && ReleaseWall(keep: true))
            {
                e.Pointer.Capture(null);
                e.Handled = true;
                return;
            }
            if (!_selecting) return;
            _selecting = false;
            _byWhole = null;
            e.Pointer.Capture(null);
            if (e.Pointer.Type == PointerType.Touch) Held?.Invoke();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            LetGo();
            _selecting = false;
            _byWhole = null;
            _dragFrom = null;
            ReleaseWall(keep: false);
        }

        // ---- Touch ----

        private void OnTapped(object? sender, TappedEventArgs e)
        {
            if (!IsOwn(e) || e.Pointer.Type != PointerType.Touch) return;
            var at = PositionAt(e.GetPosition(this));
            // The box of a checklist line. Ticking it needs no keyboard.
            if (at.Offset <= 1 && IsOnFirst(at.Block, e.GetPosition(this).X) && Editor.FlipBox(at.Block)) return;
            if (PictureAt(e.GetPosition(this)) is { } touched && PictureTapped?.Invoke(touched.At, touched.Picture, touched.Rect) == true) return;
            Focus();
            _column = null;
            Editor.MoveTo(at);
            if (!IsReadOnly) _composer.AskForKeyboard();
        }

        // On the first character of a line or in the margin before it, with some room for a finger.
        private bool IsOnFirst(int block, double x)
        {
            double start = CaretRect(new(block, 0)).X, end = CaretRect(new(block, 1)).X;
            return end < start ? x >= end - 6 : x <= end + 6;
        }

        /// <summary>A finger touched a picture, which starts at this position and is drawn here on the surface.
        /// Whoever takes it returns true. Otherwise the tap places the caret.</summary>
        internal Func<NotePosition, NoteNode, Rect, bool>? PictureTapped { get; set; }

        /// <summary>The picture drawn at a point on the surface, or null.</summary>
        internal (NotePosition At, NoteNode Picture, Rect Rect)? PictureAt(Point point)
        {
            CatchUp();
            if (FloatUnder(point) is { } beside) return beside;
            var near = PositionAt(point);
            // The nearest position is at either end of it.
            for (int offset = Math.Max(0, near.Offset - 1); offset <= near.Offset; offset++)
            {
                var at = new NotePosition(near.Block, offset);
                if (Editor.PictureAt(at) is not { } picture) continue;
                if (Shown(at) is var (rect, _) && rect.Contains(point)) return (at, picture, rect);
            }
            return null;
        }

        private IPointer? _finger;

        /// <summary>A finger that was held down, and maybe moved on to select more, has been lifted.</summary>
        internal event Action? Held;

        /// <summary>True while a finger or the mouse is selecting.</summary>
        internal bool IsSelecting => _selecting;

        /// <summary>True while a finger or the mouse has hold of something, or an input method still puts a word together that
        /// the note doesn't have yet.</summary>
        internal bool IsInUse => _compose != null || _selecting || _dragFrom != null || _dragging?.From == this || _grab != null || _wall != null;

        /// <summary>The same about a word in one of the text boxes in here.</summary>
        internal static bool IsComposing(Visual within) => within.GetVisualDescendants().OfType<TextPresenter>().Any(t => t.PreeditText is { Length: > 0 });

        private void OnHolding(object? sender, HoldingRoutedEventArgs e)
        {
            if (!IsOwn(e) || e.HoldingState != HoldingState.Started || e.PointerType != PointerType.Touch) return;
            Focus();
            SelectWord(PositionAt(e.Position));
            if (_finger == null) return;
            // Moving on from here selects more instead of scrolling, a character at a time.
            _byWhole = null;
            _selecting = true;
            _finger.Capture(this);
        }

        // ---- Keys ----

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || !IsOwn(e)) return;
            if (PictureKey(e)) { e.Handled = true; return; }
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift), control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
            if (e.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown)) _column = null;
            e.Handled = control ? ControlKey(e.Key, shift) : PlainKey(e.Key, shift);
        }

        private bool PlainKey(Key key, bool shift)
        {
            var caret = Editor.Caret;
            switch (key)
            {
                case Key.Left or Key.Right:
                    int way = Way(key);
                    Go(Editor.HasSelection && !shift ? way < 0 ? Editor.Start : Editor.End : Step(caret, way), shift);
                    return true;
                case Key.Up: Go(Row(-1), shift, keepColumn: true); return true;
                case Key.Down: Go(Row(1), shift, keepColumn: true); return true;
                case Key.PageUp: Go(Page_(-1), shift, keepColumn: true); return true;
                case Key.PageDown: Go(Page_(1), shift, keepColumn: true); return true;
                case Key.Home: Go(new(caret.Block, RowOf(caret).Start), shift); return true;
                case Key.End: Go(new(caret.Block, RowOf(caret).End), shift); return true;
                case Key.Enter: if (shift) Editor.BreakLine(); else Editor.BreakParagraph(); return true;
                case Key.Back: Editor.Backspace(); return true;
                case Key.Insert: if (shift) _ = Paste(); else _typesOver = !_typesOver; return true;
                case Key.Delete when shift: _ = Cut(); return true;
                case Key.Delete: if (_composer.IsReplacing) Editor.DeleteToReplace(); else Editor.DeleteForward(); return true;
                case Key.Tab: Tab(shift); return true;
                default: return false;
            }
        }

        private bool ControlKey(Key key, bool shift)
        {
            switch (key)
            {
                case Key.Left or Key.Right: Go(Word(Editor.Caret, Way(key)), shift); return true;
                case Key.Home: Go(default, shift); return true;
                case Key.End: Go(Editor.EndOfNote, shift); return true;
                case Key.Up: Go(Editor.Caret is { Offset: 0, Block: > 0 } top ? new(top.Block - 1, 0) : new(Editor.Caret.Block, 0), shift); return true;
                case Key.Down: Go(Editor.Caret.Block + 1 < Editor.Blocks.Count ? new(Editor.Caret.Block + 1, 0) : Editor.EndOfNote, shift); return true;
                case Key.Space when !shift: if (!IsTextOnly) Editor.ClearFormats(); return true;
                case Key.Back: DeleteTo(Word(Editor.Caret, -1)); return true;
                case Key.Delete: DeleteTo(Word(Editor.Caret, 1)); return true;
                case Key.A: Editor.SelectAll(); return true;
                case Key.Z: if (shift) Editor.Redo(); else Editor.Undo(); return true;
                case Key.Y: Editor.Redo(); return true;
                case Key.B: if (IsTextOnly) MarkdownSource.ToggleInline(Editor, "**"); else Editor.ToggleBold(); return true;
                case Key.I: if (IsTextOnly) MarkdownSource.ToggleInline(Editor, "*"); else Editor.ToggleItalic(); return true;
                case Key.U: if (!IsTextOnly) Editor.ToggleDecoration("Underline"); return true;
                case Key.OemPlus when !shift: if (!IsTextOnly) Editor.ToggleSubscript(); return true;
                case Key.C or Key.Insert: _ = Copy(); return true;
                case Key.X: _ = Cut(); return true;
                case Key.V: _ = shift ? PastePlain() : Paste(); return true;
                default: return false;
            }
        }

        private void Go(NotePosition to, bool select, bool keepColumn = false)
        {
            double? column = _column;
            Editor.Select(select ? Editor.Anchor : to, to);
            _column = keepColumn ? column : null;
        }

        private void DeleteTo(NotePosition to)
        {
            if (!Editor.HasSelection) Editor.Select(Editor.Caret, to);
            Editor.DeleteSelection();
        }

        private void Tab(bool back)
        {
            var block = Editor.Blocks[Editor.Caret.Block];
            int cell = NoteTree.DepthOf(Editor.Note, block.Path, NodeKind.TableCell), item = NoteTree.DepthOf(Editor.Note, block.Path, NodeKind.ListItem);
            if (item > cell) { if (back) Editor.Outdent(); else Editor.Indent(); }
            else if (cell > 0) NextCell(block, cell, back);
            else if (!Editor.HasSelection) { if (!back) Editor.Insert("\t"); else if (Editor.Caret.Offset == 0) MoveLines(back); }
            else MoveLines(back);
        }

        // What is selected moves in or out and stays selected. A note of plain text has only its text to do that with.
        private void MoveLines(bool back)
        {
            if (!IsTextOnly) { Editor.IndentLines(back, text => ParagraphLayout.Reading(text) == Avalonia.Media.FlowDirection.RightToLeft); return; }
            int first = Editor.Start.Block, last = Editor.LastSelected;
            bool selected = Editor.HasSelection;
            MarkdownSource.EachLine(Editor, line => !back ? line.Length > 0 ? "\t" + line : line : line.StartsWith('\t') ? line[1..] : line);
            if (selected) Editor.Select(new(first, 0), new(last, int.MaxValue));
        }

        private void NextCell(NoteBlock block, int cell, bool back)
        {
            int table = cell - 3, step = back ? -1 : 1, at = Editor.Caret.Block;
            int[] own = [.. block.Path.Take(cell)];
            bool SameTable(int i) => i >= 0 && i < Editor.Blocks.Count && Editor.Blocks[i].Path.Length > cell && Editor.Blocks[i].Path.Take(table + 1).SequenceEqual(own.Take(table + 1));
            while (SameTable(at) && Editor.Blocks[at].Path.Take(cell).SequenceEqual(own)) at += step;
            if (SameTable(at))
            {
                if (back) at = NoteTree.FirstBlock(Editor.Blocks, [.. Editor.Blocks[at].Path.Take(cell)], cell);
                Editor.MoveTo(new(at, 0));
            }
            else if (!back && Editor.InsertRow(below: true))
            {
                // The new row starts at its first cell, whichever column it was made from.
                int[] first = [.. Editor.Blocks[Editor.Caret.Block].Path.Take(cell)];
                first[cell - 1] = 0;
                Editor.MoveTo(new(NoteTree.FirstBlock(Editor.Blocks, first, cell), 0));
            }
        }

        // ---- Steps ----

        // Which way through the text an arrow key goes. A right-to-left line goes on to the left.
        private int Way(Key key)
        {
            CatchUp();
            return (key == Key.Left) == (Find(Editor.Caret.Block).Place.Text?.IsRightToLeft == true) ? 1 : -1;
        }

        private string TextOf(int block) => Editor.Blocks[block].IsParagraph ? NoteInlines.Text(Editor.Blocks[block].Node) : "￼";

        private NotePosition Step(NotePosition from, int way)
        {
            string text = TextOf(from.Block);
            // Nobody sees where in the line a picture beside it is.
            while (Editor.IsFloat(way < 0 ? new(from.Block, from.Offset - 1) : from)) from = new(from.Block, from.Offset + way);
            if (way < 0) return from.Offset > 0 ? new(from.Block, TextSteps.Previous(text, from.Offset)) : from.Block > 0 ? new(from.Block - 1, int.MaxValue) : from;
            return from.Offset < text.Length ? new(from.Block, TextSteps.Next(text, from.Offset)) : from.Block + 1 < Editor.Blocks.Count ? new(from.Block + 1, 0) : from;
        }

        private static int KindOf(string text, int at)
        {
            // A mark and the two joiners belong to the character before them, be it a letter or an emoji, and so
            // does what a joiner ties to it.
            while (at > 0 && !char.IsWhiteSpace(text[at - 1]) && (IsMark(text[at]) || text[at - 1] == '\u200D' || char.IsLowSurrogate(text[at]) || IsSkinTone(at))) at--;
            char c = text[at];
            return char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || char.IsSurrogate(c) || IsMark(c) || c is '_' or '\'' or '’' ? 1 : 2;

            bool IsSkinTone(int i) => text[i] == '\uD83C' && i + 1 < text.Length && text[i + 1] is >= '\uDFFB' and <= '\uDFFF';
            static bool IsMark(char c) => c is '\u200C' or '\u200D' ||
                char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
        }

        private NotePosition Word(NotePosition from, int way)
        {
            string text = TextOf(from.Block);
            int at = from.Offset;
            if (way < 0)
            {
                if (at == 0) return Step(from, -1);
                while (at > 0 && KindOf(text, at - 1) == 0) at--;
                for (int kind = at > 0 ? KindOf(text, at - 1) : 0; at > 0 && KindOf(text, at - 1) == kind; at--) { }
            }
            else
            {
                if (at == text.Length) return Step(from, 1);
                for (int kind = KindOf(text, at); at < text.Length && kind != 0 && KindOf(text, at) == kind; at++) { }
                while (at < text.Length && KindOf(text, at) == 0) at++;
            }
            return new(from.Block, at);
        }

        private void SelectWord(NotePosition at)
        {
            var (start, end) = WordAt(at);
            if (start == end) Editor.MoveTo(at); else Editor.Select(start, end);
        }

        /// <summary>The word, or the run of spaces or marks, a position is in.</summary>
        private (NotePosition Start, NotePosition End) WordAt(NotePosition at)
        {
            string text = TextOf(at.Block);
            if (text.Length == 0) return (at, at);
            int start = Math.Min(at.Offset, text.Length - 1);
            if (start > 0 && at.Offset > 0 && KindOf(text, start) != 1 && KindOf(text, at.Offset - 1) == 1) start--;   // just past the word
            int kind = KindOf(text, start), end = start;
            while (start > 0 && KindOf(text, start - 1) == kind) start--;
            while (end < text.Length && KindOf(text, end) == kind) end++;
            return (new(at.Block, start), new(at.Block, end));
        }

        // A drag that goes on from a double or triple click grows by whole words or lines, from the one it took first.
        private (NotePosition Start, NotePosition End, bool Lines)? _byWhole;

        private (NotePosition Start, NotePosition End) WholeAt(NotePosition at, bool lines) =>
            lines ? (new(at.Block, 0), new(at.Block, Editor.Blocks[at.Block].Length)) : WordAt(at);

        private void ExtendWhole(NotePosition at)
        {
            if (_byWhole is not { } first) return;
            var (start, end) = WholeAt(at, first.Lines);
            if (at.CompareTo(first.Start) < 0) Editor.Select(first.End, start);
            else Editor.Select(first.Start, end.CompareTo(first.End) > 0 ? end : first.End);
        }

        private (int Start, int End) RowOf(NotePosition at) =>
            Find(at.Block).Place.Text?.RowAt(ShownOffset(at)) is { } row ? (NoteOffset(at.Block, row.Start), NoteOffset(at.Block, row.End)) : (0, 1);

        /// <summary>The place one row up or down, nearest to the column the caret set out from.</summary>
        private NotePosition Row(int way)
        {
            var caret = CaretRect(Editor.Caret);
            _column ??= caret.X;
            double y = way < 0 ? caret.Y - 1 : caret.Bottom + 1;
            // Past whatever stands between the rows, such as the edge of a table or the rest of a tall cell.
            for (; y + _offset > 0 && y + _offset < Total; y += way * 3)
            {
                var at = PositionAt(new(_column.Value, y));
                var there = CaretRect(at);
                if (way < 0 ? there.Center.Y < caret.Y : there.Center.Y > caret.Bottom) return at;
            }
            return way < 0 ? default : Editor.EndOfNote;
        }

        private NotePosition Page_(int way)
        {
            var caret = CaretRect(Editor.Caret);
            _column ??= caret.X;
            double step = way * PageScrollSize.Height, before = _offset;
            Offset = new(_across, Math.Clamp(_offset + step, 0, Math.Max(0, Total - _viewport.Height)));
            // Past the rest of a tall cell or picture, where there is no other place for the caret.
            for (double y = Math.Clamp(caret.Center.Y, 4, Math.Max(4, _viewport.Height - 4)); y + _offset > 0 && y + _offset < Total; y += way * 3)
            {
                var at = PositionAt(new(_column.Value, y));
                if (way < 0 ? at < Editor.Caret : at > Editor.Caret) return at;
                if (_offset == before || caret.Bottom < 0 || caret.Y > _viewport.Height) break;
            }
            // With no further to scroll, or from out of sight, the caret goes the rest of the way.
            return PositionAt(new(_column.Value, (way < 0 ? Top : _tops[^1] - 1) - _offset));
        }

        // ---- Clipboard ----

        // What was copied last, so that pasting it here keeps its formatting.
        // The sketches and recordings in it come along: cutting one can remove it from the notepad.
        private static (string Text, NoteNode Note, List<Attachment> Held)? _copied;

        /// <summary>The note keeps text and nothing else, as one in markdown does.</summary>
        internal Func<bool>? TextOnly { get; set; }
        private bool IsTextOnly => TextOnly?.Invoke() == true;

        /// <summary>Finds the sketch or recording that a picture stands for, by its hash.</summary>
        internal new Func<string, Attachment?>? Holding { get; set; }

        /// <summary>Takes one that comes with a paste, to be saved with the note.</summary>
        internal Action<Attachment>? TakeIn { get; set; }

        /// <summary>Told when the clipboard did not take what was to be copied.</summary>
        internal Action? CopyFailed { get; set; }

        /// <summary>Adds a copy's other forms, such as HTML and RTF for other apps. The surface itself knows only text.</summary>
        internal Action<DataTransferItem, NoteNode>? CopyFormats { get; set; }

        /// <summary>What other apps get of a copy or a drag, with words for what they can't play. A paste into a note of
        /// this app still gets the copy itself.</summary>
        internal Func<NoteNode, NoteNode>? GoingOut { get; set; }

        /// <summary>After a copy, not a cut, with the drawings and recordings in it.</summary>
        internal Action<IReadOnlyList<Attachment>>? Copied { get; set; }

        internal async Task Cut()
        {
            if (IsReadOnly || !Editor.HasSelection) return;
            var (note, anchor, caret) = (Editor.Note, Editor.Anchor, Editor.Caret);
            // Only now is it safe to remove the text. After an edit in the meantime it is something else that is selected.
            if (await Copy(isCut: true) && ReferenceEquals(note, Editor.Note) && anchor == Editor.Anchor && caret == Editor.Caret) Editor.DeleteSelection();
        }

        /// <summary>False when nothing was copied.</summary>
        internal Task<bool> Copy() => Copy(isCut: false);

        private async Task<bool> Copy(bool isCut)
        {
            if (!Editor.HasSelection) return false;
            var note = Editor.Copy();
            var gone = GoingOut?.Invoke(note) ?? note;
            string text = TextOf(gone);
            var held = new List<Attachment>();
            foreach (var picture in note.Descendants())
                if (picture.Kind == NodeKind.Image && Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) && Holding?.Invoke(hash) is { } attachment)
                    held.Add(attachment);
            try
            {
                if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) throw new InvalidOperationException("There is no clipboard.");
                if (CopyFormats == null) await clipboard.SetTextAsync(text);
                else await clipboard.SetDataAsync(Parcel(text, gone));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                CopyFailed?.Invoke();
                return false;
            }
            _copied = (text, note, held);
            if (!isCut) Copied?.Invoke(held);
            return true;
        }

        /// <summary>Asked to paste before the text is, unless it was copied here. Whoever takes it returns true.</summary>
        internal Func<IClipboard, Task<bool>>? Pasting { get; set; }

        internal async Task Paste()
        {
            if (IsReadOnly || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            string? text = await clipboard.TryGetTextAsync();
            if (text is { Length: > 0 } && !IsTextOnly && _copied is { } copied && copied.Text == text)
            {
                if (IsReadOnly) return;   // another note since the clipboard was asked
                if (TakeIn != null) copied.Held.ForEach(TakeIn);
                Editor.Paste(copied.Note);
            }
            else if (Pasting != null && await Pasting(clipboard)) return;
            else if (text is { Length: > 0 }) Editor.Insert(text);
        }

        /// <summary>Ctrl+Shift+V: the clipboard's text alone, which takes the look of the line it goes into.</summary>
        internal async Task PastePlain()
        {
            if (IsReadOnly || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            string? text = await clipboard.TryGetTextAsync();
            if (text is { Length: > 0 } && !IsReadOnly) Editor.Insert(text);
        }

        private static string TextOf(NoteNode note)
        {
            string text = NoteText.Of(note).Replace("\r\n", Environment.NewLine);
            // A part of one line is copied without a line end.
            return note.Children.Count == 1 && note.Children[0].Kind == NodeKind.Paragraph ? text[..^Environment.NewLine.Length] : text;
        }

        /// <summary>Text, with the other forms other apps read, as a copy or a drag hands it out.</summary>
        private DataTransfer Parcel(string text, NoteNode note, Action<DataTransferItem>? more = null)
        {
            var item = DataTransferItem.Create(DataFormat.Text, text);
            CopyFormats?.Invoke(item, note);
            more?.Invoke(item);
            var parcel = new DataTransfer();
            parcel.Add(item);
            return parcel;
        }

        // ---- Dragging text ----

        /// <summary>How far the mouse goes before a press in the selection is a drag. The Linux app gives the desktop's setting.</summary>
        internal static Func<double> DragDistance { get; set; } = () => 4;

        private (PointerPressedEventArgs Press, Point Point, NotePosition At)? _dragFrom;

        // The drag a note started, so that a drop back into a note moves the text instead of copying it.
        private static readonly DataFormat<string> OwnDrag = DataFormat.CreateStringApplicationFormat("killernotes-text-drag");
        private static (string Mark, NoteSurface From, NoteNode Note, NotePosition Start, NotePosition End, bool Taken)? _dragging;

        /// <summary>Whether a drag is one a note started in this process. Its drop belongs to the note it lands in.</summary>
        internal static bool IsOwnDrag(IDataTransfer data) => _dragging is { } own && data.TryGetValue(OwnDrag) == own.Mark;

        private bool InSelection(NotePosition at) => Editor.CellBlock is { } cells ? Editor.InCellBlock(cells, at.Block)
            : Editor.HasSelection && at.CompareTo(Editor.Start) > 0 && at.CompareTo(Editor.End) < 0;

        private async Task DragSelection(PointerPressedEventArgs press)
        {
            if (!Editor.HasSelection || StartDrag is not { } startDrag) return;
            var (note, start, end) = (Editor.Note, Editor.Start, Editor.End);
            var copy = Editor.Copy();
            string mark = Guid.NewGuid().ToString("N");
            var gone = GoingOut?.Invoke(copy) ?? copy;
            var parcel = Parcel(TextOf(gone), gone, item => item.Set(OwnDrag, mark));
            _dragging = (mark, this, copy, start, end, false);
            // A drop anywhere in this window is this app's: only another app's Move takes the text out of the note.
            var window = TopLevel.GetTopLevel(this);
            void Landed(object? sender, DragEventArgs e) { if (_dragging is { } own && IsOwnDrag(e.DataTransfer)) _dragging = own with { Taken = true }; }
            window?.AddHandler(DragDrop.DropEvent, Landed, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            DragDropEffects done;
            try { done = await startDrag(press, parcel, IsReadOnly ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { done = DragDropEffects.None; }
            finally { window?.RemoveHandler(DragDrop.DropEvent, Landed); }
            bool taken = _dragging is { Taken: true };
            _dragging = null;
            // Another app that moved it takes it out of the note, unless the note changed under the drag.
            if (taken || done != DragDropEffects.Move || IsReadOnly || !ReferenceEquals(note, Editor.Note)) return;
            Editor.Select(start, end);
            Editor.DeleteSelection();
        }

        private void OnDragOver(object? sender, DragEventArgs e)
        {
            if (_dragging is not { } own || !IsOwnDrag(e.DataTransfer)) return;
            bool copy = e.KeyModifiers.HasFlag(KeyModifiers.Control) || !ReferenceEquals(own.From, this);
            e.DragEffects = IsReadOnly ? DragDropEffects.None : e.DragEffects & (copy ? DragDropEffects.Copy : DragDropEffects.Move);
            e.Handled = true;
        }

        /// <summary>A drag from a note let go in this one: the text moves here, or with Control a copy goes here. One undo takes it back.</summary>
        private void OnDrop(object? sender, DragEventArgs e)
        {
            if (_dragging is not { } own || !IsOwnDrag(e.DataTransfer)) return;
            e.Handled = true;
            _dragging = own with { Taken = true };
            if (IsReadOnly) { e.DragEffects = DragDropEffects.None; return; }
            var at = PositionAt(e.GetPosition(this));
            bool move = ReferenceEquals(own.From, this) && !e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (move)
            {
                Editor.Select(own.Start, own.End);
                bool onItself = Editor.CellBlock is { } cells ? Editor.InCellBlock(cells, at.Block) : at.CompareTo(own.Start) >= 0 && at.CompareTo(own.End) <= 0;
                if (onItself) { e.DragEffects = DragDropEffects.None; return; }
            }
            Editor.Group(() =>
            {
                if (move)
                {
                    // A drop place after the moved text is kept counted from the end of the note, which taking the
                    // text out leaves as it was, however its lines join or go. One among the cells of a block, in a
                    // cell beside them, stays where it is in the table.
                    var blocks = Editor.Blocks;
                    var path = blocks[at.Block].Path;
                    bool after = at.CompareTo(own.End) > 0, beside = !after && at.CompareTo(own.Start) > 0;
                    var (linesBelow, fromLineEnd) = (blocks.Count - 1 - at.Block, blocks[at.Block].Length - at.Offset);
                    Editor.DeleteSelection();
                    if (after)
                    {
                        int line = Editor.Blocks.Count - 1 - linesBelow;
                        at = new(line, Editor.Blocks[line].Length - fromLineEnd);
                    }
                    else if (beside) at = new(Enumerable.Range(0, Editor.Blocks.Count).First(i => Editor.Blocks[i].Path.SequenceEqual(path)), at.Offset);
                }
                Editor.MoveTo(at);
                if (Editor.Paste(own.Note)) Editor.Select(at, Editor.Caret);
            });
            e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        }
    }
}
