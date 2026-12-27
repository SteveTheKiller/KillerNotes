using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // ═══════════════════════════════════════════════════════════
    //  IN-NOTE FIND  -  Ctrl+F, the find bar over the editor
    // ═══════════════════════════════════════════════════════════
    // Searches the OPEN note. The sidebar box stays what it always was: cross-note full-text
    // search over the store. F3 steps the active search's matches and continues into the next
    // matching note; without a query it focuses the sidebar search box.
    //
    // TWO WALKS, AND ONLY ONE OF THEM IS DANGEROUS. LineNumbers.cs documents the #16 hang: it
    // walked VISUAL lines (GetLineStartPosition) on every event, and a visual walk forces WPF to
    // lay out and format every line it crosses, which is minutes of Not Responding on a big note.
    // This file never does that. Finding matches is a CONTENT walk - TextPointer.GetTextInRun over
    // the symbol tree - which reads what is already in memory and forces no layout at all, so it
    // is safe once per edit burst, not once per formatting notification. The viewport-limited work is
    // PAINTING, which is limited because drawing is per-frame work, not because reading is unsafe.
    //
    // The document is never modified. Matches are drawn by an adorner, exactly as
    // EditorSelectionText.cs draws white selected text: no ApplyPropertyValue, no formatting runs,
    // so the undo stack, the dirty flag, autosave and syntax highlighting never see any of this.
    // The worst failure mode is a cosmetic misdraw for one frame.
    public partial class MainWindow
    {
        private bool _findOpen;
        private string _findTerm = "";
        private int _findIndex = -1;                       // -1 = nothing current
        private readonly List<(int Start, int Length)> _findHits = [];

        // Match options (#14): case, whole word, regex. They govern find AND replace, and are
        // session state, not settings - a find bar reopens with plain matching, the default
        // every editor's does.
        private bool _findCase, _findWord, _findRegex;
        /// <summary>The last regex search hit its deadline; the count line says so instead of "No matches".</summary>
        private bool _findTimedOut;
        /// <summary>A user pattern runs on the UI thread, so catastrophic backtracking must stop.</summary>
        private static readonly TimeSpan FindRegexDeadline = TimeSpan.FromSeconds(1);

        /// <summary>True while the replace row is expanded (Ctrl+H).</summary>
        private bool _replaceOpen;

        // Flattened document text plus the map back into it. Rebuilt only when the document
        // actually changed - a term edit reuses it, which is what keeps typing in the find box
        // from re-walking the note on every keystroke.
        private string _findPlain = "";
        private bool _findPlainStale = true;
#if NET48
        private readonly List<(int Offset, TextPointer Start, int Length)> _findRuns = [];
#endif
        private DispatcherOperation? _findRefreshOperation;

        private const double FindBarMs = 160;

        // Floating-card placement. The bar is dragged by its grip anywhere inside the note
        // body and remembers where it was left, under Software\KillerNotes\Settings the same
        // way the format bar and the app scale do.
        private const string FindBarKey = "FindBar";
        private const double FindBoxMin = 60, FindBoxMax = 320;
        // Grip + glyph + count + three buttons + the card's paddings and margins: what is NOT
        // the text box, so the box can be sized from whatever width is left.
        // 246, not 240: the find box gained a wrapper border when it became a proper field
        // (1px each side plus a 4px right margin), so the fit has that much less room to give.
        // +78 in 1.2.2 for the three match-option toggles (26px each).
        private const double FindBarChrome = 324;

        private (double StartX, double StartY, Thickness Orig)? _findDrag;
        private bool _findPlaced;   // the saved spot is applied once, on the first open

        // ── Cache ────────────────────────────────────────────────

        /// <summary>
        /// Called from Editor_TextChanged. Marks the flattened text stale rather than rebuilding:
        /// an edit while the bar is open should not pay for a walk until something actually asks
        /// for a match.
        /// </summary>
        private void InvalidateFindCache()
        {
            _findPlainStale = true;
            // Loading and theme/syntax formatting can notify once per run. Scanning the whole
            // note inside each notification makes a large note's load quadratic (#26).
            if ((!_findOpen && !HasGlobalSearch) || _loadingNote || _findRefreshOperation != null) return;
            _findRefreshOperation = Editor.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _findRefreshOperation = null;
                if (_findOpen && !_loadingNote) RunFind(keepIndex: true);
                else if (!_loadingNote) RefreshGlobalHighlights();
            }));
        }

        private void CancelFindRefresh()
        {
            _findRefreshOperation?.Abort();
            _findRefreshOperation = null;
        }

        private void RefreshFindAfterNoteLoad()
        {
            CancelFindRefresh();
            _globalFindIndex = -1;
            _findPlainStale = true;
            _findHits.Clear();
            _findIndex = -1;
            if (_findOpen) RunFind();
            else RefreshGlobalHighlights();
        }

        /// <summary>
        /// Flatten the document to a string, recording where each text run landed in it.
        ///
        /// GetTextInRun is a CONTENT read - it never forces layout - so this is safe over the
        /// whole note however large. Embedded objects separate searchable text so a replacement
        /// cannot consume an image or recording between two text runs.
        /// </summary>
#if !NET48
        private void RebuildFindPlain() => (_findPlain, _findPlainStale) = (Editor.Engine.Flat, false);
#else
        private void RebuildFindPlain()
        {
            _findRuns.Clear();
            var sb = new System.Text.StringBuilder();

            TextPointer? p = Editor.Document.ContentStart;
            while (p != null)
            {
                if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                {
                    string run = p.GetTextInRun(LogicalDirection.Forward);
                    if (run.Length > 0)
                    {
                        _findRuns.Add((sb.Length, p, run.Length));
                        sb.Append(run);
                    }
                }
                else if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.EmbeddedElement)
                    sb.Append(DocumentReplacement.ObjectBoundary);
                else if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementEnd
                         && p.Parent is Paragraph)
                {
                    // One separator per paragraph so a term cannot match across a line break.
                    sb.Append('\n');
                }
                p = p.GetNextContextPosition(LogicalDirection.Forward);
            }

            _findPlain = sb.ToString();
            _findPlainStale = false;
        }

        /// <summary>
        /// Offset in the flattened text back to a live TextPointer. Binary search over the run
        /// table, then GetPositionAtOffset INSIDE that run - so this costs a log rather than a
        /// walk, and it cannot drift across a run boundary the way a document-wide offset would.
        /// </summary>
        private TextPointer? PointerForOffset(int offset)
        {
            int lo = 0, hi = _findRuns.Count - 1, found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                var (rOffset, _, rLength) = _findRuns[mid];
                if (offset < rOffset) hi = mid - 1;
                else if (offset >= rOffset + rLength) lo = mid + 1;
                else { found = mid; break; }
            }
            if (found < 0) return null;
            var (runOffset, runStart, _) = _findRuns[found];
            return runStart.GetPositionAtOffset(offset - runOffset, LogicalDirection.Forward);
        }
#endif

        // ── Searching ────────────────────────────────────────────

        /// <summary>
        /// Re-run the current term over the whole note. <paramref name="keepIndex"/> holds the
        /// current match position across an edit so typing in the note does not throw you back to
        /// the first hit.
        /// </summary>
        private void RunFind(bool keepIndex = false)
        {
            CancelFindRefresh();
            if (_loadingNote) return;
            int wasAt = keepIndex && _findIndex >= 0 && _findIndex < _findHits.Count
                        ? _findHits[_findIndex].Start : -1;

            _findHits.Clear();
            _findIndex = -1;

            if (_findTerm.Length > 0)
            {
                if (_findPlainStale) RebuildFindPlain();
                CollectFindHits(_findPlain, _findHits);

                if (_findHits.Count > 0)
                {
                    _findIndex = 0;
                    if (wasAt >= 0)
                        for (int i = 0; i < _findHits.Count; i++)
                            if (_findHits[i].Start >= wasAt) { _findIndex = i; break; }
                }
            }

            UpdateFindCount();
            RepaintFindMatches();
            RefreshGlobalHighlights();
        }

        /// <summary>Fills <paramref name="hits"/> with the current term's matches over
        /// <paramref name="plain"/>, honoring the three in-note option toggles.
        /// Case folding stays Ordinal: a note is as likely to hold a path
        /// or a command as prose, and culture folding turns some of those into surprises.</summary>
        internal void CollectFindHits(string plain, List<(int Start, int Length)> hits)
        {
            _findTimedOut = false;
            if (_findTerm.Length == 0) return;

            if (_findRegex)
            {
                var rx = TryBuildFindRegex();
                if (rx == null) return;   // invalid pattern: zero hits, the count line reads no matches
                try
                {
                    foreach (System.Text.RegularExpressions.Match m in rx.Matches(plain))
                        if (m.Length > 0 && plain.IndexOf(DocumentReplacement.ObjectBoundary, m.Index, m.Length) < 0)
                            hits.Add((m.Index, m.Length));
                }
                catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
                {
                    hits.Clear();   // a partial hit list would let Replace All act on half the note
                    _findTimedOut = true;
                }
                return;
            }

            // The sidebar's matching rule (TextFold, 1.6.0): how a letter was typed never matters,
            // case only when Match case is on, accents always. A span can be longer than the term
            // when the note holds a letter and its accent as two characters. Overlapping matches
            // count, the same as a text editor's do.
            foreach (var (hit, length) in TextFold.FindAll(plain, _findTerm, caseSensitive: _findCase, overlapping: true))
                if (plain.IndexOf(DocumentReplacement.ObjectBoundary, hit, length) < 0 &&
                    (!_findWord || IsWholeWordAt(plain, hit, length)))
                    hits.Add((hit, length));
        }

        private static bool IsWholeWordAt(string plain, int start, int length)
        {
            static bool WordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
            if (start > 0 && WordChar(plain[start - 1])) return false;
            int end = start + length;
            return end >= plain.Length || !WordChar(plain[end]);
        }

        /// <summary>The term as a Regex under the current options, or null when the pattern is
        /// invalid. Whole word wraps the pattern in \b anchors, same as every editor's combo.
        /// Multiline, because the searched text is the whole note with a newline per paragraph:
        /// ^ and $ must mean a line's ends, not the note's.</summary>
        private System.Text.RegularExpressions.Regex? TryBuildFindRegex()
        {
            var opts = System.Text.RegularExpressions.RegexOptions.Multiline;
            if (!_findCase) opts |= System.Text.RegularExpressions.RegexOptions.IgnoreCase;
            string pattern = _findWord ? @"\b(?:" + _findTerm + @")\b" : _findTerm;
            try { return new System.Text.RegularExpressions.Regex(pattern, opts, FindRegexDeadline); }
            catch (ArgumentException) { return null; }
        }

        /// <summary>Step to the next or previous match within the open note.</summary>
        private void StepFind(int delta)
        {
            if (_findPlainStale) RunFind(keepIndex: true);
            int next = _findIndex + delta;
            if ((next < 0 || next >= _findHits.Count) && TryStepFindToNote(delta)) return;
            if (_findHits.Count == 0) return;

            _findIndex = ((_findIndex + delta) % _findHits.Count + _findHits.Count) % _findHits.Count;
            ScrollToCurrentFind();
            UpdateFindCount();
            RepaintFindMatches();
        }

        private bool TryStepFindToNote(int delta)
        {
            if (_findTerm.Length == 0 || !NoteStore.IsOpen) return false;

            // The sidebar is the visible result set for cross-note find. Save first so its
            // content search sees the current edit, then keep the sidebar query synchronized.
            if (!SaveCurrentNote(refreshList: false)) return false;
            if (!string.Equals(SearchBox.Text, _findTerm, StringComparison.Ordinal))
                SearchBox.Text = _findTerm;
            else
                RefreshList();

            int next = FindNextNoteIndex(delta);
            if (next < 0) return false;

            long targetId = _notes[next].Id;
            OpenNote(targetId);
            _syncingSelection = true;
            NotesList.SelectedItem = _sidebarItems.FirstOrDefault(o => o is Note n && n.Id == targetId);
            _syncingSelection = false;

            RunFind();
            if (_findHits.Count > 0 && delta < 0) _findIndex = _findHits.Count - 1;
            UpdateFindCount();
            RepaintFindMatches();
            ScrollToCurrentFind();
            Dispatcher.BeginInvoke(new Action(ScrollToCurrentFind), DispatcherPriority.Loaded);
            return true;
        }

        internal int FindNextNoteIndex(int delta)
        {
            // CollectFindHits sets the open note's timed-out flag; a walk over other notes must
            // not leave its own result in it.
            bool timedOut = _findTimedOut;
            try { return NextNoteWithHit(delta); }
            finally { _findTimedOut = timedOut; }
        }

        private int NextNoteWithHit(int delta)
        {
            if (_notes.Count == 0 || _findTerm.Length == 0) return -1;
            int current = _notes.FindIndex(n => n.Id == _currentId);
            int direction = delta > 0 ? 1 : -1;
            int next = current < 0 ? (direction > 0 ? 0 : _notes.Count - 1)
                : (current + direction + _notes.Count) % _notes.Count;
            var hits = new List<(int Start, int Length)>();
            for (int visited = 0; visited < _notes.Count; visited++)
            {
                var note = _notes[next];
                if (note.Id != _currentId)
                {
                    // Sidebar results also match titles, tags, and sketch labels. Only open a
                    // note when its actual editor text has a hit under the find bar's options.
                    // The stored search text carries that text too, so a note it rules out skips
                    // loading a document: this walk runs on the UI thread, between two F3 presses.
                    hits.Clear();
                    CollectFindHits(NoteStore.LoadPlain(note.Id), hits);
                    NoteBody? body = null;
                    if (hits.Count > 0)
                    {
                        try { body = NoteBody.Load(NoteStore.LoadContent(note.Id), note.Format); }
                        catch { }   // an unreadable candidate must not interrupt navigation
                    }
                    if (body != null)
                    {
                        hits.Clear();
                        CollectFindHits(body.Plain, hits);
                        if (hits.Count > 0) return next;
                    }
                }
                next = (next+ direction + _notes.Count) % _notes.Count;
            }
            return -1;
        }

        /// <summary>
        /// Bring the current match on screen WITHOUT moving focus or the caret. Selecting it would
        /// be the obvious route and is wrong twice over: it steals the caret from the find box, and
        /// a selection change is what the syntax and selection overlays hang off.
        /// </summary>
        private void ScrollToCurrentFind()
        {
            int index = FindCurrentIndex;
            if (index < 0 || index >= FindHits.Count) return;
            // Explicit search navigation supersedes a note's deferred reading-position restore.
            _restoreToken++;
#if NET48
            var p = PointerForOffset(FindHits[index].Start);
            if (p == null) return;
#endif
            try
            {
#if NET48
                Rect r = p.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty) return;
#else
                Rect r = Editor.Surface.CaretRect(Editor.Engine.AtFlat(FindHits[index].Start));
#endif
                // Only scroll when it is actually off screen, so stepping between two matches on
                // the same screen does not jog the view.
                if (r.Top < 0 || r.Bottom > Editor.ActualHeight)
                    Editor.ScrollToVerticalOffset(
                        Editor.VerticalOffset + r.Top - Editor.ActualHeight / 3);
            }
            catch { }
        }

        private void UpdateFindCount()
        {
            if (FindCountText == null) return;
            FindCountText.Text = _findTerm.Length == 0
                ? ""
                : _findTimedOut
                    ? Loc("Str_St_FindTooSlow")
                : _findHits.Count == 0
                    ? Loc("Str_St_FindNoMatches")
                    : string.Format(Loc("Str_St_FindMatches"), _findIndex + 1, _findHits.Count);
        }

        private void RepaintFindMatches()
        {
#if !NET48
            var surface = Editor.Surface;
            if (!FindIsOpen) { surface.SetMarks([], -1); return; }
            if (TryFindResource("FindMatchBrush") is Brush match) surface.MarkBrush = match;
            if (TryFindResource("FindCurrentMatchBrush") is Brush current) surface.CurrentMarkBrush = current;
            surface.SetMarks(FindHits.Select(h => (Editor.Engine.AtFlat(h.Start), Editor.Engine.AtFlat(h.Start + h.Length))), FindCurrentIndex);
#else
            var layer = AdornerLayer.GetAdornerLayer(Editor);
            if (layer?.GetAdorners(Editor) is { } list)
                foreach (var a in list)
                    if (a is FindMatchAdorner f) { f.RepaintAfterLayout(); return; }
#endif
        }

        // ── Open / close ─────────────────────────────────────────

        private void RepaintFindAfterThemeChange()
            => Editor.Dispatcher.BeginInvoke(new Action(RepaintFindMatches), DispatcherPriority.Loaded);

        private void InitFindBar()
        {
            ThemeManager.ThemeChanged += RepaintFindAfterThemeChange;
            Closed += (_, _) =>
            {
                CancelFindRefresh();
                CancelGlobalSearchPreview();
                ThemeManager.ThemeChanged -= RepaintFindAfterThemeChange;
            };
#if NET48
            Editor.Loaded += (_, _) =>
            {
                var layer = AdornerLayer.GetAdornerLayer(Editor);
                if (layer == null) return;   // no AdornerDecorator above the editor: no highlights, nothing breaks
                var existing = layer.GetAdorners(Editor);
                if (existing != null)
                    foreach (var a in existing)
                        if (a is FindMatchAdorner) return;   // Loaded refires; never stack two
                layer.Add(new FindMatchAdorner(Editor, this));
            };
#endif

            EnableFindBarDrag(FindGrip);

            // The card floats inside the note body, so a resize of that area has to shrink the
            // text box and pull the card back inside. Covers window resizes, the sidebar
            // splitter, and the preview pane opening.
            EditorArea.SizeChanged += (_, _) =>
            {
                FitFindBox();
                if (FindBar.Visibility == Visibility.Visible) ClampFindBar();
            };
        }

        // ── Floating placement (KillerPDF's search bar) ───────────

        /// <summary>Clamps a Left/Top so the whole card stays inside the note body.</summary>
        private void ClampFindBar(ref double left, ref double top)
        {
            double w = FindBar.ActualWidth  > 0 ? FindBar.ActualWidth  : 0;
            double h = FindBar.ActualHeight > 0 ? FindBar.ActualHeight : 0;
            left = Math.Max(0, Math.Min(Math.Max(0, EditorArea.ActualWidth  - w), left));
            top  = Math.Max(0, Math.Min(Math.Max(0, EditorArea.ActualHeight - h), top));
        }

        /// <summary>Re-clamps where the card already is, after the area it floats in changed.</summary>
        private void ClampFindBar()
        {
            double l = FindBar.Margin.Left, t = FindBar.Margin.Top;
            ClampFindBar(ref l, ref t);
            FindBar.Margin = new Thickness(l, t, 0, 0);
        }

        /// <summary>
        /// Puts the card back where it was left, or at the top right of the note body the
        /// first time. Must run after layout, or the card has no width to clamp against.
        /// </summary>
        private void ApplySavedFindBarPosition()
        {
            var inv = CultureInfo.InvariantCulture;
            double left, top;
            if (int.TryParse(App.GetSetting(FindBarKey + "Left"), NumberStyles.Integer, inv, out int sl) &&
                int.TryParse(App.GetSetting(FindBarKey + "Top"),  NumberStyles.Integer, inv, out int st))
            {
                left = sl; top = st;
            }
            else
            {
                left = EditorArea.ActualWidth - FindBar.ActualWidth - 16;
                top  = 6;
            }
            ClampFindBar(ref left, ref top);
            FindBar.Margin = new Thickness(left, top, 0, 0);
        }

        /// <summary>Sizes the text box to whatever is left of the note body's width after the
        /// card's own furniture, so the bar can never be wider than the area it floats in.</summary>
        private void FitFindBox()
        {
            if (FindBox == null) return;
            FindBox.Width = Math.Max(FindBoxMin,
                Math.Min(FindBoxMax, EditorArea.ActualWidth - FindBarChrome));
        }

        /// <summary>Grip drag: moves the card inside the note body and persists where it lands.</summary>
        private void EnableFindBarDrag(FrameworkElement handle)
        {
            handle.Cursor = DragCursors.Open;
            // A capture lost to an alt-tab or a dialog never reaches the button-up handler, which
            // would strand the closed hand on screen for the rest of the session.
            handle.LostMouseCapture += (_, _) => DragCursors.EndDrag();
            handle.MouseLeftButtonDown += (_, e) =>
            {
                var p = e.GetPosition(EditorArea);
                _findDrag = (p.X, p.Y, FindBar.Margin);
                handle.CaptureMouse();
                DragCursors.BeginDrag();
                e.Handled = true;
            };
            handle.MouseMove += (_, e) =>
            {
                if (_findDrag == null || !handle.IsMouseCaptured) return;
                var (startX, startY, orig) = _findDrag.Value;
                var p = e.GetPosition(EditorArea);
                double l = orig.Left + (p.X - startX);
                double t = orig.Top  + (p.Y - startY);
                ClampFindBar(ref l, ref t);
                FindBar.Margin = new Thickness(l, t, 0, 0);
            };
            handle.MouseLeftButtonUp += (_, e) =>
            {
                if (_findDrag == null) return;
                _findDrag = null;
                handle.ReleaseMouseCapture();
                DragCursors.EndDrag();
                var inv = CultureInfo.InvariantCulture;
                App.SetSetting(FindBarKey + "Left", ((int)FindBar.Margin.Left).ToString(inv));
                App.SetSetting(FindBarKey + "Top",  ((int)FindBar.Margin.Top).ToString(inv));
                e.Handled = true;
            };
        }

        /// <summary>The rail's find toggle. A rail toggle is a switch, so a second click closes
        /// the bar rather than refocusing it, which is what Ctrl+F does instead.</summary>
        private void FindRail_Click(object sender, RoutedEventArgs e) => ToggleFindBar();

        internal void ToggleFindBar()
        {
            if (_findOpen) CloseFindBar();
            else OpenFindBar();
        }

        /// <summary>Ctrl+F. Opens the bar, or refocuses it when it is already open.</summary>
        internal void OpenFindBar()
        {
            ShowEditorForFind();   // Preview.cs
            if (_findOpen) { FindBox.Focus(); FindBox.SelectAll(); return; }

            _findOpen = true;
            HideReplaceRow();         // still there when the bar opens again in the middle of its fade
            FindRailBtn.Tag = "on";   // light the rail toggle while the bar is open (family pattern)
            // A card that floats has no edge to slide out of, so it fades in. Clear any held
            // animation first or the Opacity write below is ignored.
            FindBar.BeginAnimation(UIElement.OpacityProperty, null);
            FindBar.Opacity = 0;
            FindBar.Visibility = Visibility.Visible;

            // Seed from the editor's selection, the way every find box does, so Ctrl+F on a
            // selected word searches for it immediately. Single-line selections only: a
            // multi-line selection as a search term is never what was meant.
            string sel = Editor.Selection.Text;
            if (sel.Length is > 0 and < 120 && !sel.Contains('\n'))
                FindBox.Text = sel;

            // Place it once it has been laid out and has a real width to clamp, then fade in.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                FitFindBox();
                FindBar.UpdateLayout();
                if (!_findPlaced) { ApplySavedFindBarPosition(); _findPlaced = true; }
                else ClampFindBar();

                var fade = new DoubleAnimation(0, 1, Controls.Anim.Length(FindBarMs))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                FindBar.BeginAnimation(UIElement.OpacityProperty, fade);
            }), DispatcherPriority.Loaded);

            FindBox.Focus();
            FindBox.SelectAll();
            _findTerm = FindBox.Text ?? "";
            RunFind();
        }

        /// <summary>Esc, or the bar's own close button. Hooked into HandleEscape BEFORE the
        /// sidebar SearchBox branch, or closing this would clear the cross-note search instead.</summary>
        internal void CloseFindBar()
        {
            if (!_findOpen) return;
            _findOpen = false;
            CancelFindRefresh();
            FindRailBtn.Tag = null;   // clear the rail toggle's lit state

            // The replace row does not survive a close: the next Ctrl+F opens plain find, and
            // only Ctrl+H brings the row back (#14). It fades out with the bar.
            _replaceOpen = false;

            // Fade out rather than blink away; on completion collapse it and drop the animation
            // so the next open starts from a clean Opacity.
            var fade = new DoubleAnimation(FindBar.Opacity, 0, Controls.Anim.Length(FindBarMs - 20))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fade.Completed += (_, _) =>
            {
                // Esc then Ctrl+F inside the fade: the bar is open again and its fade-in is
                // already running, so this must not collapse it back.
                if (_findOpen) return;
                FindBar.Visibility = Visibility.Collapsed;
                HideReplaceRow();
                FindBar.BeginAnimation(UIElement.OpacityProperty, null);
                FindBar.Opacity = 0;
            };
            FindBar.BeginAnimation(UIElement.OpacityProperty, fade);

            _findHits.Clear();
            _findIndex = -1;
            RefreshGlobalHighlights();
            RepaintFindMatches();
            Editor.Focus();
        }

        // ── Bar event handlers (wired in MainWindow.xaml) ─────────

        private void FindBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            _findTerm = FindBox.Text ?? "";
            RunFind();
            ScrollToCurrentFind();
        }

        private void FindNext_Click(object sender, RoutedEventArgs e) => StepFind(1);
        private void FindPrev_Click(object sender, RoutedEventArgs e) => StepFind(-1);
        private void FindClose_Click(object sender, RoutedEventArgs e) => CloseFindBar();

        /// <summary>Enter steps forward, Shift+Enter back - the find box's own convention, kept
        /// separate from the window-level F3 so it works while the box has the keyboard.</summary>
        private void FindBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            StepFind((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            e.Handled = true;
        }

        // ── Replace (#14) ────────────────────────────────────────

        /// <summary>Ctrl+H. Opens the bar (or keeps it) with the replace row expanded, and puts
        /// the keyboard in the replace box.</summary>
        internal void OpenReplaceBar()
        {
            if (!CanEditCurrentNote()) return;   // a trashed note or a read-only database
            bool barWasOpen = _findOpen;
            OpenFindBar();
            if (!_replaceOpen)
            {
                _replaceOpen = true;
                ReplaceRow.Visibility = Visibility.Visible;
                // The card just got taller; pull it back inside the note body if it was parked
                // against the bottom edge. After layout, so the new height is real.
                if (barWasOpen && Controls.Anim.Enabled) SlideReplaceRow();
                else Dispatcher.BeginInvoke(new Action(ClampFindBar), DispatcherPriority.Loaded);
            }
            ReplaceBox.Focus();
            ReplaceBox.SelectAll();
        }

        /// <summary>The row slides out under the find row of a bar that is already there.</summary>
        private void SlideReplaceRow()
        {
            ReplaceRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var slide = new DoubleAnimation(0, ReplaceRow.DesiredSize.Height - ReplaceRow.Margin.Top, Controls.Anim.Length(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            slide.Completed += (_, _) =>
            {
                if (!_replaceOpen) return;
                ReplaceRow.BeginAnimation(MaxHeightProperty, null);
                ReplaceRow.MaxHeight = double.PositiveInfinity;
                Dispatcher.BeginInvoke(new Action(ClampFindBar), DispatcherPriority.Loaded);
            };
            ReplaceRow.BeginAnimation(MaxHeightProperty, slide);
        }

        private void HideReplaceRow()
        {
            ReplaceRow.BeginAnimation(MaxHeightProperty, null);
            ReplaceRow.MaxHeight = double.PositiveInfinity;
            ReplaceRow.Visibility = Visibility.Collapsed;
        }

        /// <summary>What the given hit becomes: the replace box verbatim, or for regex the
        /// pattern's substitution ($1 groups and friends) evaluated against that hit.</summary>
        private string ReplacementFor((int Start, int Length) hit)
        {
            string repl = ReplaceBox.Text ?? "";
            if (!_findRegex) return repl;
            return ReplacementFor(hit, TryBuildFindRegex());
        }

        /// <summary>As above with a regex built once by the caller, so Replace All does not build one per hit.</summary>
        private string ReplacementFor((int Start, int Length) hit, System.Text.RegularExpressions.Regex? rx)
        {
            string repl = ReplaceBox.Text ?? "";
            if (!_findRegex || rx == null) return repl;
            return DocumentReplacement.Substitute(rx, _findPlain, hit.Start, hit.Length, repl);
        }

        /// <summary>Replaces the CURRENT match and steps to the next one.</summary>
        private void ReplaceCurrent_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditCurrentNote()) return;
            if (_findPlainStale) RunFind(keepIndex: true);
            if (_findIndex < 0 || _findIndex >= _findHits.Count) return;

            var hit = _findHits[_findIndex];
            string repl;
            try { repl = ReplacementFor(hit); }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                FlashStatus(Loc("Str_St_FindTooSlow"));
                return;
            }

            // Refresh after the edit before choosing the next match. The next hit must be
            // past the replacement even when it still contains the term ("a" -> "aa").
            int resumeAt = hit.Start + repl.Length;
            ApplyReplacements(new[] { (hit.Start, hit.Length, repl) });
            RunFind();

            if (_findHits.Count > 0)
            {
                _findIndex = 0;
                for (int i = 0; i < _findHits.Count; i++)
                    if (_findHits[i].Start >= resumeAt) { _findIndex = i; break; }
                UpdateFindCount();
                RepaintFindMatches();
            }
            ScrollToCurrentFind();
        }

        /// <summary>Replaces every match in the note as ONE editor undo unit. Offsets were
        /// collected once by the find pass; they are applied BACK-TO-FRONT so each earlier
        /// offset is still valid when its turn comes (#14).</summary>
        private void ReplaceAll_Click(object sender, RoutedEventArgs e)
        {
            if (!CanEditCurrentNote()) return;
            if (_findPlainStale) RunFind(keepIndex: true);
            if (_findHits.Count == 0) return;

            // The find pass counts OVERLAPPING matches; a replace can only consume each
            // character once, so overlaps collapse greedily left-to-right first.
            var hits = new List<(int Start, int Length)>(_findHits.Count);
            int lastEnd = -1;
            foreach (var h in _findHits)
            {
                if (h.Start < lastEnd) continue;
                hits.Add(h);
                lastEnd = h.Start + h.Length;
            }
            var repls = new List<string>(hits.Count);
            // Every substitution is evaluated before the first edit, so a pattern that hits its
            // deadline leaves the note exactly as it was.
            var rx = _findRegex ? TryBuildFindRegex() : null;
            try { foreach (var h in hits) repls.Add(ReplacementFor(h, rx)); }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                FlashStatus(Loc("Str_St_FindTooSlow"));
                return;
            }

            // BeginChange batches everything inside into a single undo unit and holds the
            // TextChanged storm until EndChange, so the cache invalidation runs once.
            var edits = new List<(int Start, int Length, string Text)>();
            for (int i = 0; i < hits.Count; i++) edits.Add((hits[i].Start, hits[i].Length, repls[i]));
            int applied = ApplyReplacements(edits);

            RunFind();

            FlashStatus(string.Format(Loc("Str_St_Replaced"), applied));
        }

        private int ApplyReplacements(IReadOnlyList<(int Start, int Length, string Text)> edits) =>
#if NET48
            DocumentReplacement.Apply(Editor, edits);
#else
            Editor.Engine.Replace(edits);
#endif

        /// <summary>Toggles one of the three match options; the family Tag="on" lights it.</summary>
        private void FindOption_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b) b.Tag = (b.Tag as string) == "on" ? null : "on";
            _findCase  = (FindCaseBtn.Tag as string) == "on";
            _findWord  = (FindWordBtn.Tag as string) == "on";
            _findRegex = (FindRegexBtn.Tag as string) == "on";
            RunFind();
            ScrollToCurrentFind();
        }

        /// <summary>Enter in the replace box replaces the current match; Ctrl+Enter replaces all.</summary>
        private void ReplaceBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                ReplaceAll_Click(this, new RoutedEventArgs());
            else
                ReplaceCurrent_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }

        // Read by the adorner, which lives outside this class.
        internal bool FindIsOpen => (_findOpen || HasGlobalSearch) && !_loadingNote && !_findPlainStale;
        internal IReadOnlyList<(int Start, int Length)> FindHits => _findOpen || !HasGlobalSearch ? _findHits : _globalFindHits;
        internal int FindCurrentIndex => _findOpen ? _findIndex : _globalFindIndex;
#if NET48
        internal TextPointer? FindPointerFor(int offset) => PointerForOffset(offset);
#endif
    }

#if NET48
    /// <summary>
    /// Paints the match highlights. Same contract as SelectionTextAdorner: hit-test invisible,
    /// never touches the document, and clamps to the viewport - GetCharacterRect on a position
    /// off screen forces WPF to format the lines in between, which is the #16 hang.
    /// </summary>
    internal sealed class FindMatchAdorner : Adorner
    {
        private readonly RichTextBox _rtb;
        private readonly MainWindow _win;
        private DispatcherOperation? _repaintOperation;

        public FindMatchAdorner(RichTextBox rtb, MainWindow win) : base(rtb)
        {
            _rtb = rtb;
            _win = win;
            IsHitTestVisible = false;
            rtb.TextChanged += (_, _) => InvalidateVisual();
            rtb.SizeChanged += (_, _) => InvalidateVisual();
            rtb.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, _) => InvalidateVisual()));
        }

        protected override void OnRender(DrawingContext dc)
        {
            try { RenderMatches(dc); }
            catch { }   // a render pass must never take the app down
        }

        internal void RepaintAfterLayout()
        {
            InvalidateVisual();
            // A replacement refreshes the hits before WPF has refreshed its text view.
            // The first render can therefore be empty; repaint once after layout settles.
            if (_repaintOperation != null) return;
            _repaintOperation = Dispatcher.BeginInvoke(new Action(() =>
            {
                _repaintOperation = null;
                InvalidateVisual();
            }), DispatcherPriority.Loaded);
        }

        private void RenderMatches(DrawingContext dc)
        {
            if (!_win.FindIsOpen || _win.FindHits.Count == 0 || !_rtb.IsLoaded) return;

            Brush fill = _rtb.TryFindResource("FindMatchBrush") as Brush
                         ?? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xD5, 0x4F));
            // The bands paint OVER the text, so the current one stays as see-through as the rest
            // and is told apart by its outline: at 0xAA it hid the very word it pointed at, worst
            // on themes with orange text (Mourning).
            Brush current = _rtb.TryFindResource("FindCurrentMatchBrush") as Brush
                            ?? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x8A, 0x00));
            var outline = new Pen(_rtb.TryFindResource("TextBrush") as Brush ?? Brushes.Black, 2);

            // The visible slice, as offsets. Everything outside it is skipped without ever asking
            // for its rectangle, which is what keeps this off the formatting path.
            var topPos = _rtb.GetPositionFromPoint(new Point(0, 0), true);
            var bottomPos = _rtb.GetPositionFromPoint(
                new Point(Math.Max(0, _rtb.ActualWidth - 1), Math.Max(0, _rtb.ActualHeight - 1)), true);
            if (topPos == null || bottomPos == null) return;

            dc.PushClip(new RectangleGeometry(new Rect(_rtb.RenderSize)));

            for (int i = 0; i < _win.FindHits.Count; i++)
            {
                var (start, length) = _win.FindHits[i];
                TextPointer? a = _win.FindPointerFor(start);
                if (a == null || a.CompareTo(topPos) < 0 || a.CompareTo(bottomPos) > 0) continue;
                // Resolve the end through the run map too: symbol offsets include formatting
                // boundaries. Never request a rectangle below the visible slice for a long hit.
                TextPointer? b = _win.FindPointerFor(start + length - 1)
                    ?.GetPositionAtOffset(1, LogicalDirection.Forward);
                if (b == null) continue;

                Rect ra = a.GetCharacterRect(LogicalDirection.Forward);
                Rect rb = b.CompareTo(bottomPos) > 0 ? Rect.Empty
                    : b.GetCharacterRect(LogicalDirection.Backward);
                if (ra.IsEmpty) continue;

                // One rectangle per match, and only when it did not wrap: a wrapped match would
                // need a band per visual line, and asking for those means walking lines. A
                // wrapped hit is drawn as its first line only rather than paying that price.
                double right = (rb.IsEmpty || Math.Abs(rb.Top - ra.Top) > 0.5) ? _rtb.ActualWidth : rb.Right;
                dc.DrawRectangle(i == _win.FindCurrentIndex ? current : fill,
                                 i == _win.FindCurrentIndex ? outline : null,
                                 new Rect(ra.Left, ra.Top, Math.Max(1, right - ra.Left), ra.Height));
            }

            dc.Pop();
        }
    }
#endif
}
