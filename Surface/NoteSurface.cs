using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    /// <summary>
    /// A rich note on the screen, to read and to edit. It draws what the engine's NoteEditor holds and
    /// turns keys, mouse, touch and input methods into the editor's commands. Put it in a ScrollViewer.
    ///
    /// Only what is near the screen is laid out. The rest of a long note has a guessed height until it
    /// is scrolled to, and the text on the screen stays still when a guess turns out wrong.
    /// </summary>
    internal sealed partial class NoteSurface : Control, ILogicalScrollable
    {
        internal static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<NoteSurface>();
        internal static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<NoteSurface>();
        internal static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<NoteSurface>();

        internal static readonly StyledProperty<Color> AccentProperty = AvaloniaProperty.Register<NoteSurface, Color>(nameof(Accent), Color.Parse("#2F7BD6"));

        internal static readonly StyledProperty<Thickness> PageProperty = AvaloniaProperty.Register<NoteSurface, Thickness>(nameof(Page), new Thickness(12, 8, 12, 24));

        private readonly DispatcherTimer _blink;
        private NoteNode _shown;                 // the note, with any text being composed in it
        private NoteLook? _look;
        private List<BlockLayout> _blocks = [];  // one for each element at the top of the note
        private double[] _tops = [0];            // where each starts, and where the last one ends
        private int[] _firsts = [0];             // the number of the first caret block in each
        private double _width;
        private bool _caretOn = true, _followCaret;

        internal NoteSurface(NoteNode note)
        {
            Editor = new NoteEditor(note);
            _shown = _spelled = Editor.Note;
            Editor.Changed += EditorChanged;
            Focusable = true;
            // The caret shows the focus. Without a template of its own, Avalonia draws its default frame.
            FocusAdorner = new Avalonia.Controls.Templates.FuncTemplate<Control>(() => new Border { IsVisible = false });
            ClipToBounds = true;
            Cursor = new Cursor(StandardCursorType.Ibeam);
            _blink = new DispatcherTimer(TimeSpan.FromMilliseconds(530), DispatcherPriority.Background, (_, _) => { _caretOn = !_caretOn; InvalidateVisual(); });
            _blink.Stop();
            ConnectInput();
        }

        internal NoteEditor Editor { get; }

        internal FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
        internal double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
        internal IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

        /// <summary>The color of links and, faintly, of what is selected.</summary>
        internal Color Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

        /// <summary>What is behind the selection when that isn't a faint accent: Light's highlighter ink, where the accent is dark.</summary>
        internal Color? SelectionInk { get; set { if (field == value) return; field = value; LayOutAgain(); } }

        /// <summary>How strong the faint accent behind the selection is: a third, or less where the words couldn't be read on that.</summary>
        internal byte SelectionStrength { get; set { if (field == value) return; field = value; LayOutAgain(); } } = 0x55;

        /// <summary>The empty space around the note. It scrolls with it.</summary>
        internal Thickness Page { get => GetValue(PageProperty); set => SetValue(PageProperty, value); }

        /// <summary>How wide the page is when that is not as wide as the view, which then also moves sideways.
        /// NaN for a page that fits.</summary>
        internal double PageWidth
        {
            get => _pageWidth;
            set
            {
                if (value.Equals(_pageWidth)) return;
                _pageWidth = value;
                InvalidateArrange();
                InvalidateVisual();
            }
        }

        private double _pageWidth = double.NaN;
        private double Paper => double.IsFinite(_pageWidth) ? Math.Max(_pageWidth, _viewport.Width) : _viewport.Width;

        /// <summary>Something that stands above the first line and scrolls away with it, such as a title.</summary>
        internal Control? Header
        {
            get => _header;
            set
            {
                if (_header != null) { LogicalChildren.Remove(_header); VisualChildren.Remove(_header); }
                _header = value;
                if (value != null) { LogicalChildren.Add(value); VisualChildren.Add(value); value.RenderTransform = _headerPlace; }
                InvalidateMeasure();
            }
        }

        /// <summary>Gives what the app draws itself in place of a picture, or null for the picture. It is asked whenever
        /// the line is laid out, so it has to give the same one each time.</summary>
        internal Func<NoteNode, IDrawnPicture?>? DrawPicture { get; set { field = value; LayOutAgain(); } }

        /// <summary>The color of every table line. Without it they have the color they were stored with.</summary>
        internal IBrush? TableLines { get; set { if (Equals(field, value)) return; field = value; LayOutAgain(); } }

        /// <summary>A selection shown as a solid band with its letters in one color, as Windows 98 did. Without it the
        /// selection is a see-through wash of the accent over the text in its own colors.</summary>
        internal (IBrush Band, IBrush Ink)? SolidSelection { get; set { if (Equals(field, value)) return; field = value; InvalidateVisual(); } }

        /// <summary>The ground of a table's header. Without it that is a faint shade of the text color.</summary>
        internal IBrush? TableHeader { get; set { if (Equals(field, value)) return; field = value; LayOutAgain(); } }

        /// <summary>The note's colors are the theme's as it is now, as in the Markdown preview, so a ground is drawn even
        /// when it looks like the page of a theme. Without it such a ground is taken for the theme the note was saved in.</summary>
        internal bool LiveColors { get; set { if (field == value) return; field = value; LayOutAgain(); } }

        private NoteNode? _preview;

        /// <summary>Shows the note as it would be after a change that nobody has confirmed, or as it is. Only the look of
        /// what is in it may differ.</summary>
        internal void Preview(NoteNode? note)
        {
            _preview = note;
            Refresh();
        }

        private Control? _header;
        private readonly TranslateTransform _headerPlace = new();

        /// <summary>A note that can be read, selected and copied, and not changed.</summary>
        internal bool IsReadOnly { get => Editor.IsReadOnly; set => Editor.IsReadOnly = value; }

        // An app that runs right to left draws its controls mirrored. This one draws letters.
        protected override bool BypassFlowDirectionPolicies => true;

        internal NoteLook Look => _look ??= new NoteLook(FontFamily, FontSize, Foreground ?? Brushes.Black, new ImmutableSolidColorBrush(Accent),
            new ImmutableSolidColorBrush(SelectionInk is { } ink ? new Color(0x99, ink.R, ink.G, ink.B) : new Color(SelectionStrength, Accent.R, Accent.G, Accent.B)), Brushes.Gray) { Direction = FlowDirection, Tints = _tints, Drawn = DrawPicture, Lines = TableLines, Header = TableHeader, Live = LiveColors }.For(Editor.Note);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != FontFamilyProperty && change.Property != FontSizeProperty && change.Property != ForegroundProperty && change.Property != AccentProperty && change.Property != PageProperty && change.Property != FlowDirectionProperty) return;
            LayOutAgain();
        }

        private void LayOutAgain()
        {
            _look = null;
            _blocks.Clear();
            _numbers.Clear();
            InvalidateArrange();
        }

        private void EditorChanged()
        {
            if (_compose != null)
            {
                // Something else happened while text was being composed, such as a click elsewhere.
                _compose = null;
                _composer.Abandon();
            }
            ForgetPicture();
            _wall = null;   // a width taken from the note as it was would undo the edit
            _preview = null;
            FollowTyping();
            _column = null;   // Go puts it back for Up and Down
            _caretOn = true;
            _followCaret = true;
            Refresh();
        }

        private void Refresh()
        {
            _shown = _preview ?? Composed();
            InvalidateArrange();
            InvalidateVisual();
            TellInputMethod();
        }

        // ---- Layout ----

        protected override Size MeasureOverride(Size available)
        {
            var size = new Size(double.IsFinite(available.Width) ? available.Width : 400, double.IsFinite(available.Height) ? available.Height : 300);
            _header?.Measure(new Size(Math.Max(0, size.Width - Left - Right), double.PositiveInfinity));
            return size;
        }

        protected override Size ArrangeOverride(Size size)
        {
            // An on-screen keyboard that opens, or a phone that is turned, must not hide the caret.
            if (size != _viewport && IsFocused && !_followCaret && _blocks.Count > 0 && CaretRect(Editor.Caret) is var caret)
                _followCaret = caret.Bottom > 0 && caret.Y < _viewport.Height;
            _viewport = size;
            UpdateLayout(Paper);
            SlideTo(_across);
            _header?.Arrange(new(Left, Page.Top, Math.Max(0, size.Width - Left - Right), _header.DesiredSize.Height));
            if (_tops[0] != Top) Stack();
            if (_followCaret)
            {
                _followCaret = false;
                // What comes onto the screen on the way is laid out, and moves the caret off it again where it is taller than its guess.
                for (int i = 0; i < 5; i++)
                {
                    ShowCaret();
                    LayOutScreen();
                    if (CaretRect(Editor.Caret) is var stands && stands.Y >= 0 && stands.Bottom <= _viewport.Height) break;
                }
            }
            LayOutScreen();
            ScrollInvalidated?.Invoke(this, EventArgs.Empty);
            _composer.RaisePlace();
            return size;
        }

        /// <summary>Takes in an edit: the elements whose node is still the same object keep their layout.</summary>
        private void UpdateLayout(double width)
        {
            var nodes = _shown.Children;
            bool fresh = width != _width || _blocks.Count == 0;
            _width = width;
            if ((fresh || !ReferenceEquals(_shown, _laidOut)) && CountLines())
            {
                fresh = true;
                InvalidateMeasure();   // the header stands in line with the text
            }
            if (!fresh && _blocks.Count == nodes.Count && ReferenceEquals(_shown, _laidOut)) return;
            // Every height is about to change, so the place in the note is kept and not the distance to it.
            var (first, part) = fresh && _laidOut != null && _offset > _tops[0] ? Place() : (-1, 0);
            if (fresh) _blocks.Clear();

            int same = 0, end = 0;
            while (same < nodes.Count && same < _blocks.Count && ReferenceEquals(_blocks[same].Node, nodes[same])) same++;
            while (end < nodes.Count - same && end < _blocks.Count - same && ReferenceEquals(_blocks[^(end + 1)].Node, nodes[^(end + 1)])) end++;
            int replaced = _blocks.Count - end;
            // A picture that is dragged from one line to another leaves everything between them as it was.
            var kept = new Dictionary<NoteNode, BlockLayout>();
            for (int i = same; i < replaced; i++) kept.TryAdd(_blocks[i].Node, _blocks[i]);
            var changed = new List<BlockLayout>();
            bool few = nodes.Skip(same).Take(nodes.Count - end - same).Count(n => !kept.ContainsKey(n)) <= 4;
            for (int i = same; i < nodes.Count - end; i++)
                changed.Add(kept.TryGetValue(nodes[i], out var block) ? block
                    : few ? Exact(nodes[i], replaced > same ? _blocks[Math.Min(i, replaced - 1)] : null, Enough(_tops[Math.Min(i, _blocks.Count)]), [])
                    : BlockLayout.Guess(nodes[i], Look, Inner));
            _blocks = [.. _blocks.Take(same), .. changed, .. _blocks.Skip(_blocks.Count - end)];
            _laidOut = _shown;

            _firsts = new int[_blocks.Count + 1];
            foreach (var block in _preview == null ? Editor.Blocks : NoteTree.BlocksOf(_shown)) _firsts[block.Path[0] + 1]++;
            for (int i = 0; i < _blocks.Count; i++) _firsts[i + 1] += _firsts[i];
            PassFloatsDown();
            Stack();
            if (first < 0 || _blocks.Count == 0) return;
            first = Math.Min(first, _blocks.Count - 1);
            _offset = _tops[first];
            _offset += Sure(first).Height * part;
        }

        /// <summary>The element at the top of the screen, and how much of it is above.</summary>
        private (int Element, double Part) Place()
        {
            int at = Array.BinarySearch(_tops, _offset);
            at = Math.Clamp(at >= 0 ? at : ~at - 1, 0, Math.Max(0, _tops.Length - 2));
            double height = at + 1 < _tops.Length ? _tops[at + 1] - _tops[at] : 0;
            return (at, height > 0 ? Math.Clamp((_offset - _tops[at]) / height, 0, 1) : 0);
        }

        private NoteNode? _laidOut;

        private double Inner => Math.Max(40, _width - Left - Right);

        private BlockLayout Exact(NoteNode node, BlockLayout? was, double enough, Beside[] from) => new(node, Look.Plain.Inside(_shown), Look, Inner, was, enough, from);

        private BlockLayout Again(int element, double enough) => _blocks[element] = Exact(_blocks[element].Node, _blocks[element], enough, _blocks[element].From);

        /// <summary>Tells each element what reaches down into it from above. All of those are laid out, on the screen or
        /// not, and no other element ever has to know.</summary>
        private void PassFloatsDown()
        {
            Beside[] from = [];
            for (int i = 0; i < _blocks.Count; i++)
            {
                var block = _blocks[i];
                if ((block.IsGuess && (block.HasFloats || from.Length > 0)) || !block.From.SequenceEqual(from))
                    _blocks[i] = block = Exact(block.Node, block, double.PositiveInfinity, from);
                from = block.Below;
            }
        }

        /// <summary>The first element that has something to draw at a height. One above it can have a picture that
        /// reaches down here.</summary>
        private int FirstAt(double y)
        {
            int at = ElementAt(y);
            while (at > 0 && _blocks[at].From.Length > 0) at--;
            return at;
        }

        /// <summary>How far down an element has to be right: past the screen, with a few lines to spare for
        /// the caret to go to.</summary>
        private double Enough(double top) => _offset + _viewport.Height + FontSize * 6 - top;

        /// <summary>Where the first line starts.</summary>
        private double Top => Page.Top + (_header?.DesiredSize.Height ?? 0);

        private void Stack()
        {
            if (_tops.Length != _blocks.Count + 1) _tops = new double[_blocks.Count + 1];
            _tops[0] = Top;
            for (int i = 0; i < _blocks.Count; i++) _tops[i + 1] = _tops[i] + _blocks[i].Height;
        }

        private BlockLayout Sure(int element)
        {
            if (!_blocks[element].IsGuess) return _blocks[element];
            Again(element, Enough(_tops[element]));
            Stack();
            return _blocks[element];
        }

        // ---- What an edit left to lay out below the screen ----

        private const double Piece = 800;
        private bool _finishing, _attached;

        private void FinishSoon()
        {
            if (_finishing || !_blocks.Exists(b => double.IsFinite(b.Ready))) return;
            _finishing = true;
            Dispatcher.UIThread.Post(FinishPiece, DispatcherPriority.Background);
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _attached = true;
            InvalidateArrange();
        }

        private void FinishPiece()
        {
            _finishing = false;
            // The next layout starts it again. In a closed window there may be no fonts left to do it with.
            if (!ReferenceEquals(_laidOut, _shown) || !_attached) return;
            int at = _blocks.FindIndex(b => double.IsFinite(b.Ready));
            if (at < 0) return;
            var was = _blocks[at];
            double offset = _offset;
            Again(at, was.Ready + Piece);
            // What is on the screen stays where it is when this is above it.
            if (_tops[at] + was.Height <= _offset) _offset += _blocks[at].Height - was.Height;
            Stack();
            LayOutScreen();
            if (_offset != offset) InvalidateVisual();
            RaiseScrollInvalidated(EventArgs.Empty);
        }

        private int ElementAt(double y)
        {
            int at = Array.BinarySearch(_tops, 0, _blocks.Count, y);
            return Math.Clamp(at >= 0 ? at : ~at - 1, 0, _blocks.Count - 1);
        }

        /// <summary>Moves what is on the screen down by a distance. What comes in above it is laid out on
        /// the way, so the distance is right even where the heights were guesses.</summary>
        private void ScrollUp(double distance)
        {
            int at = ElementAt(_offset);
            distance -= _offset - _tops[at];
            while (distance > 0 && at > 0)
            {
                if (_blocks[--at].IsGuess) Again(at, double.PositiveInfinity);
                distance -= _blocks[at].Height;
            }
            Stack();
            _offset = Math.Max(0, _tops[at] - distance);
        }

        private void LayOutScreen()
        {
            _offset = Math.Clamp(_offset, 0, Math.Max(0, Total - _viewport.Height));
            int first = ElementAt(_offset);
            Sure(first);
            bool changed = false;
            double y = _tops[first];
            for (int i = first; i < _blocks.Count && y < _offset + _viewport.Height; i++)
            {
                if (_blocks[i].IsGuess || _blocks[i].Ready < _offset + _viewport.Height - y) { Again(i, Enough(y)); changed = true; }
                y += _blocks[i].Height;
            }
            if (changed) Stack();
            _offset = Math.Clamp(_offset, 0, Math.Max(0, Total - _viewport.Height));
            _headerPlace.Y = -_offset;
            FinishSoon();
        }

        // ---- Scrolling ----

        private Size _viewport;
        private double _offset;
        private double _across;   // how far a page wider than the view has moved to the left

        // A picture beside the last line can be taller than it.
        private double Total => _tops[^1] + (_blocks.Count > 0 ? _blocks[^1].Below.Select(b => b.Rect.Bottom).DefaultIfEmpty(0).Max() : 0) + Page.Bottom;

        /// <summary>Where the page's own left edge is drawn, plus the empty space beside the text.</summary>
        private double TextLeft => Left - _across;

        private void SlideTo(double across)
        {
            across = Math.Clamp(across, 0, Math.Max(0, Paper - _viewport.Width));
            _column += _across - across;   // Up and Down keep to the same letters
            _across = across;
        }

        public event EventHandler? ScrollInvalidated;
        public Size Extent => new(Paper,Math.Max(_viewport.Height, Total));
        public Size Viewport => _viewport;
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; } = true;
        public bool IsLogicalScrollEnabled => true;
        public Size ScrollSize => new(Math.Round(FontSize * 4), Math.Round(FontSize * 1.35 * 3));
        public Size PageScrollSize => new(Math.Max(20, _viewport.Width - 40), Math.Max(20, _viewport.Height - 40));

        public Vector Offset
        {
            get => new(_across, _offset);
            set
            {
                bool down = Math.Abs(value.Y - _offset) >= 0.01, across = Math.Abs(value.X - _across) >= 0.01;
                if (!down && !across || _blocks.Count == 0) return;
                if (across) SlideTo(value.X);
                if (down)
                {
                    double up = _offset - value.Y;
                    // Dragging the scroll bar goes straight to a place. Anything shorter is a distance.
                    if (up > 0 && up < _viewport.Height * 2 && value.Y > 0) ScrollUp(up); else _offset = value.Y;
                    LayOutScreen();
                }
                InvalidateVisual();
                RaiseScrollInvalidated(EventArgs.Empty);
                _composer.RaisePlace();
            }
        }

        public bool BringIntoView(Control target, Rect targetRect) => false;
        public Control? GetControlInDirection(NavigationDirection direction, Control? from) => null;
        public void RaiseScrollInvalidated(EventArgs e) => ScrollInvalidated?.Invoke(this, e);

        private void ShowCaret()
        {
            int element = ElementOf(Editor.Caret.Block);
            Sure(element);
            LayOutScreen();
            // The caret may have gone below what is right so far.
            while (Find(Editor.Caret.Block).Place is { Text: { } text } place && text.Caret(ShownOffset(Editor.Caret)).Bottom is var bottom && bottom > text.Ready)
            {
                Again(element, place.Rect.Y + bottom + 1);
                Stack();
            }
            var caret = CaretRect(Editor.Caret);
            if (caret.Y < 4) _offset = _offset + caret.Y <= Top ? 0 : _offset + caret.Y - 4;
            else if (caret.Bottom > _viewport.Height - 4) _offset += Math.Min(caret.Bottom - _viewport.Height + 4, caret.Y - 4);
            // Sideways it shows some of what is ahead, and goes all the way back as soon as the caret fits there.
            double ahead = Math.Min(80, _viewport.Width / 4), x = caret.X + _across;
            if (x + ahead <= _viewport.Width) SlideTo(0);
            else if (caret.X < Left) SlideTo(x - Left - ahead);
            else if (caret.X > _viewport.Width - Right - 4) SlideTo(x - _viewport.Width + Right + ahead);
        }

        // ---- Places ----

        private int ElementOf(int block)
        {
            int at = Array.BinarySearch(_firsts, 0, _blocks.Count, block);
            return Math.Clamp(at >= 0 ? at : ~at - 1, 0, _blocks.Count - 1);
        }

        private (PlacedBlock Place, Point At) Find(int block)
        {
            int element = ElementOf(block);
            var place = Sure(element).Places[block - _firsts[element]];
            return (place, place.Rect.Position + new Point(TextLeft, _tops[element] - _offset));
        }

        /// <summary>For questions that come before the next layout, such as those of a keyboard.</summary>
        private void CatchUp()
        {
            if (_blocks.Count == 0 || !ReferenceEquals(_laidOut, _shown)) UpdateLayout(_width);
        }

        /// <summary>Where the caret stands for a position, on the surface as it is scrolled now.</summary>
        internal Rect CaretRect(NotePosition position)
        {
            CatchUp();
            var (place, at) = Find(position.Block);
            if (place.Text == null) return new(at.X + (position.Offset > 0 ? place.Rect.Width : 0), at.Y, 1, place.Rect.Height);
            return place.Text.Caret(ShownOffset(position)).Translate(at);
        }

        /// <summary>The place in the note nearest to a point on the surface.</summary>
        internal NotePosition PositionAt(Point point)
        {
            CatchUp();
            double y = point.Y + _offset;
            if (y >= _tops[^1]) return Editor.EndOfNote;
            int element = ElementAt(Math.Max(y, Top));
            var layout = Sure(element);
            var inside = new Point(point.X - TextLeft, y - _tops[element]);

            static double Away(double at, double from, double to) => at < from ? from - at : at > to ? at - to : 0;
            // An edge two cells share belongs to the one it starts.
            static bool In(Rect cell, Point p) => p.X >= cell.X && p.X < cell.Right && p.Y >= cell.Y && p.Y < cell.Bottom;
            var nearby = layout.Places.Where(p => p.Cell is { } cell && In(cell, inside)).ToList();
            if (nearby.Count > 0)
            {
                // The smallest of them is the innermost cell.
                double smallest = nearby.Min(p => p.Cell!.Value.Width * p.Cell.Value.Height);
                nearby.RemoveAll(p => p.Cell!.Value.Width * p.Cell.Value.Height > smallest);
            }
            var place = (nearby.Count > 0 ? nearby : layout.Places)
                .OrderBy(p => Away(inside.Y, p.Rect.Y, p.Rect.Bottom)).ThenBy(p => Away(inside.X, p.Rect.X, p.Rect.Right)).First();
            int block = _firsts[element] + place.Block;
            if (place.Text == null) return new(block, inside.X > place.Rect.Center.X ? 1 : 0);
            return new(block, NoteOffset(block, place.Text.Offset(inside - place.Rect.Position)));
        }

        // ---- Drawing ----

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Brushes.Transparent, new(Bounds.Size));   // so that clicks land here
            if (_blocks.Count == 0) return;
            double bottom = _viewport.Height;
            DrawNumbers(context);
            // Line numbers stand still when the page moves sideways, and the text goes out of sight beside them.
            using var _ = context.PushClip(_numberWidth == 0 || _across == 0 ? new Rect(_viewport)
                : new Rect(NumbersAtRight ? 0 : Left, 0, Math.Max(0, _viewport.Width - (NumbersAtRight ? Right : Left)), _viewport.Height));
            var (start, end) = (Editor.Start, Editor.End);
            var cells = Editor.CellBlock;
            var shaded = new HashSet<Rect>();   // a cell with several lines is shaded once
            for (int i = FirstAt(_offset); i < _blocks.Count && _tops[i] - _offset <= bottom; i++)
            {
                var at = new Point(TextLeft, _tops[i] - _offset);
                _blocks[i].DrawBehind(context, at);
                if (start != end)
                {
                    foreach (var place in _blocks[i].Places)
                    {
                        int block = _firsts[i] + place.Block;
                        // A block of cells is shown as its whole cells, which reading order doesn't follow.
                        if (cells is { } chosen)
                        {
                            if (place.Cells.Count == 0 || !Editor.InCellBlock(chosen, block)) continue;
                            // The chosen cell itself, also around a block of a table inside it.
                            var cell = place.Cells[Math.Min(Editor.CellsWithin(chosen, block), place.Cells.Count - 1)].Translate(at);
                            if (shaded.Add(cell)) context.FillRectangle(Look.Selection, cell);
                            continue;
                        }
                        if (block < start.Block || block > end.Block) continue;
                        DrawSelection(context, place, at, block == start.Block ? start.Offset : 0, block == end.Block ? end.Offset : null);
                    }
                    foreach (var beside in _blocks[i].Floats)
                        if (new NotePosition(_firsts[i] + beside.Block, beside.Offset) is var one && one.CompareTo(start) >= 0 && one.CompareTo(end) < 0)
                            context.FillRectangle(Look.Selection, beside.Rect.Inflate(NoteFloat.Gutter / 2).Translate(at));
                }
                _blocks[i].DrawText(context, at, 0, bottom);
                if (SolidSelection is var (band, ink) && start != end && cells == null)
                    foreach (var place in _blocks[i].Places)
                    {
                        int block = _firsts[i] + place.Block;
                        if (place.Text == null || block < start.Block || block > end.Block) continue;
                        var origin = at + place.Rect.Position;
                        place.Text.DrawChosen(context, origin, block == start.Block ? start.Offset : 0, block == end.Block ? end.Offset : place.Text.Length, band, ink);
                        // The line end, selected when the selection goes on below.
                        if (block != end.Block) context.FillRectangle(band, place.Text.Caret(place.Text.Length).WithWidth(5).Translate(origin));
                    }
                foreach (var place in _blocks[i].Places)
                {
                    DrawSpelling(context, place, at, _firsts[i] + place.Block);
                    DrawMarks(context, place, at, _firsts[i] + place.Block);
                }
            }
            DrawComposition(context);
            DrawHandles(context);
            if (_caretOn && IsFocused && !IsReadOnly && start == end) context.FillRectangle(Look.Text, CaretRect(Editor.Caret));
        }

        // ---- What a search found ----

        private (NotePosition From, NotePosition To)[] _marks = [];
        private int _currentMark = -1;
        private NoteNode? _marked;

        /// <summary>Both are painted over the text, so they have to be see-through.</summary>
        internal IBrush MarkBrush { get; set; } = new ImmutableSolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xD5, 0x4F));
        internal IBrush CurrentMarkBrush { get; set; } = new ImmutableSolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x8A, 0x00));

        /// <summary>Marks places in the note, given in order. The one numbered current gets an outline too. They go
        /// with the next edit, which moves the text from under them.</summary>
        internal void SetMarks(IEnumerable<(NotePosition From, NotePosition To)> marks, int current)
        {
            (_marks, _currentMark, _marked) = ([.. marks], current, Editor.Note);
            InvalidateVisual();
        }

        private void DrawMarks(DrawingContext context, PlacedBlock place, Point at, int block)
        {
            if (_marks.Length == 0 || place.Text == null || !ReferenceEquals(_marked, _shown)) return;
            int low = 0;
            for (int high = _marks.Length; low < high;)
            {
                int middle = (low + high) / 2;
                if (_marks[middle].From.Block < block) low = middle + 1; else high = middle;
            }
            at += place.Rect.Position;
            for (; low < _marks.Length && _marks[low].From.Block == block; low++)
            {
                var (from, to) = _marks[low];
                bool isCurrent = low == _currentMark;
                foreach (var rect in place.Text.Range(from.Offset, to.Block == block ? to.Offset : place.Text.Length))
                {
                    var r = rect.Translate(at);
                    if (r.Bottom < 0 || r.Y > _viewport.Height) continue;
                    context.DrawRectangle(isCurrent ? CurrentMarkBrush : MarkBrush, isCurrent ? new Pen(Look.Text, 2) : null, r);
                }
            }
        }

        private void DrawSelection(DrawingContext context, PlacedBlock place, Point at, int from, int? to)
        {
            at += place.Rect.Position;
            if (place.Text == null)
            {
                if (from == 0 && to is null or 1) context.FillRectangle(Look.Selection, new(at, place.Rect.Size));
                return;
            }
            foreach (var rect in place.Text.Range(from, to ?? place.Text.Length))
            {
                var r = rect.Translate(at);
                if (r.Bottom >= 0 && r.Y <= _viewport.Height) context.FillRectangle(Look.Selection, r);
            }
            // The line end is selected too when the selection goes on below.
            if (to == null) context.FillRectangle(Look.Selection, place.Text.Caret(place.Text.Length).WithWidth(5).Translate(at));
        }
    }
}
