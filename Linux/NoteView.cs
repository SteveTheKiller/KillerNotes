using System.Globalization;
using Avalonia.Media.Immutable;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Surface;

namespace KillerNotes.Shell;

/// <summary>
/// What the Linux window calls Editor, where the Windows app has its RichTextBox: the scrolling view of the open
/// note. Surface draws the note and the engine's NoteEditor changes it. Each note that opens gets a new surface, so
/// undo can never step back into the one before it.
/// </summary>
internal sealed class NoteView : ScrollViewer
{
    private readonly string _font;
    private NoteNode _seen;
    private Thickness _page = new(13, 0, 13, 24);
    private double _pageWidth = double.NaN;
    private readonly KillerFamily.Accessibility.FocusRing _ring = new() { Inset = 2, Margin = RingBelowTitle };

    // Where the Windows editor's ring sits (Editor.cs PlaceEditorFocusRing): just outside the text with the title above
    // the note, and 2 px inside its top edge, like its sides, while the title rides in the note under a docked bar.
    private static readonly Thickness RingBelowTitle = new(2, -4, 2, -2), RingUnderBar = new(2, 2, 2, -2);

    /// <summary>Places the ring for where the title is. DockedTitle.cs calls this as the title moves.</summary>
    internal void PlaceFocusRing(bool titleAbove) => _ring.Margin = titleAbove ? RingBelowTitle : RingUnderBar;

    /// <param name="font">The theme's name for the font the note is in.</param>
    internal NoteView(string font = "ContentFont")
    {
        _font = font;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;   // the surface takes the keys
        Surface = Dressed(new NoteSurface(NoteContent.Empty));
        _seen = Engine.Note;
        Content = Surface;
        ActualThemeVariantChanged += (_, _) => Recolor();
    }

    // Only while it is on screen, or the theme manager would keep the note of every closed window.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Services.ThemeManager.ThemeChanged += Recolor;
        Recolor();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Services.ThemeManager.ThemeChanged -= Recolor;
        base.OnDetachedFromVisualTree(e);
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal NoteSurface Surface { get; private set; }
    internal NoteEditor Engine => Surface.Editor;

    /// <summary>The note's text or formatting changed.</summary>
    internal event EventHandler? TextChanged;

    /// <summary>The caret or the selection moved, also by an edit.</summary>
    internal event EventHandler? SelectionChanged;

    /// <summary>Another note is in the view.</summary>
    internal event EventHandler? Opened;

    /// <summary>Shows a note from its start. None of it counts as an edit.</summary>
    internal void Open(NoteNode note)
    {
        bool readOnly = IsReadOnly, focused = IsKeyboardFocusWithin;
        var numbers = Surface.LineNumbers;
        Engine.Changed -= EngineChanged;
        Surface = Dressed(new NoteSurface(note)
        {
            IsReadOnly = readOnly, LineNumbers = numbers, Pasting = Surface.Pasting, TextOnly = Surface.TextOnly,
            Holding = Surface.Holding, TakeIn = Surface.TakeIn, CopyFailed = Surface.CopyFailed, CopyFormats = Surface.CopyFormats, GoingOut = Surface.GoingOut, Copied = Surface.Copied, MarkBrush = Surface.MarkBrush, CurrentMarkBrush = Surface.CurrentMarkBrush,
            Misspelled = Surface.Misspelled, DrawPicture = Surface.DrawPicture, MovesPictures =Surface.MovesPictures, GrabCursor = Surface.GrabCursor, HeldCursor = Surface.HeldCursor,
            LiveColors = Surface.LiveColors,
        });
        _seen = Engine.Note;
        Content = Surface;
        Offset = default;
        if (focused) Surface.Focus();
        Opened?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private NoteSurface Dressed(NoteSurface surface)
    {
        surface.Page = _page;
        surface.PageWidth = _pageWidth;
        surface.FontSize = NoteEditor.BodySize;
        surface.SetResourceReference(NoteSurface.FontFamilyProperty, _font);
        surface.SetResourceReference(NoteSurface.ForegroundProperty, "TextBrush");
        surface.Editor.Changed += EngineChanged;
        // High contrast's ring shows only for the keyboard, as on Windows; a click into the note shows the caret alone.
        surface.GotFocus += (_, e) => ShowRing(e.NavigationMethod is Avalonia.Input.NavigationMethod.Tab or Avalonia.Input.NavigationMethod.Directional);
        surface.LostFocus += (_, _) => ShowRing(false);
        // The surface handles its own presses, so the ring hears them before it does.
        surface.AddHandler(PointerPressedEvent, (_, _) => ShowRing(false), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        // Typing hides it too: the caret shows where you are. The next Tab into the note brings it back.
        surface.AddHandler(TextInputEvent, (_, _) => ShowRing(false), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        surface.AddHandler(KeyDownEvent, (_, e) => { if (e.Key is Avalonia.Input.Key.Back or Avalonia.Input.Key.Delete or Avalonia.Input.Key.Enter) ShowRing(false); },
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Recolor(surface);
        return surface;
    }

    // Only high contrast has a ring around the note. It goes around the view, not the surface, which is as tall as the whole note.
    private void ShowRing(bool show)
    {
        show &= System.Windows.SystemParameters.HighContrast;
        if (show == (Avalonia.Controls.Primitives.AdornerLayer.GetAdorner(this) != null)) return;
        Avalonia.Controls.Primitives.AdornerLayer.SetIsClipEnabled(_ring, false);
        Avalonia.Controls.Primitives.AdornerLayer.SetAdorner(this, show ? _ring : null);
    }

    private void Recolor() => Recolor(Surface);

    private static void Recolor(NoteSurface surface)
    {
        // A note lies on a pane, which can be dark in a light window.
        static object? Find(string key) => KillerFamily.Theming.PaneColors.Find(key);
        if (Find("PrimaryBrush") is ISolidColorBrush accent) surface.Accent = accent.Color;
        // Ink marks the selection on light paper only.
        surface.SelectionInk = Find("TextBrush") is ISolidColorBrush { Color: var words } && ColorContrast.Lightness(words) < 50 ? (Find("MarkerBrush") as ISolidColorBrush)?.Color : null;
        if (Find("TextBrush") is ISolidColorBrush { Color: var letters } && Controls.GrainTexture.PlainColor(Find("PaneBrush")) is { } paper)
            surface.SelectionStrength = (byte)Math.Round(255 * Services.AppTheme.SelectionStrength(letters, surface.Accent, [paper], 0x55 / 255.0, over: false));
        surface.TableLines = Find("TextBrush") as IBrush;
        surface.TableHeader = Find("TableHeaderBrush") as IBrush;
        // Only a theme that asks for it, as on Windows (Shell/EditorSelectionText.cs): 98SE, Mourning, Decay and yellow Delirium.
        surface.SolidSelection = Find("EditorSelectionOverlay") is true
            && Find("TextSelectionBrush") is IBrush band
            && Find("TextSelectionTextBrush") is IBrush ink ? (band, ink) : null;
    }

    private void EngineChanged()
    {
        bool edited = !ReferenceEquals(_seen, Engine.Note);
        _seen = Engine.Note;
        if (edited) TextChanged?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- Zoom: laid out in the space it is scaled from, scroll bar and all, as WPF's LayoutTransform does ----

    private Transform? _zoom;

    internal Transform? LayoutTransform
    {
        get => _zoom;
        set
        {
            _zoom = value;
            RenderTransformOrigin = RelativePoint.TopLeft;
            RenderTransform = Zoom == 1 ? null : value;
            InvalidateMeasure();
        }
    }

    private double Zoom => _zoom is ScaleTransform { ScaleX: > 0 } scale ? scale.ScaleX : 1;

    protected override Size MeasureOverride(Size available) => base.MeasureOverride(available / Zoom) * Zoom;

    protected override Size ArrangeOverride(Size final)
    {
        base.ArrangeOverride(final / Zoom);
        return final;
    }

    // ---- What the shared shell files ask of the RichTextBox ----

    internal bool IsReadOnly { get => Surface.IsReadOnly; set => Surface.IsReadOnly = value; }

    /// <summary>The space around the text. It scrolls with it.</summary>
    internal Thickness PagePadding { get => _page; set => Surface.Page = _page = value; }

    /// <summary>The width lines break at, or NaN for the width of the view.</summary>
    internal double PageWidth
    {
        get => _pageWidth;
        set
        {
            Surface.PageWidth = _pageWidth = value;
            HorizontalScrollBarVisibility = double.IsFinite(value) ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        }
    }

    internal double ViewportWidth => Viewport.Width;

    // The surface scrolls itself and fills the view, so a point on one is the same point on the other.
    internal Rect CaretRect => Surface.CaretRect(Engine.Caret);
    internal NotePosition PositionAt(Point point) => Surface.PositionAt(point);

    /// <summary>What the pointer shows over the text. Null is the text cursor.</summary>
    internal new Avalonia.Input.Cursor? Cursor
    {
        set => Surface.Cursor = value ?? TextCursor;
    }

    private static readonly Avalonia.Input.Cursor TextCursor = new(StandardCursorType.Ibeam);

    internal NoteSelection Selection => new(this);

    /// <summary>Takes a paste that is more than text (NoteSurface.Pasting).</summary>
    internal Func<Avalonia.Input.Platform.IClipboard, Task<bool>>? Pasting { set => Surface.Pasting = value; }

    /// <summary>The note's own spelling switch (SpellCheck.cs). It is stored with the note.</summary>
    internal SpellingSwitch SpellCheck => field ??= new(this);

    internal bool CanUndo => Engine.CanUndo;
    internal void Undo() => Engine.Undo();

    internal bool Focus() => Surface.Focus();

    /// <summary>Adds text at the end of the note.</summary>
    internal void AppendText(string text)
    {
        Engine.MoveTo(Engine.EndOfNote);
        Engine.Insert(text);
    }

    // ---- Lines ----

    internal IEnumerable<NoteLine> Lines =>
        Engine.Blocks.Select((block, i) => (block, i)).Where(b => b.block.IsParagraph).Select(b => new NoteLine(b.i, b.block.Node));

    internal NoteLine? CaretLine => Line(Engine.Caret.Block);

    internal IEnumerable<NoteLine> SelectedLines =>
        Engine.SelectedBlocks.Where(i => Engine.Blocks[i].IsParagraph).Select(i => new NoteLine(i, Engine.Blocks[i].Node));

    internal NoteLine? LineAt(int block) => Line(Math.Clamp(block, 0, Engine.Blocks.Count - 1));

    /// <summary>The address of the link under a point, or null. Beside a line there is none, also when it ends in
    /// one.</summary>
    internal string? LinkAt(Point point)
    {
        var at = PositionAt(point);
        if (LineAt(at.Block) is not { } line) return null;
        var caret = Surface.CaretRect(at);
        if (point.Y < caret.Top || point.Y > caret.Bottom || Math.Abs(point.X - caret.X) > caret.Height) return null;
        return Address(line.Node.Children, at.Offset);

        static string? Address(IReadOnlyList<NoteNode> nodes, int offset)
        {
            foreach (var node in nodes)
            {
                int length = NoteInlines.Length(node);
                if (offset >= 0 && offset <= length && length > 0)
                {
                    if (node.Kind == NodeKind.Hyperlink) return node["NavigateUri"];
                    if (Address(node.Children, offset) is { } inside) return inside;
                }
                offset -= length;
            }
            return null;
        }
    }

    private NoteLine? Line(int block) => Engine.Blocks[block].IsParagraph ? new(block, Engine.Blocks[block].Node) : null;

    /// <summary>Puts the caret on a line and scrolls it to the top. False when an edit has replaced the line.</summary>
    internal bool GoToLine(NoteLine line)
    {
        // Lines added or taken off above it have moved it.
        var now = Line(Math.Min(line.Block, Engine.Blocks.Count - 1)) is { } same && ReferenceEquals(same.Node, line.Node)
            ? same : Lines.FirstOrDefault(l => ReferenceEquals(l.Node, line.Node));
        if (now == null) return false;
        var at = new NotePosition(now.Block, 0);
        Engine.MoveTo(at);
        this.ScrollToVerticalOffset(Offset.Y + Surface.CaretRect(at).Top - 8);
        return true;
    }

    /// <summary>The line whose checkbox is at a point on the surface, or null.</summary>
    internal NoteLine? BoxAt(Point point, bool markdown)
    {
        var near = Surface.PositionAt(point);
        if (Line(near.Block) is not { } line || Services.Checklist.Of(line.Text, markdown) == Services.Checklist.State.None) return null;
        var (from, to) = Services.Checklist.BoxSpan(markdown);
        Rect first = Surface.CaretRect(new(line.Block, from)), last = Surface.CaretRect(new(line.Block, to));
        var box = new Rect(new Point(Math.Min(first.Left, last.Left) - 2, first.Top), new Point(Math.Max(first.Right, last.Right) + 2, first.Bottom));
        return box.Contains(point) ? line : null;
    }
}

/// <summary>A line of the note that is in the view: a paragraph, and the number of its block.</summary>
internal sealed record NoteLine(int Block, NoteNode Node)
{
    internal string Text => NoteInlines.Text(Node);
}

/// <summary>The selection as the shared format tools read it from WPF's TextSelection.</summary>
internal readonly struct NoteSelection(NoteView view)
{
    private NoteEditor Engine => view.Engine;

    internal bool IsEmpty => !Engine.HasSelection;
    internal NotePosition Start => Engine.Start;
    internal NotePosition End => Engine.End;
    internal string Text => Engine.SelectedText;

    /// <summary>What all of the selected text shows for a property, or AvaloniaProperty.UnsetValue when parts of it
    /// differ.</summary>
    internal object? GetPropertyValue(AvaloniaProperty property)
    {
        if (!Engine.FormatAcross(property.Name, out string? value)) return AvaloniaProperty.UnsetValue;
        if (property == TextElement.FontSizeProperty)
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double size) ? size : NoteEditor.BodySize;
        if (property == TextElement.ForegroundProperty)
            return Color.TryParse(value, out var ink) ? new SolidColorBrush(ink) : KillerFamily.Theming.PaneColors.Find("TextBrush");
        if (property == TextElement.BackgroundProperty) return Color.TryParse(value, out var ground) ? new SolidColorBrush(ground) : null;
        throw new NotSupportedException(property.Name);
    }
}
