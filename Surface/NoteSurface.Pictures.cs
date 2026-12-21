using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    // Sizing and moving pictures with the mouse. A click selects one and shows its corners. A corner sizes it, and
    // anywhere else on it picks it up: the text makes room for it wherever it is held.
    internal sealed partial class NoteSurface
    {
        private const double Corner = 7, Reach = 8, Smallest = 40, Travel = 4;

        /// <summary>What the mouse has hold of. The corner is -1 for the whole picture, and places are on the page.</summary>
        private sealed record Grab(IPointer Pointer, NotePosition At, NoteNode Picture, Rect Rect, Point From, int Corner, bool IsFloat);

        private Grab? _grab;
        private (NotePosition At, NoteNode Picture)? _picked;
        private NoteImage? _pulled;                // the picture whose corner is pulled
        private double _pulledWidth;
        private NoteEditor.MovedPicture? _moved;   // where the one that is held would be now
        private bool _carried;
        private Cursor? _over;

        /// <summary>Whether the mouse selects, sizes and drags pictures here. An app for fingers has its own ways.</summary>
        internal bool MovesPictures { get; set; }

        /// <summary>The pointer over a picture that can be picked up, and while one is held.</summary>
        internal Cursor GrabCursor { get; set; } = new(StandardCursorType.Hand);
        internal Cursor HeldCursor { get; set; } = new(StandardCursorType.SizeAll);

        private static readonly Cursor Falling = new(StandardCursorType.BottomRightCorner), Rising = new(StandardCursorType.BottomLeftCorner);

        /// <summary>The picture whose corners show, or null.</summary>
        internal NotePosition? PickedPicture => _picked?.At;

        private Point OnPage(Point point) => point + new Point(_across, _offset);

        // ---- Where pictures are ----

        private (int Element, PlacedFloat Float)? FloatAt(NotePosition at)
        {
            int element = ElementOf(at.Block);
            foreach (var beside in Sure(element).Floats)
                if (_firsts[element] + beside.Block == at.Block && beside.Offset == ShownOffset(at)) return (element, beside);
            return null;
        }

        private (NotePosition At, NoteNode Picture, Rect Rect)? FloatUnder(Point point)
        {
            for (int i = FirstAt(point.Y + _offset); i < _blocks.Count && _tops[i] - _offset <= point.Y; i++)
                foreach (var beside in _blocks[i].Floats)
                {
                    var rect = beside.Rect.Translate(new(TextLeft, _tops[i] - _offset));
                    int block = _firsts[i] + beside.Block;
                    if (rect.Contains(point) && new NotePosition(block, NoteOffset(block, beside.Offset)) is var at && Editor.PictureAt(at) is { } picture) return (at, picture, rect);
                }
            return null;
        }

        /// <summary>Where a picture is drawn on the surface, and what draws it.</summary>
        private (Rect Rect, NoteImage Image)? Shown(NotePosition at)
        {
            if (FloatAt(at) is var (element, beside)) return (beside.Rect.Translate(new(TextLeft, _tops[element] - _offset)), beside.Image);
            var (place, origin) = Find(at.Block);
            if (place.Image != null) return (new(origin, place.Rect.Size), place.Image);
            return place.Text?.ImageAt(ShownOffset(at)) is var (image, rect) ? (rect.Translate(origin), image) : null;
        }

        private static Point[] Corners(Rect r) => [r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight];

        private int CornerAt(Point point) => _picked is { } picked && Shown(picked.At) is { } shown
            ? Array.FindIndex(Corners(shown.Rect), c => Math.Abs(c.X - point.X) <= Reach && Math.Abs(c.Y - point.Y) <= Reach) : -1;

        // ---- The mouse ----

        /// <summary>False when the press was not on a picture, or is for somebody else.</summary>
        private bool PressPicture(PointerPressedEventArgs e)
        {
            if (!MovesPictures || IsReadOnly || _compose != null) return false;
            CatchUp();
            var point = e.GetPosition(this);
            if (CornerAt(point) is >= 0 and var corner && _picked is { } picked && Shown(picked.At) is { } own)
            {
                Hold(new(e.Pointer, picked.At, picked.Picture, own.Rect.Translate(OnPage(default)), OnPage(point), corner, false));
                return true;
            }
            ForgetPicture();
            InvalidateVisual();
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) || PictureAt(point) is not var (at, picture, rect)) return false;
            bool isFloat = Editor.IsFloat(at);
            // The caret goes to the line of a picture that is in one. What stands beside the text leaves it alone.
            if (!isFloat) Editor.MoveTo(PositionAt(point));
            Pick(at);
            if (e.ClickCount == 1) Hold(new(e.Pointer, at, picture, rect.Translate(OnPage(default)), OnPage(point), -1, isFloat));
            return true;
        }

        private void Hold(Grab grab)
        {
            _grab = grab;
            grab.Pointer.Capture(this);
        }

        // What the app draws itself has one size.
        private void Pick(NotePosition at)
        {
            _picked = Editor.PictureAt(at) is { } picture && DrawPicture?.Invoke(picture) == null ? (at, picture) : null;
            InvalidateVisual();
        }

        private bool MovePicture(PointerEventArgs e)
        {
            if (_grab is not { } grab) { HoverPicture(e.GetPosition(this)); return false; }
            // The button can come up where nobody tells, such as over a menu that opened.
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { LetGo(); return true; }
            var by = OnPage(e.GetPosition(this)) - grab.From;
            if (grab.Corner >= 0) Pull(grab, by.X);
            else if (_carried || Math.Abs(by.X) >= Travel || Math.Abs(by.Y) >= Travel) Carry(grab, by, e.GetPosition(this));
            return true;
        }

        private void HoverPicture(Point point)
        {
            if (!MovesPictures || IsReadOnly || _selecting || _wall != null || _blocks.Count == 0) return;
            CatchUp();
            var cursor = CornerAt(point) switch
            {
                0 or 3 => Falling,
                1 or 2 => Rising,
                _ => FloatUnder(point) != null ? GrabCursor : ColumnWallAt(point) != null ? WallCursor : null,
            };
            Show(cursor);
        }

        private void Show(Cursor? cursor)
        {
            if (cursor != null) Cursor = cursor;
            // Only what was put here is taken away again. The app has pointers of its own.
            else if (_over != null && ReferenceEquals(Cursor, _over)) Cursor = new Cursor(StandardCursorType.Ibeam);
            _over = cursor;
        }

        /// <summary>The corner across from it stays where it is.</summary>
        private void Pull(Grab grab, double by)
        {
            if (Shown(grab.At) is not var (_, image)) return;
            var size = grab.Rect.Size;
            double most = Math.Min(image.Pixels, PageRoom - (Editor.IsFloat(grab.At) ? NoteFloat.Gutter * 2 : 0));
            bool left = grab.Corner is 0 or 2, top = grab.Corner is 0 or 1;
            double width = Math.Max(Smallest, Math.Min(most, size.Width + (left ? -by : by))), height = size.Height * width / size.Width;
            (_pulled, _pulledWidth) = (image, width);
            image.Pulled = new(left ? size.Width - width : 0, top ? size.Height - height : 0, width, height);
            Show(grab.Corner is 0 or 3 ? Falling : Rising);
            InvalidateVisual();
        }

        private void Carry(Grab grab, Vector by, Point point)
        {
            _carried = true;
            Show(HeldCursor);
            double room = PageRoom, box = grab.Rect.Width + NoteFloat.Gutter * 2, step = room / 12;
            // A twelfth of the page at a time, so that pictures on different lines stand in line with each other.
            double x = Math.Clamp(Math.Round((grab.Rect.X + by.X - Left - NoteFloat.Gutter) / step) * step, 0, Math.Max(0, room - box));
            bool right = x + box / 2 > room / 2;

            // Taking it out of one line and putting it beside another moves the lines, so the first answer can be off.
            for (int i = 0; i < 3; i++)
            {
                NoteEditor.MovedPicture? moved = null;
                if (BlockUnder(point) is { } cell) moved = Editor.PutInCell(grab.At, cell, grab.Rect.Width);
                moved ??= Editor.Floated(grab.At, LineAt(grab.Rect.Y + by.Y + 2), right, right ? room - x - box : x, grab.Rect.Width);
                if (moved == null || (_moved != null && NoteTableStyle.Same(moved.Note, _moved.Note))) return;
                _moved = moved;
                Preview(moved.Note);
                CatchUp();
                LayOutScreen();
            }
        }

        /// <summary>The block in the table cell at a point, or null when there is no cell.</summary>
        private int? BlockUnder(Point point)
        {
            CatchUp();
            double y = point.Y + _offset;
            if (y < _tops[0] || y >= _tops[^1]) return null;
            int element = ElementAt(y);
            var inside = new Point(point.X - TextLeft, y - _tops[element]);
            return Sure(element).Places.Where(p => p.Cell is { } cell && cell.Contains(inside)).OrderBy(p => p.Cell!.Value.Width * p.Cell.Value.Height).FirstOrDefault() is { } place
                && place.Block + _firsts[element] is var block && block < Editor.Blocks.Count ? block : null;
        }

        /// <summary>The number of the block at a height on the page. Below the last one it is the number that an empty
        /// line there would have.</summary>
        private int LineAt(double y)
        {
            CatchUp();
            if (y >= _tops[^1]) return Math.Min(Editor.Blocks.Count + 119, _firsts[^1] + (int)((y - _tops[^1]) / (FontSize * 1.35)));
            int element = ElementAt(Math.Max(y, _tops[0]));
            double inside = y - _tops[element];
            return _firsts[element] + Sure(element).Places.MinBy(p => inside < p.Rect.Y ? p.Rect.Y - inside : Math.Max(0, inside - p.Rect.Bottom))!.Block;
        }

        private bool ReleasePicture()
        {
            if (_grab is not { } grab) return false;
            var (moved, pulled) = (_moved, _pulled != null ? _pulledWidth : (double?)null);
            LetGo();
            bool isDone = moved != null ? Editor.Take(moved) : pulled is { } width && Editor.SizePicture(grab.At, width, PageRoom);
            if (!isDone) return true;
            _followCaret = false;   // the mouse is at the picture, and the caret can be anywhere
            Pick(moved?.Picture ?? grab.At);
            return true;
        }

        /// <summary>Ends a drag that is under way. What it had not set down yet goes back to where it was.</summary>
        internal void LetGo()
        {
            if (_grab is not { } grab) return;
            EndGrab();
            if (_preview != null) Preview(null);
            grab.Pointer.Capture(null);
            InvalidateVisual();
        }

        private void EndGrab()
        {
            _pulled?.Pulled = null;
            Show(null);
            (_grab, _pulled, _moved, _carried) = (null, null, null, false);
        }

        // An edit can move anything, and the caret that goes elsewhere means the next key is for the text.
        private void ForgetPicture()
        {
            EndGrab();
            _picked = null;
        }

        // ---- Keys ----

        /// <summary>Delete and Backspace are for the picture that is selected. Any other key is for the text again.</summary>
        private bool PictureKey(KeyEventArgs e)
        {
            if (_grab != null)
            {
                if (e.Key == Key.Escape) LetGo();
                return true;
            }
            if (_picked is not { } picked || e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return false;
            bool remove = e.Key is Key.Delete or Key.Back && e.KeyModifiers == KeyModifiers.None && !IsReadOnly;
            if (remove) Editor.RemovePicture(picked.At); else ForgetPicture();
            InvalidateVisual();
            return remove || e.Key == Key.Escape;
        }

        // ---- Drawing ----

        private void DrawHandles(DrawingContext context)
        {
            if ((_moved?.Picture ?? _picked?.At) is not { } at || _picked == null || Shown(at) is not var (rect, image)) return;
            if (image.Pulled is { } pulled) rect = pulled.Translate(rect.Position);
            var accent = new ImmutableSolidColorBrush(Accent);
            context.DrawRectangle(null, new Pen(accent, 1.5), rect);
            foreach (var corner in Corners(rect)) context.FillRectangle(accent, new Rect(corner, default(Size)).Inflate(Corner / 2));
        }
    }
}
