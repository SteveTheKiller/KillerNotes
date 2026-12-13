using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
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

        private static readonly Thickness Page = new(12, 8, 12, 24);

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
            _shown = Editor.Note;
            Editor.Changed += EditorChanged;
            Focusable = true;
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

        private NoteLook Look => _look ??= new(FontFamily, FontSize, Foreground ?? Brushes.Black,
            new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#2F7BD6")), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#552F7BD6")), Brushes.Gray);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != FontFamilyProperty && change.Property != FontSizeProperty && change.Property != ForegroundProperty) return;
            _look = null;
            _blocks.Clear();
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
            _column = null;   // Go puts it back for Up and Down
            _caretOn = true;
            _followCaret = true;
            Refresh();
        }

        private void Refresh()
        {
            _shown = Composed();
            InvalidateArrange();
            InvalidateVisual();
            TellInputMethod();
        }

        // ---- Layout ----

        protected override Size MeasureOverride(Size available) =>
            new(double.IsFinite(available.Width) ? available.Width : 400, double.IsFinite(available.Height) ? available.Height : 300);

        protected override Size ArrangeOverride(Size size)
        {
            // An on-screen keyboard that opens, or a phone that is turned, must not hide the caret.
            if (size != _viewport && IsFocused && !_followCaret && _blocks.Count > 0 && CaretRect(Editor.Caret) is var caret)
                _followCaret = caret.Bottom > 0 && caret.Y < _viewport.Height;
            _viewport = size;
            UpdateLayout(size.Width);
            if (_followCaret) { _followCaret = false; ShowCaret(); }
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
            if (!fresh && _blocks.Count == nodes.Count && ReferenceEquals(_shown, _laidOut)) return;
            if (fresh) _blocks.Clear();

            int same = 0, end = 0;
            while (same < nodes.Count && same < _blocks.Count && ReferenceEquals(_blocks[same].Node, nodes[same])) same++;
            while (end < nodes.Count - same && end < _blocks.Count - same && ReferenceEquals(_blocks[^(end + 1)].Node, nodes[^(end + 1)])) end++;
            var changed = new List<BlockLayout>();
            bool few = nodes.Count - end - same <= 4;
            int replaced = _blocks.Count - end;
            for (int i = same; i < nodes.Count - end; i++)
                changed.Add(few ? Exact(nodes[i], replaced > same ? _blocks[Math.Min(i, replaced - 1)] : null) : BlockLayout.Guess(nodes[i], Look, Inner));
            _blocks = [.. _blocks.Take(same), .. changed, .. _blocks.Skip(_blocks.Count - end)];
            _laidOut = _shown;

            _firsts = new int[_blocks.Count + 1];
            foreach (var block in Editor.Blocks) _firsts[block.Path[0] + 1]++;
            for (int i = 0; i < _blocks.Count; i++) _firsts[i + 1] += _firsts[i];
            Stack();
        }

        private NoteNode? _laidOut;

        private double Inner => Math.Max(40, _width - Page.Left - Page.Right);

        private BlockLayout Exact(NoteNode node, BlockLayout? was = null) => new(node, Look.Plain.Inside(_shown), Look, Inner, was);

        private void Stack()
        {
            if (_tops.Length != _blocks.Count + 1) _tops = new double[_blocks.Count + 1];
            _tops[0] = Page.Top;
            for (int i = 0; i < _blocks.Count; i++) _tops[i + 1] = _tops[i] + _blocks[i].Height;
        }

        private BlockLayout Sure(int element)
        {
            if (!_blocks[element].IsGuess) return _blocks[element];
            _blocks[element] = Exact(_blocks[element].Node);
            Stack();
            return _blocks[element];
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
                if (_blocks[--at].IsGuess) _blocks[at] = Exact(_blocks[at].Node);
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
                if (_blocks[i].IsGuess) { _blocks[i] = Exact(_blocks[i].Node); changed = true; }
                y += _blocks[i].Height;
            }
            if (changed) Stack();
            _offset = Math.Clamp(_offset, 0, Math.Max(0, Total - _viewport.Height));
        }

        // ---- Scrolling ----

        private Size _viewport;
        private double _offset;

        private double Total => _tops[^1] + Page.Bottom;

        public event EventHandler? ScrollInvalidated;
        public Size Extent => new(_viewport.Width, Math.Max(_viewport.Height, Total));
        public Size Viewport => _viewport;
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; } = true;
        public bool IsLogicalScrollEnabled => true;
        public Size ScrollSize => new(0, Math.Round(FontSize * 1.35 * 3));
        public Size PageScrollSize => new(0, Math.Max(20, _viewport.Height - 40));

        public Vector Offset
        {
            get => new(0, _offset);
            set
            {
                if (Math.Abs(value.Y - _offset) < 0.01 || _blocks.Count == 0) return;
                double up = _offset - value.Y;
                // Dragging the scroll bar goes straight to a place. Anything shorter is a distance.
                if (up > 0 && up < _viewport.Height * 2 && value.Y > 0) ScrollUp(up); else _offset = value.Y;
                LayOutScreen();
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
            Sure(ElementOf(Editor.Caret.Block));
            LayOutScreen();
            var caret = CaretRect(Editor.Caret);
            if (caret.Y < 4) _offset = _offset + caret.Y <= Page.Top ? 0 : _offset + caret.Y - 4;
            else if (caret.Bottom > _viewport.Height - 4) _offset += Math.Min(caret.Bottom - _viewport.Height + 4, caret.Y - 4);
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
            return (place, place.Rect.Position + new Point(Page.Left, _tops[element] - _offset));
        }

        /// <summary>Where the caret stands for a position, on the surface as it is scrolled now.</summary>
        internal Rect CaretRect(NotePosition position)
        {
            if (!ReferenceEquals(_laidOut, _shown)) UpdateLayout(_width);
            var (place, at) = Find(position.Block);
            if (place.Text == null) return new(at.X + (position.Offset > 0 ? place.Rect.Width : 0), at.Y, 1, place.Rect.Height);
            return place.Text.Caret(ShownOffset(position)).Translate(at);
        }

        /// <summary>The place in the note nearest to a point on the surface.</summary>
        internal NotePosition PositionAt(Point point)
        {
            double y = point.Y + _offset;
            if (y >= _tops[^1]) return Editor.EndOfNote;
            int element = ElementAt(Math.Max(y, Page.Top));
            var layout = Sure(element);
            var inside = new Point(point.X - Page.Left, y - _tops[element]);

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
            var (start, end) = (Editor.Start, Editor.End);
            for (int i = ElementAt(_offset); i < _blocks.Count && _tops[i] - _offset <= bottom; i++)
            {
                var at = new Point(Page.Left, _tops[i] - _offset);
                _blocks[i].DrawBehind(context, at);
                if (start != end)
                    foreach (var place in _blocks[i].Places)
                    {
                        int block = _firsts[i] + place.Block;
                        if (block < start.Block || block > end.Block) continue;
                        DrawSelection(context, place, at, block == start.Block ? start.Offset : 0, block == end.Block ? end.Offset : null);
                    }
                _blocks[i].DrawText(context, at, 0, bottom);
            }
            DrawComposition(context);
            if (_caretOn && IsFocused && start == end) context.FillRectangle(Look.Text, CaretRect(Editor.Caret));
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
