using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using KillerNotes.Models;

namespace KillerNotes.Screens
{
    internal enum SketchTool { Select, Pen, Line, Arrow, Rect, Ellipse, Polygon, Bucket, Text, Eraser, Crop }

    /// <summary>
    /// The sheet of a sketch under a finger. One finger uses the tool, two fingers zoom and move the sheet.
    /// Widths and reaches are in finger units and become sheet units at the size the sheet is shown.
    /// An object that is in the list is never changed, only replaced by a changed copy, so that a step to
    /// go back to is nothing but the old list.
    /// </summary>
    internal sealed class SketchBoard : Panel
    {
        internal static readonly double[] Widths = [2, 4, 6, 10, 16];
        internal static readonly byte[] Alphas = [51, 102, 153, 204, 255];
        private const double SheetWidth = 800, Edge = 1, MostZoom = 8, Smallest = 8;
        private const int Steps = 100;

        private sealed class Layer(Action<DrawingContext> draw) : Control
        {
            public override void Render(DrawingContext context) => draw(context);
        }

        private readonly Layer _still, _live;
        private readonly IBrush _paper, _accent;
        private readonly IPen _edge;
        private List<SketchObject> _objects = [];
        private readonly List<(List<SketchObject> Objects, PixelSize Sheet)> _undo = [], _redo = [];

        internal SketchBoard(IBrush paper, IBrush edge, IBrush accent)
        {
            (_paper, _accent, _edge) = (paper, accent, new Pen(edge, 1));
            Background = Brushes.Transparent;   // the whole area takes the finger
            ClipToBounds = true;
            FlowDirection = FlowDirection.LeftToRight;
            _still = new Layer(DrawStill) { IsHitTestVisible = false };
            _live = new Layer(DrawLive) { IsHitTestVisible = false };
            Children.AddRange([_still, _live]);
        }

        // ---- What is on the sheet ----

        internal IReadOnlyList<SketchObject> Objects => _objects;
        internal PixelSize Sheet { get; private set; }
        internal SketchObject? Selected { get; private set; }
        internal bool IsEmpty => _objects.Count == 0;

        /// <summary>Something was drawn or changed since the sheet was opened or last kept.</summary>
        internal bool IsChanged { get; private set; }

        internal bool CanUndo => _undo.Count > 0 || _corners != null;
        internal bool CanRedo => _redo.Count > 0;

        /// <summary>The objects, the selection or the tool changed.</summary>
        internal event Action? Changed;

        /// <summary>A label is wanted at a place, or the one that is there is to be changed.</summary>
        internal event Action<Point, SketchObject?>? TextWanted;

        internal void Open(IEnumerable<SketchObject> objects, PixelSize sheet)
        {
            (_objects, Sheet) = ([.. objects], sheet);
            Refresh();
        }

        internal void Kept() => IsChanged = false;

        private void Refresh()
        {
            _still.InvalidateVisual();
            _live.InvalidateVisual();
            Changed?.Invoke();
        }

        // ---- The tool ----

        internal SketchTool Tool
        {
            get;
            set
            {
                Finish();
                field = value;
                if (value != SketchTool.Select) Selected = null;
                Refresh();
            }
        } = SketchTool.Pen;

        /// <summary>The color of the pen. Choosing one also colors the selected object.</summary>
        internal Color Ink
        {
            get;
            set
            {
                field = value;
                if (Tool == SketchTool.Eraser) Tool = SketchTool.Pen;
                if (Selected is { Kind: not SketchKind.Image })
                    Change(o =>
                    {
                        o.Color = SketchShapes.Hex(value);
                        if (o.Fill != null) o.Fill = SketchShapes.Hex(new(SketchShapes.ColorOf(o.Fill).A, value.R, value.G, value.B));
                    });
                Refresh();
            }
        }

        internal double Thickness { get; private set; } = 3;

        internal void NextWidth()
        {
            Thickness = Widths.FirstOrDefault(w => w > Thickness, Widths[0]);
            if (Selected is { Kind: not (SketchKind.Image or SketchKind.Text) }) Change(o => o.Width = Thickness / Fit);
            Refresh();
        }

        internal bool IsFilling { get; private set; }

        internal void ToggleFill()
        {
            IsFilling = !IsFilling;
            if (HasInside(Selected)) Change(o => o.Fill = IsFilling ? FillColor : null);
            Refresh();
        }

        internal byte FillAlpha { get; private set; } = 102;

        internal void NextAlpha()
        {
            FillAlpha = Alphas.FirstOrDefault(a => a > FillAlpha, Alphas[0]);
            if (HasInside(Selected) && Selected!.Fill != null)
                Change(o => { var c = SketchShapes.ColorOf(o.Fill); o.Fill = SketchShapes.Hex(new(FillAlpha, c.R, c.G, c.B)); });
            Refresh();
        }

        private static bool HasInside(SketchObject? o) => o?.Kind is SketchKind.Rect or SketchKind.Ellipse or SketchKind.Polygon;
        private string FillColor => SketchShapes.Hex(new(FillAlpha, Ink.R, Ink.G, Ink.B));

        private SketchObject New(SketchKind kind, params double[] points) => new()
        {
            Kind = kind, Color = SketchShapes.Hex(Ink), Width = Thickness / Fit, Pts = [.. points],
            Fill = IsFilling && kind is SketchKind.Rect or SketchKind.Ellipse or SketchKind.Polygon ? FillColor : null,
        };

        // ---- Where the sheet is on the screen ----

        private double _zoom = 1;
        private Vector _pan;

        /// <summary>How many points on the screen one unit of the sheet takes while the whole sheet is shown.</summary>
        internal double Fit => Sheet.Width == 0 || Bounds.Width <= 2 * Edge || Bounds.Height <= 2 * Edge ? 1
            : Math.Min(3, Math.Min((Bounds.Width - 2 * Edge) / Sheet.Width, (Bounds.Height - 2 * Edge) / Sheet.Height));

        internal double Scale => Fit * _zoom;
        internal bool IsZoomed => _zoom > 1.001;

        private Point Middle => new((Bounds.Width - Sheet.Width * Scale) / 2, (Bounds.Height - Sheet.Height * Scale) / 2);
        private Point Origin => Middle + _pan;

        internal Point ToScreen(Point sheet) => Origin + new Vector(sheet.X * Scale, sheet.Y * Scale);
        internal Point ToSheet(Point screen) => new((screen.X - Origin.X) / Scale, (screen.Y - Origin.Y) / Scale);

        // So much of the sheet is a finger's width.
        private double Finger(double units) => units / Scale;

        internal void ShowAll()
        {
            (_zoom, _pan) = (1, default);
            Refresh();
        }

        private void Pan(Vector to)
        {
            double x = Math.Max(0, (Sheet.Width * Scale - Bounds.Width) / 2 + Edge), y = Math.Max(0, (Sheet.Height * Scale - Bounds.Height) / 2 + Edge);
            _pan = new(Math.Clamp(to.X, -x, x), Math.Clamp(to.Y, -y, y));
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != BoundsProperty || Bounds.Width <= 0 || Bounds.Height <= 0) return;
            if (Sheet.Width == 0 || (IsEmpty && !CanUndo && !CanRedo && !_isDown))
            {
                // A new sheet has the shape of the place it is drawn in, until something is on it.
                double wide = Math.Max(SheetWidth, Bounds.Width);
                Sheet = new((int)wide, (int)Math.Round(wide * Math.Clamp((Bounds.Height - 2 * Edge) / (Bounds.Width - 2 * Edge), 0.2, 4)));
            }
            Pan(_pan);
            _still.InvalidateVisual();
            _live.InvalidateVisual();
        }

        // ---- Steps ----

        // The state before a change. Whatever was undone cannot come back after it.
        private void Remember()
        {
            _undo.Add(([.. _objects], Sheet));
            if (_undo.Count > Steps) _undo.RemoveAt(0);
            _redo.Clear();
            IsChanged = true;
        }

        internal void Undo()
        {
            if (_corners is { } corners)
            {
                corners.RemoveRange(corners.Count - 2, 2);
                if (corners.Count == 0) _corners = null;
                Refresh();
                return;
            }
            Step(_undo, _redo);
        }

        internal void Redo()
        {
            Finish();
            Step(_redo, _undo);
        }

        private void Step(List<(List<SketchObject>, PixelSize)> from, List<(List<SketchObject>, PixelSize)> to)
        {
            if (from.Count == 0) return;
            to.Add((_objects, Sheet));
            (_objects, Sheet) = from[^1];
            from.RemoveAt(from.Count - 1);
            (Selected, IsChanged) = (null, true);
            Pan(_pan);
            Refresh();
        }

        // ---- What is done to the selected object ----

        private void Replace(SketchObject old, SketchObject by)
        {
            int at = _objects.IndexOf(old);
            if (at < 0) return;
            _objects[at] = by;
            if (ReferenceEquals(Selected, old)) Selected = by;
        }

        private void Change(Action<SketchObject> action)
        {
            if (Selected is not { } old) return;
            Remember();
            var by = old.Clone();
            action(by);
            Replace(old, by);
            Refresh();
        }

        private void Add(SketchObject o)
        {
            Remember();
            _objects.Add(o);
            Refresh();
        }

        internal void Delete()
        {
            if (Selected is not { } o) return;
            Remember();
            _objects.Remove(o);
            Selected = null;
            Refresh();
        }

        internal void Duplicate()
        {
            if (Selected is not { } o) return;
            var copy = o.Clone();
            SketchShapes.Move(copy, 14, 14);
            Add(copy);
            Selected = copy;
            Refresh();
        }

        internal void ToFront() => Reorder(_objects.Count - 1);

        /// <summary>Behind everything but what the sketch is drawn on.</summary>
        internal void ToBack() => Reorder(Selected is { } o && !IsGround(o) ? _objects.TakeWhile(IsGround).Count() : 0);

        private void Reorder(int to)
        {
            if (Selected is not { } o || _objects.IndexOf(o) == to) return;
            Remember();
            _objects.Remove(o);
            _objects.Insert(Math.Min(to, _objects.Count), o);
            Refresh();
        }

        internal void ToggleBold() => Change(o => o.Bold = !o.Bold);
        internal void Straighten() => Change(o => o.Pts = [o.Pts[0], o.Pts[1], o.Pts[^2], o.Pts[^1]]);

        /// <summary>A picture gets paler in quarters and is then whole again.</summary>
        internal void NextOpacity() => Change(o => o.Opacity = o.Opacity is > 0 and <= 0.3 ? 1 : Math.Round((o.Opacity <= 0 ? 1 : o.Opacity) * 4 - 1) / 4);

        /// <summary>Writes a label, or other words into one that is there. Returns the label as it is now.</summary>
        internal SketchObject? PutText(Point at, SketchObject? instead, string text)
        {
            text = text.Replace("\r\n", "\n").TrimEnd();
            if (instead != null)
            {
                if (!_objects.Contains(instead) || instead.Text == text) return instead;
                Selected = instead;
                if (text.Length == 0) Delete(); else Change(o => o.Text = text);
                var now = Selected;
                if (Tool != SketchTool.Select) Selected = null;
                Refresh();
                return now;
            }
            if (text.Length == 0) return null;
            var label = New(SketchKind.Text);
            (label.Text, label.X, label.Y, label.FontSize) = (text, at.X, at.Y, 24 / Fit);
            Add(label);
            return label;
        }

        internal void AddPicture(byte[] bytes)
        {
            using var bitmap = new Bitmap(new MemoryStream(bytes));
            double by = Math.Min(1, Math.Min(Sheet.Width * 0.7 / bitmap.PixelSize.Width, Sheet.Height * 0.7 / bitmap.PixelSize.Height));
            var (w, h) = (bitmap.PixelSize.Width * by, bitmap.PixelSize.Height * by);
            var o = new SketchObject { Kind = SketchKind.Image, Img = Convert.ToBase64String(bytes), X = (Sheet.Width - w) / 2, Y = (Sheet.Height - h) / 2, W = w, H = h };
            Tool = SketchTool.Select;
            Add(o);
            Selected = o;
            Refresh();
        }

        internal void Clear()
        {
            _corners = null;
            if (IsEmpty) { Refresh(); return; }
            Remember();
            _objects.Clear();
            Selected = null;
            Refresh();
        }

        /// <summary>A picture over the whole sheet is what the sketch is drawn on. The eraser spares it.</summary>
        private bool IsGround(SketchObject o) =>
            o.Kind == SketchKind.Image && (o.Backdrop || (o.X <= 0.5 && o.Y <= 0.5 && o.X + o.W >= Sheet.Width - 0.5 && o.Y + o.H >= Sheet.Height - 0.5));

        // ---- Fingers ----

        private readonly Dictionary<int, Point> _fingers = [];
        private bool _isPinching;
        private double _apart, _zoomWas;
        private Point _held;

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            e.Pointer.Capture(this);
            _fingers[e.Pointer.Id] = e.GetPosition(this);
            if (_fingers.Count == 1) { _isPinching = false; Begin(ToSheet(e.GetPosition(this))); }
            else if (_fingers.Count == 2)
            {
                if (!_isPinching) Cancel();
                _isPinching = true;
                var (a, b) = Two();
                (_apart, _zoomWas, _held) = (Math.Max(1, Point.Distance(a, b)), _zoom, ToSheet(new((a.X + b.X) / 2, (a.Y + b.Y) / 2)));
            }
        }

        private (Point, Point) Two() => (_fingers.Values.First(), _fingers.Values.Skip(1).First());

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_fingers.ContainsKey(e.Pointer.Id)) return;
            e.Handled = true;
            _fingers[e.Pointer.Id] = e.GetPosition(this);
            if (!_isPinching) { foreach (var point in e.GetIntermediatePoints(this)) Follow(ToSheet(point.Position)); return; }
            if (_fingers.Count < 2) return;
            var (a, b) = Two();
            _zoom = Math.Clamp(_zoomWas * Point.Distance(a, b) / _apart, 1, MostZoom);
            Pan(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2) - new Vector(_held.X * Scale, _held.Y * Scale) - Middle);
            _still.InvalidateVisual();
            _live.InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_fingers.Remove(e.Pointer.Id)) return;
            e.Handled = true;
            if (!_isPinching) End(ToSheet(e.GetPosition(this)));
            else if (_fingers.Count == 0) { _isPinching = false; Refresh(); }
        }

        // The system took the finger away, such as for the gesture that leaves the app.
        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (_fingers.Remove(e.Pointer.Id) && !_isPinching) Cancel();
            if (_fingers.Count == 0) _isPinching = false;
        }

        // ---- One stroke of a tool ----

        private enum Grip { None, Body, First, Last, Bend, TopLeft, TopRight, BottomRight, BottomLeft }

        private SketchObject? _drawn, _was;
        private List<double>? _corners;   // of the polygon that is not closed yet
        private Point _from, _at;
        private Rect _box;
        private Grip _grip;
        private bool _isDown, _hasMoved, _hasChanged;

        private void Begin(Point p)
        {
            (_from, _at, _isDown, _hasMoved, _hasChanged) = (p, p, true, false, false);
            switch (Tool)
            {
                case SketchTool.Pen: _drawn = New(SketchKind.Freehand, p.X, p.Y); break;
                case SketchTool.Eraser: Rub(p); break;
                case SketchTool.Select:
                    _grip = GripAt(p);
                    if (_grip == Grip.None)
                    {
                        Selected = ObjectAt(p);
                        _grip = Selected == null ? Grip.None : Grip.Body;
                        Changed?.Invoke();
                    }
                    (_was, _box) = (Selected, Selected == null ? default : SketchShapes.Bounds(Selected));
                    break;
            }
            _live.InvalidateVisual();
        }

        private void Follow(Point p)
        {
            if (!_isDown) return;
            _hasMoved |= Point.Distance(p, _from) > Finger(5);
            switch (Tool)
            {
                case SketchTool.Pen when _drawn != null:
                    if (Point.Distance(p, _at) < Finger(1)) return;
                    _drawn.Pts.AddRange([p.X, p.Y]);
                    break;
                case SketchTool.Line or SketchTool.Arrow or SketchTool.Rect or SketchTool.Ellipse:
                    if (_hasMoved) _drawn = New(KindOf(Tool), _from.X, _from.Y, p.X, p.Y);
                    break;
                case SketchTool.Eraser: Rub(p); break;
                case SketchTool.Select: if (_hasMoved && _was != null) Pull(p); break;
            }
            _at = p;
            _live.InvalidateVisual();
        }

        private static SketchKind KindOf(SketchTool tool) => tool switch
        {
            SketchTool.Line => SketchKind.Line, SketchTool.Arrow => SketchKind.Arrow, SketchTool.Ellipse => SketchKind.Ellipse, _ => SketchKind.Rect,
        };

        private void End(Point p)
        {
            if (!_isDown) return;
            Follow(p);
            _at = p;
            _isDown = false;
            var drawn = _drawn;
            (_drawn, _was) = (null, null);
            switch (Tool)
            {
                case SketchTool.Pen when drawn != null:
                    if (drawn.Pts.Count < 4) drawn.Pts.AddRange([p.X + 0.1, p.Y]);   // a dot
                    Add(drawn);
                    break;
                case SketchTool.Line or SketchTool.Arrow or SketchTool.Rect or SketchTool.Ellipse:
                    if (drawn != null) Add(drawn);
                    break;
                case SketchTool.Polygon: Corner(p); break;
                case SketchTool.Bucket: Pour(p); break;
                case SketchTool.Text: TextWanted?.Invoke(p, _objects.LastOrDefault(o => o.Kind == SketchKind.Text && SketchShapes.Hits(o, p, Finger(6)))); break;
                case SketchTool.Crop: if (_hasMoved) Crop(new Rect(_from, p).Normalize()); break;
            }
            Refresh();
        }

        // A second finger or the system ended it, so it never happened.
        private void Cancel()
        {
            (_drawn, _was, _isDown) = (null, null, false);
            if (_hasChanged)
            {
                (_objects, Sheet) = _undo[^1];
                _undo.RemoveAt(_undo.Count - 1);
                Selected = null;
            }
            _hasChanged = false;
            Refresh();
        }

        // Only the first change of a stroke is a step to go back to.
        private void RememberOnce()
        {
            if (!_hasChanged) Remember();
            _hasChanged = true;
        }

        private void Rub(Point p)
        {
            var left = new List<SketchObject>();
            foreach (var o in _objects) if (IsGround(o)) left.Add(o); else left.AddRange(SketchShapes.Erase([o], p, Finger(14)));
            if (left.Count == _objects.Count && left.Zip(_objects).All(pair => ReferenceEquals(pair.First, pair.Second))) return;
            RememberOnce();
            _objects = left;
            _still.InvalidateVisual();
        }

        private void Pour(Point p)
        {
            if (p.X < 0 || p.Y < 0 || p.X >= Sheet.Width || p.Y >= Sheet.Height) return;
            if (SketchShapes.Flood(_objects, Sheet, p, SketchShapes.ColorOf(FillColor)) is not { } area) return;
            Remember();
            // Over every picture, also an earlier color of the same area, and under the lines around it.
            _objects.Insert(_objects.FindLastIndex(o => o.Kind == SketchKind.Image) + 1, area);
        }

        private void Crop(Rect keep)
        {
            keep = keep.Intersect(new(0, 0, Sheet.Width, Sheet.Height));
            var size = new PixelSize((int)Math.Round(keep.Width), (int)Math.Round(keep.Height));
            if (size.Width < Smallest || size.Height < Smallest) return;
            Remember();
            _objects = [.. _objects.Select(old =>
            {
                var o = old.Clone();
                if (o.Backdrop && SketchShapes.Decode(o) is { } picture)
                {
                    var all = SketchShapes.Bounds(o);
                    double by = Math.Min(all.Width / picture.Size.Width, all.Height / picture.Size.Height);
                    var at = all.CenterRect(new(picture.Size * by));
                    (o.Backdrop, o.X, o.Y, o.W, o.H) = (false, at.X, at.Y, at.Width, at.Height);
                }
                SketchShapes.Move(o, -keep.X, -keep.Y);
                return o;
            })];
            Sheet = size;
            (_zoom, _pan) = (1, default);
            Tool = SketchTool.Select;
        }

        // ---- A polygon, corner by corner ----

        private void Corner(Point p)
        {
            _corners ??= [];
            int n = _corners.Count / 2;
            if (n >= 3 && (Point.Distance(p, new(_corners[0], _corners[1])) <= Finger(18) || Point.Distance(p, new(_corners[^2], _corners[^1])) <= Finger(10))) { Finish(); return; }
            if (n > 0 && Point.Distance(p, new(_corners[^2], _corners[^1])) < 3) return;
            _corners.AddRange([p.X, p.Y]);
        }

        /// <summary>Closes the polygon that is being drawn. One with fewer than three corners is none.</summary>
        internal void Finish()
        {
            if (_corners is not { } corners) return;
            _corners = null;
            if (corners.Count >= 6) Add(New(SketchKind.Polygon, [.. corners])); else Refresh();
        }

        // ---- Selecting, moving and pulling ----

        private SketchObject? ObjectAt(Point p) => _objects.LastOrDefault(o => !o.Backdrop && SketchShapes.Hits(o, p, Finger(12)));

        private static bool HasEnds(SketchObject o) => o.Kind is SketchKind.Line or SketchKind.Arrow && o.Pts.Count >= 4;

        private IEnumerable<(Grip Grip, Point At)> Grips(SketchObject o)
        {
            if (HasEnds(o))
            {
                var shaft = SketchShapes.Shaft(o);
                return [(Grip.First, shaft[0]), (Grip.Last, shaft[^1]), (Grip.Bend, shaft.Count > 2 ? shaft[shaft.Count / 2] : shaft[0] + (shaft[1] - shaft[0]) / 2)];
            }
            var frame = Frame(o);
            return [(Grip.TopLeft, frame.TopLeft), (Grip.TopRight, frame.TopRight), (Grip.BottomRight, frame.BottomRight), (Grip.BottomLeft, frame.BottomLeft)];
        }

        private Rect Frame(SketchObject o) => SketchShapes.Bounds(o).Inflate(Finger(5) + (o.Kind is SketchKind.Freehand or SketchKind.Polygon ? o.Width / 2 : 0));

        private Grip GripAt(Point p) =>
            Selected is not { } o ? Grip.None :
            Grips(o).Select(g => (g.Grip, Away: Point.Distance(p, g.At))).Where(g => g.Away <= Finger(22)).OrderBy(g => g.Away).Select(g => g.Grip).FirstOrDefault();

        private void Pull(Point p)
        {
            RememberOnce();
            var (o, by) = (_was!.Clone(), p - _from);
            switch (_grip)
            {
                case Grip.Body: SketchShapes.Move(o, by.X, by.Y); break;
                case Grip.First: (o.Pts[0], o.Pts[1]) = (o.Pts[0] + by.X, o.Pts[1] + by.Y); break;
                case Grip.Last: (o.Pts[^2], o.Pts[^1]) = (o.Pts[^2] + by.X, o.Pts[^1] + by.Y); break;
                case Grip.Bend:
                    // The middle of the curve is under the finger.
                    o.Pts = [o.Pts[0], o.Pts[1], 2 * p.X - (o.Pts[0] + o.Pts[^2]) / 2, 2 * p.Y - (o.Pts[1] + o.Pts[^1]) / 2, o.Pts[^2], o.Pts[^1]];
                    break;
                default:
                    bool left = _grip is Grip.TopLeft or Grip.BottomLeft, top = _grip is Grip.TopLeft or Grip.TopRight;
                    var corner = new Point(left ? _box.Right : _box.Left, top ? _box.Bottom : _box.Top);   // this one stays
                    double w = _box.Width + (left ? -by.X : by.X), h = _box.Height + (top ? -by.Y : by.Y);
                    double sx = _box.Width < 1 ? 1 : Math.Max(Smallest, w) / _box.Width, sy = _box.Height < 1 ? 1 : Math.Max(Smallest, h) / _box.Height;
                    if (o.Kind is SketchKind.Image or SketchKind.Text)
                    {
                        // These keep their shape and follow the finger along their diagonal.
                        double along = (w * _box.Width + h * _box.Height) / (_box.Width * _box.Width + _box.Height * _box.Height);
                        sx = sy = Math.Max(along, Smallest / Math.Max(1, Math.Min(_box.Width, _box.Height)));
                    }
                    SketchShapes.Resize(o, _was, corner, sx, sy);
                    break;
            }
            if (Selected != null) Replace(Selected, o);
            _still.InvalidateVisual();
        }

        // ---- Drawing ----

        private Matrix View => Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(Origin.X, Origin.Y);
        private Rect SheetOnScreen => new(Origin, new Size(Sheet.Width * Scale, Sheet.Height * Scale));

        private void DrawStill(DrawingContext context)
        {
            if (Sheet.Width == 0) return;
            context.DrawRectangle(_paper, null, SheetOnScreen);
            using (context.PushClip(SheetOnScreen))
            using (context.PushTransform(View))
                foreach (var o in _objects) SketchShapes.Draw(context, o);
            context.DrawRectangle(null, _edge, SheetOnScreen.Inflate(0.5));
        }

        private void DrawLive(DrawingContext context)
        {
            if (Sheet.Width == 0) return;
            using (context.PushClip(SheetOnScreen))
            using (context.PushTransform(View))
            {
                if (_drawn != null) SketchShapes.Draw(context, _drawn);
                if (_corners is { } corners)
                    SketchShapes.Draw(context, New(SketchKind.Freehand, _isDown ? [.. corners, _at.X, _at.Y] : [.. corners]));
            }
            if (_corners is { } open)
                for (int i = 0; i < open.Count; i += 2) Dot(context, ToScreen(new(open[i], open[i + 1])), i == 0 ? 8 : 4);
            if (_isDown && Tool == SketchTool.Eraser) context.DrawEllipse(null, new Pen(_accent, 1.5), ToScreen(_at), 14, 14);
            if (_isDown && _hasMoved && Tool == SketchTool.Crop)
            {
                var keep = new Rect(ToScreen(_from), ToScreen(_at)).Normalize();
                var shade = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(SheetOnScreen), new RectangleGeometry(keep));
                context.DrawGeometry(new SolidColorBrush(Colors.Black, 0.5), null, shade);
                context.DrawRectangle(null, new Pen(_accent, 1.5), keep);
            }
            if (Selected is not { } o) return;
            if (!HasEnds(o))
            {
                var frame = Frame(o);
                context.DrawRectangle(null, new Pen(_accent, 1, new DashStyle([4, 3], 0)), new Rect(ToScreen(frame.TopLeft), ToScreen(frame.BottomRight)));
            }
            foreach (var (grip, at) in Grips(o)) Dot(context, ToScreen(at), grip == Grip.Bend ? 5 : 7);
        }

        private void Dot(DrawingContext context, Point at, double radius) => context.DrawEllipse(_paper, new Pen(_accent, 2), at, radius, radius);
    }
}
