using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace KillerNotes.Shell
{
    // WHITE selected text in the note editor (98SE's navy selection block).
    //
    // WPF's RichTextBox cannot recolor selected text. SelectionTextBrush and non-adorner
    // selection rendering are documented for TextBox and PasswordBox ONLY (Microsoft's 4.8
    // compatibility notes list exactly those two as the affected APIs), so the editor's
    // selection is always a rectangle painted OVER the glyphs at SelectionOpacity. An
    // era-correct solid navy therefore erased the text outright, and translucent navy washed
    // out to purple over the white page - both were shipped and rejected on 2026-08-08
    // before this file existed. The theme brushes were never the problem.
    //
    // So the white text is drawn BY HAND: an adorner in the window's adorner layer re-renders
    // the selected glyphs in TextSelectionTextBrush on top of the selection rectangle. The
    // DOCUMENT IS NEVER TOUCHED - no ApplyPropertyValue, no formatting - so the undo stack,
    // the dirty flag, autosave and syntax highlighting never see any of this, and nothing can
    // bake white-on-white runs into a saved note. The worst possible failure mode is a
    // cosmetic misdraw for one frame.
    //
    // Enabled ONLY by the explicit EditorSelectionOverlay boolean, which 98SE's palette states,
    // and Mourning, Decay and yellow Delirium in Themes/App: their selection is a solid color too,
    // in the preview and in an older version of a note as well. Do NOT gate on TextSelectionTextBrush existing: ThemeManager synthesizes that
    // key for EVERY theme (aliased from TextBrush), so a brush-existence gate is always true -
    // that mistake ran this overlay on all thirteen themes and painted solid unfocused fills
    // over notes and images on the twelve that expect a translucent wash (2026-08-08).
    // It also renders while the editor is UNFOCUSED (ribbon clicks, the text-color picker) -
    // and in that state it draws the FILL itself too. WPF's own inactive-selection highlight
    // is not usable: IsInactiveSelectionHighlightEnabled paints the user's WINDOWS accent
    // color at full strength over the glyphs and resolves that brush past the app's resource
    // dictionaries, so it is left off (see the note in ThemeManager.LoadDict) and this
    // adorner supplies both the accent fill and the white text when focus is elsewhere.
    public partial class MainWindow
    {
        private void InitSelectionTextOverlay()
        {
            Editor.Loaded += (_, _) =>
            {
                SelectionTextAdorner.Attach(Editor);   // no AdornerDecorator above the editor: feature off, nothing breaks
            };
        }
    }

    internal sealed class SelectionTextAdorner : Adorner
    {
        // The editor, an older version of a note, or the preview, which is a viewer and no text box.
        private readonly Control _host;
        private readonly string _switch;
        private TextSelection? _watched;

        /// <summary>Puts it over the box, once. 98SE has it in the editor only: elsewhere it keeps the system's see-through selection.</summary>
        internal static void Attach(Control host)
        {
            if (AdornerLayer.GetAdornerLayer(host) is not { } layer) return;
            foreach (var one in layer.GetAdorners(host) ?? [])
                if (one is SelectionTextAdorner) return;   // Loaded refires; never stack two
            layer.Add(new SelectionTextAdorner(host));
        }

        private SelectionTextAdorner(Control host) : base(host)
        {
            _host = host;
            // The editor is read-only too, while a note is locked.
            _switch = host is RichTextBox { IsReadOnly: false } or RichTextBox { Name: "Editor" } ? "EditorSelectionOverlay" : "ReadingSelectionOverlay";
            IsHitTestVisible = false;
            if (host is RichTextBox rtb)
            {
                rtb.SelectionChanged += (_, _) => InvalidateVisual();
                rtb.TextChanged += (_, _) => InvalidateVisual();
            }
            // A viewer says nothing when its selection changes, and has a new one with every document.
            else host.LayoutUpdated += (_, _) => Watch();
            host.SizeChanged += (_, _) => InvalidateVisual();
            host.IsKeyboardFocusWithinChanged += (_, _) => InvalidateVisual();
            // Scrolling moves the selection rectangles; the inner ScrollViewer's event bubbles.
            host.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, _) => InvalidateVisual()));
            // Another theme: the box's own selection color follows it, and this is drawn again with it.
            SetBinding(ThemeProperty, new System.Windows.Data.Binding(nameof(RichTextBox.SelectionBrush)) { Source = host });
        }

        private static readonly DependencyProperty ThemeProperty = DependencyProperty.Register("Theme", typeof(Brush), typeof(SelectionTextAdorner),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        private TextSelection? Selection => _host is RichTextBox rtb ? rtb.Selection : ((FlowDocumentScrollViewer)_host).Selection;

        private void Watch()
        {
            if (Selection is not { } now || ReferenceEquals(now, _watched)) return;
            _watched = now;
            now.Changed += (_, _) => InvalidateVisual();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // A render pass must never take the app down; the next invalidation redraws.
            try { RenderSelection(dc); }
            catch { }
        }

        private void RenderSelection(DrawingContext dc)
        {
            // Theme gate: the EXPLICIT opt-in key, never brush existence (see the class comment).
            if (Application.Current?.TryFindResource(_switch) is not true) return;
            // Asked at the box, because a note is on a pane, which can have colors of its own, and the preview is on the window.
            if (_host.TryFindResource("TextSelectionTextBrush") is not Brush brush) return;
            var sel = Selection;
            if (sel == null || sel.IsEmpty || !_host.IsLoaded) return;

            // Clamp to the viewport: GetPositionFromPoint snaps to the nearest character, so a
            // select-all on a large note walks only the visible slice, not the whole document.
            TextPointer start = sel.Start, end = sel.End;
            if (_host is RichTextBox rtb)
            {
                var topPos = rtb.GetPositionFromPoint(new Point(0, 0), true);
                var bottomPos = rtb.GetPositionFromPoint(
                    new Point(Math.Max(0, rtb.ActualWidth - 1), Math.Max(0, rtb.ActualHeight - 1)), true);
                if (topPos != null && topPos.CompareTo(start) > 0) start = topPos;
                if (bottomPos != null && bottomPos.CompareTo(end) < 0) end = bottomPos;
            }
            if (start.CompareTo(end) >= 0) return;

            dc.PushClip(new RectangleGeometry(new Rect(_host.RenderSize)));
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            // The adorner draws its own SOLID accent fill under each text segment in BOTH focus
            // states. WPF's native selection fill still paints underneath at the editor's own
            // EditorSelectionOpacity - a translucent wash - and that wash is the only thing that
            // covers EMBEDDED IMAGES, which have no glyphs for this adorner to redraw. At the old
            // SelectionOpacity 1.0 a selected image was an unreadable solid block (reported
            // 2026-08-08); with the wash translucent the image shows through tinted while TEXT
            // keeps the solid era block because this fill covers the wash wherever glyphs live.
            Brush? fill = _host.TryFindResource("TextSelectionBrush") as Brush;

            // Line by line, because a wrapped run needs one draw per visual line.
            var lineStart = start;
            while (lineStart != null && lineStart.CompareTo(end) < 0)
            {
                TextPointer? nextLine = lineStart.GetLineStartPosition(1);
                // In a table WPF's next line is the one below in reading order of the page, which can be several cells on.
                // A line never goes past its own paragraph, and the next one is in the paragraph that follows in the text.
                TextPointer paragraphEnd = lineStart.Paragraph?.ContentEnd ?? lineStart;
                if (nextLine == null || nextLine.CompareTo(paragraphEnd) > 0 || nextLine.CompareTo(lineStart) <= 0)
                {
                    TextPointer? after = paragraphEnd.GetNextInsertionPosition(LogicalDirection.Forward);
                    if (after != null && (nextLine == null || after.CompareTo(nextLine) < 0 || nextLine.CompareTo(lineStart) <= 0)) nextLine = after;
                    if (nextLine != null && nextLine.CompareTo(lineStart) <= 0) nextLine = null;
                }
                TextPointer lineEnd =(nextLine == null || nextLine.CompareTo(end) > 0) ? end : nextLine;
                // The preview has no way to ask for the first and last line in view.
                if (_host is not RichTextBox)
                {
                    Rect row = lineStart.GetCharacterRect(LogicalDirection.Forward);
                    if (row.Top > _host.ActualHeight) break;
                    if (row.Bottom < 0) { lineStart = nextLine; continue; }
                }
                DrawLineSegment(dc, lineStart, lineEnd, brush, fill, ppd);
                lineStart = nextLine;
            }
            dc.Pop();
        }

        private void DrawLineSegment(DrawingContext dc, TextPointer pos, TextPointer lineEnd, Brush brush, Brush? fill, double ppd)
        {
            // The dark fill is drawn as CONTIGUOUS BANDS per line, never per text run. Per-run
            // fills left the native light tint showing through every gap - between runs, past the
            // last word, on selected blank lines - a two-tone patchwork that read as a rendering
            // glitch (2026-08-08). A band runs from the first selected position on the line to the
            // last, broken ONLY around embedded objects (images, recording chips), which keep the
            // translucent accent tint that is the whole point of the split scheme.
            // Starts NULL and is set ONLY by the Text branch: any position at an element edge
            // reports the neighboring object's full bounds from GetCharacterRect, so seeding this
            // with the line start put the image's whole rectangle under the opaque fill whenever a
            // line began with an image. Text positions report glyph rects and are safe.
            TextPointer? stretchStart = null;  // start of the current band
            TextPointer? textEnd = null;       // end of the last text run inside it
            double top = double.MaxValue, bottom = double.MinValue;
            var pending = new List<(FormattedText ft, Point at)>();

            void CloseStretch(TextPointer? endPtr, bool pad)
            {
                if (stretchStart != null)
                {
                    Rect ra = stretchStart.GetCharacterRect(LogicalDirection.Forward);
                    Rect rb = (endPtr ?? stretchStart).GetCharacterRect(
                        endPtr != null ? LogicalDirection.Backward : LogicalDirection.Forward);
                    if (!ra.IsEmpty) { top = Math.Min(top, ra.Top); bottom = Math.Max(bottom, ra.Bottom); }
                    if (!rb.IsEmpty) { top = Math.Min(top, rb.Top); bottom = Math.Max(bottom, rb.Bottom); }
                    if (fill != null && bottom > top && bottom > 0 && top < _host.ActualHeight)
                    {
                        double left = Math.Min(ra.Left, rb.Left);
                        // pad covers the native selection's little line-break stub at each line's
                        // tail; without it a light nub survived at the end of every wrapped line.
                        double right = Math.Max(ra.Right, rb.Right) + (pad ? 4 : 0);
                        dc.DrawRectangle(fill, null,
                            new Rect(left, top, Math.Max(right - left, 4), bottom - top));
                    }
                    foreach (var (ft, at) in pending) dc.DrawText(ft, at);
                }
                pending.Clear();
                stretchStart = null; textEnd = null;
                top = double.MaxValue; bottom = double.MinValue;
            }

            while (pos != null && pos.CompareTo(lineEnd) < 0)
            {
                var ctx = pos.GetPointerContext(LogicalDirection.Forward);
                if (ctx == TextPointerContext.Text)
                {
                    stretchStart ??= pos;
                    string run = pos.GetTextInRun(LogicalDirection.Forward);
                    int len = Math.Min(run.Length, pos.GetOffsetToPosition(lineEnd));
                    if (len <= 0) break;
                    Rect rect = pos.GetCharacterRect(LogicalDirection.Forward);
                    if (rect != Rect.Empty && rect.Bottom > 0 && rect.Top < _host.ActualHeight)
                    {
                        top = Math.Min(top, rect.Top); bottom = Math.Max(bottom, rect.Bottom);
                        // Each run redraws with ITS OWN font, size, style and decorations, read as
                        // effective (inherited) values, so bold, italic, sizes and underlines all
                        // land exactly where the original glyphs are. Glyphs are queued and drawn
                        // when the band closes, so they always paint ABOVE their band's fill.
                        var elem = pos.Parent as TextElement;
                        var typeface = new Typeface(
                            (FontFamily)(elem?.GetValue(TextElement.FontFamilyProperty) ?? _host.FontFamily),
                            elem?.GetValue(TextElement.FontStyleProperty) is FontStyle fs ? fs : FontStyles.Normal,
                            elem?.GetValue(TextElement.FontWeightProperty) is FontWeight fw ? fw : FontWeights.Normal,
                            elem?.GetValue(TextElement.FontStretchProperty) is FontStretch fst ? fst : FontStretches.Normal);
                        double size = elem?.GetValue(TextElement.FontSizeProperty) is double d ? d : _host.FontSize;
                        var ft = new FormattedText(run[..len], CultureInfo.CurrentUICulture,
                            _host.FlowDirection, typeface, size, brush, null, TextFormattingMode.Display, ppd);
                        if (elem is Inline inline && inline.TextDecorations is { Count: > 0 } deco)
                            ft.SetTextDecorations(deco);
                        pending.Add((ft, rect.TopLeft));
                    }
                    pos = pos.GetPositionAtOffset(len);
                    textEnd = pos;
                }
                else if (ctx == TextPointerContext.EmbeddedElement)
                {
                    // An image or chip: close the band BEFORE it so the opaque fill never covers
                    // it. The object itself is marked by the editor's NATIVE selection layer -
                    // the same accent at EditorSelectionOpacity (75%) - and nothing else.
                    CloseStretch(textEnd, pad: false);
                    pos = pos.GetNextContextPosition(LogicalDirection.Forward);
                }
                else
                {
                    // NEVER start a band here. GetCharacterRect at an element edge returns the
                    // NEIGHBORING OBJECT'S full bounds - starting a stretch on the edge before an
                    // image handed CloseStretch the image's whole rectangle, and the opaque fill
                    // painted the image solid regardless of the 75% native layer (2026-08-08).
                    // Bands start at TEXT only (the Text branch above); a zero-width edge BETWEEN
                    // text runs is spanned by the running band without needing to start one.
                    pos = pos.GetNextContextPosition(LogicalDirection.Forward);
                }
            }
            // Close to the line's end. For a selected EMPTY line this still draws the small
            // caret-width stub the native selection shows, in the dark fill instead of the tint.
            CloseStretch(textEnd ?? lineEnd, pad: true);
        }
    }
}
