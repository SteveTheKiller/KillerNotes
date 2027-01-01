using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Font size, editor zoom, full color picker, spell check, word wrap.
    public partial class MainWindow
    {
        // ---- Font size / editor zoom / full color picker / spell check (1.0.1, #1) ----

        private static readonly int[] FontSizes = [10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48];
        private double _editorZoom = 1.0;
        private bool _syncingFontSizeSlider;
        private DispatcherTimer? _fontSizeApplyTimer;
        private int _pendingFontSize;
        private long _pendingFontSizeNote = -1;
        private Func<bool>? _pendingFontSizeStands;   // true while the text it was chosen for is still selected
        private bool _fontSizeDragging;
#if NET48
        private int _viewportAnchorOffset;
        private double _viewportAnchorY;
        private long _viewportAnchorNote = -1;
        private int _viewportRestoreToken;
        private bool _restoringViewportAnchor;
#endif

        /// <summary>Called once from InitEditor: restores the remembered editor zoom and
        /// wires Ctrl+wheel. Zoom is a view setting (LayoutTransform), not note content.</summary>
        private void InitEditorView()
        {
            if (int.TryParse(App.GetSetting("EditorZoom"), out int pct) && pct >= 50 && pct <= 300 && pct != 100)
            {
                _editorZoom = pct / 100.0;
                Editor.LayoutTransform = new ScaleTransform(_editorZoom, _editorZoom);
            }
            Editor.PreviewMouseWheel += Editor_PreviewMouseWheel;
#if NET48
            Editor.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, e) =>
                {
                    if (!_restoringViewportAnchor && e.VerticalChange != 0 &&
                        e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0)
                        CaptureViewportAnchor();
                }));
            Editor.SizeChanged += (_, e) =>
            {
                if (e.WidthChanged) RestoreViewportAnchorAfterReflow();
            };
#endif
            InitFontSizeSlider();
            // Keep the size dropdown showing the size under the caret/selection.
            Editor.SelectionChanged += (_, _) => UpdateFontSizeDisplay();
            InitFormatBarState();         // the on face for the formats that are on (FormatBarState.cs)
#if NET48
            InitSelectionTextOverlay();   // 98SE white-on-navy selection (EditorSelectionText.cs)
#endif
            InitFindBar();                // in-note find match highlights (FindBar.cs)
        }

#if NET48
        private void CaptureViewportAnchor()
        {
            if (_currentId < 0 || Editor.Document == null) return;
            var point = Editor.GetPositionFromPoint(new Point(2, 2), snapToText: true);
            if (point == null) return;
            _viewportAnchorOffset = Editor.Document.ContentStart.GetOffsetToPosition(point);
            _viewportAnchorY = point.GetCharacterRect(LogicalDirection.Forward).Top;
            _viewportAnchorNote = _currentId;
        }

        private void RestoreViewportAnchorAfterReflow()
        {
            if (_viewportAnchorNote != _currentId || _viewportAnchorOffset <= 0) return;
            int token = ++_viewportRestoreToken;
            int tries = 0;

            void Restore()
            {
                if (token != _viewportRestoreToken || _viewportAnchorNote != _currentId) return;
                var point = Editor.Document.ContentStart.GetPositionAtOffset(_viewportAnchorOffset);
                if (point == null) return;

                Rect rect = point.GetCharacterRect(LogicalDirection.Forward);
                if (!rect.IsEmpty)
                {
                    _restoringViewportAnchor = true;
                    Editor.ScrollToVerticalOffset(Math.Max(0,
                        Editor.VerticalOffset + rect.Top - _viewportAnchorY));
                    _restoringViewportAnchor = false;
                }

                if (++tries >= 4) return;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                timer.Tick += (_, _) => { timer.Stop(); Restore(); };
                timer.Start();
            }

            Dispatcher.BeginInvoke(new Action(Restore), DispatcherPriority.Loaded);
        }
#endif

        private void Editor_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // A tilt of the wheel moves nothing up or down. On Linux it arrives here, and the note view scrolls it
            // sideways; on Windows it never does (TiltWheel.cs takes it from the window).
            if (e.Delta == 0) return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                SetEditorZoom(_editorZoom + (e.Delta > 0 ? 0.1 : -0.1));
            else
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
                Editor.ScrollToVerticalOffset(Editor.VerticalOffset
                    - NoteWheelStep(e.Delta, SystemParameters.WheelScrollLines, Editor.ViewportHeight, _editorZoom));
#if !NET48
                // A touchpad moves both ways in one event. Sideways as far as the note view goes for a tilt.
                if (e.Inner is Avalonia.Input.PointerWheelEventArgs { Delta.X: not 0 and double across })
                    Editor.Offset = Editor.Offset.WithX(Editor.Offset.X - across * Editor.Surface.ScrollSize.Width);
#endif
            }
            e.Handled = true;
        }

        /// <summary>Pixels of the note (in the editor's own, unzoomed units) one wheel movement
        /// scrolls. 80 per line of Windows' "lines to scroll" setting, so the default 3 lines is
        /// 240 a notch; it was a fixed 120 that ignored the setting, and a long note or a tall
        /// screenshot took far too much spinning. "One screen at a time" (-1) is a viewport less
        /// a line of overlap. Divided by the zoom so a notch covers the same distance on screen
        /// at every zoom level.</summary>
        internal static double NoteWheelStep(int delta, int wheelLines, double viewport, double zoom)
        {
            const double PerLine = 80;
            double notches = delta / 120.0;
            double perNotch = wheelLines < 0
                ? Math.Max(PerLine, viewport * zoom - PerLine)
                : PerLine * wheelLines;
            return notches * perNotch / zoom;
        }

        /// <summary>Clamps to 50-300%, applies, persists, announces. Ctrl+0 resets to 100.</summary>
        private void SetEditorZoom(double zoom)
        {
            zoom = Math.Round(Math.Max(0.5, Math.Min(3.0, zoom)), 2);
            _editorZoom = zoom;
            Editor.LayoutTransform = zoom == 1.0 ? Transform.Identity : new ScaleTransform(zoom, zoom);
            App.SetSetting("EditorZoom", ((int)Math.Round(zoom * 100)).ToString());
            FlashStatus(string.Format(Loc("Str_St_Zoom"), (int)Math.Round(zoom * 100)));
            RebuildLineNumbers();   // LineNumbers.cs (numbers track the editor zoom)
        }

        private void FontSizeBtn_Click(object sender, RoutedEventArgs e)
        {
            FlushPendingFontSize();
            double size = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : 13;
            _syncingFontSizeSlider = true;
            FontSizeSlider.Value = Math.Max(FontSizeSlider.Minimum, Math.Min(FontSizeSlider.Maximum, Math.Round(size)));
            FontSizeSliderValue.Text = Math.Round(FontSizeSlider.Value).ToString();
            _syncingFontSizeSlider = false;
            if (FontSizePopup.IsOpen) { FontSizePopup.IsOpen = false; return; }
            FillFontSizeCard();   // FormatBarCards.cs
            FontSizePopup.PlacementTarget = FontSizeBtn;
            FontSizePopup.IsOpen = true;
            Anim.FadeIn(FontSizePopup);
        }

        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingFontSizeSlider || FontSizeSliderValue == null) return;
            int size = (int)Math.Round(e.NewValue);
            FontSizeSliderValue.Text = size.ToString();
            if (!FontSizePopup.IsOpen || _fontSizeApplyTimer == null) return;
            QueueFontSize(size);
        }

        private void InitFontSizeSlider()
        {
            _fontSizeApplyTimer = new DispatcherTimer(DispatcherPriority.Background, Editor.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(150),
            };
            _fontSizeApplyTimer.Tick += (_, _) => FlushPendingFontSize();
            FontSizeSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
            {
                _fontSizeDragging = true;
                _fontSizeApplyTimer.Stop();
            }), handledEventsToo: true);
            FontSizeSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
            {
                _fontSizeDragging = false;
                if (_pendingFontSizeNote >= 0) _fontSizeApplyTimer.Start();
            }), handledEventsToo: true);
            FontSizePopup.Closed += (_, _) =>
            {
                _fontSizeDragging = false;
                FlushPendingFontSize();
            };
            CancelPendingFontSize();
        }

        private void QueueFontSize(int size)
        {
            _pendingFontSize = size;
            _pendingFontSizeNote = _currentId;
            var (start, end) = (Editor.Selection.Start, Editor.Selection.End);
            _pendingFontSizeStands = () => start.CompareTo(Editor.Selection.Start) == 0 && end.CompareTo(Editor.Selection.End) == 0;
            _fontSizeApplyTimer?.Stop();
            // A pause while holding the thumb must not reformat a huge selection mid-drag.
            if (!_fontSizeDragging) _fontSizeApplyTimer?.Start();
        }

        private void FlushPendingFontSize()
        {
            if (_fontSizeDragging) return;
            bool apply = _pendingFontSizeNote >= 0 && _pendingFontSizeNote == _currentId &&
                         !Editor.IsReadOnly && !_loadingNote && !_currentInTrash &&
                         _pendingFontSizeStands?.Invoke() == true;
            int size = _pendingFontSize;
            CancelPendingFontSize();
            if (apply) ApplyFontSize(size, focusEditor: false);
        }

        private void CancelPendingFontSize()
        {
            _fontSizeApplyTimer?.Stop();
            _pendingFontSizeNote = -1;
            _pendingFontSizeStands = null;
        }

        // Hover the dropdown and scroll to step through the size ladder - no click needed.
        private void FontSizeBtn_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta == 0) return;   // a tilt of the wheel, which Linux hands here: no step up or down
            e.Handled = true;
            if (_currentId < 0) return;
            FlushPendingFontSize();
            double cur = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : 13;
            int idx = ClosestSizeIndex(cur) + (e.Delta > 0 ? 1 : -1);
            idx = Math.Max(0, Math.Min(FontSizes.Length - 1, idx));
            ApplyFontSize(FontSizes[idx]);
        }

        private void ApplyFontSize(int size, bool focusEditor = true)
        {
            ApplyToSelection(TextElement.FontSizeProperty, (double)size, focusEditor);
            FontSizeText.Text = size.ToString();
        }

        /// <summary>"-" when the selection mixes sizes.</summary>
        private void UpdateFontSizeDisplay() =>
            FontSizeText.Text = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d
                ? Math.Round(d).ToString() : "-";

        private static int ClosestSizeIndex(double size)
        {
            int best = 0;
            for (int i = 1; i < FontSizes.Length; i++)
                if (Math.Abs(FontSizes[i] - size) < Math.Abs(FontSizes[best] - size)) best = i;
            return best;
        }

        // "More..." in the color flyout: the full family picker (ColorPickerDialog).

        private void FgMore_Click(object sender, RoutedEventArgs e)
        {
            ColorPopup.IsOpen = false;
            var cur = (Editor.Selection.GetPropertyValue(TextElement.ForegroundProperty) as SolidColorBrush)?.Color
                      ?? (KillerFamily.Theming.PaneColors.Find("TextBrush") as SolidColorBrush)?.Color ?? Colors.White;
            var dlg = new ColorPickerDialog(this, cur);
            // Confirmed, not ShowDialog() == true: the close fade nulls DialogResult
            // (ColorPickerDialog.Confirmed doc).
            dlg.ShowDialog();
            if (dlg.Confirmed)
                ApplyToSelection(TextElement.ForegroundProperty, new SolidColorBrush(dlg.SelectedColor));
        }

        private void BgMore_Click(object sender, RoutedEventArgs e)
        {
            ColorPopup.IsOpen = false;
            var cur = (Editor.Selection.GetPropertyValue(TextElement.BackgroundProperty) as SolidColorBrush)?.Color
                      ?? Color.FromRgb(0x7A, 0x6A, 0x00);
            var dlg = new ColorPickerDialog(this, cur);
            dlg.ShowDialog();
            if (dlg.Confirmed)
                ApplyToSelection(TextElement.BackgroundProperty, new SolidColorBrush(dlg.SelectedColor));
        }

        // ---- Spell check (per note, off by default; Windows spell checking APIs, and the installed dictionaries on Linux) ----

        // WPF's spell checker walks the WHOLE document on the UI thread. On a huge pasted
        // script it grinds for minutes before the first squiggle appears, which reads as
        // spell check not working at all AND the app being unusable at once
        // (2026-08-08) - and the setting persists per note, so that note re-hung the app on
        // every load. Above this many characters the toggle refuses and says so, and the
        // load path quietly stays off.
        private const int MaxSpellCheckChars = 50_000;

        private bool NoteTooBigForSpellCheck()
#if NET48
            => new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd)
                   .Text.Length > MaxSpellCheckChars;
#else
            => Editor.Engine.Flat.Length > MaxSpellCheckChars;
#endif

        private void Spell_Click(object sender, RoutedEventArgs e)
        {
            if (_currentId < 0) return;
            bool on = !Editor.SpellCheck.IsEnabled;
            if (on && NoteTooBigForSpellCheck())
            {
                FlashStatus(Loc("Str_St_SpellTooBig"));
                return;
            }
#if !NET48
            if (on && !SpellingSwitch.CanCheck)   // Linux\SpellCheck.cs
            {
                FlashStatus(string.Format(Loc("Str_St_SpellNoDictionary"), SpellingSwitch.Package));
                return;
            }
#endif
            ApplySpellCheck(on);
            NoteStore.SetSpellCheck(_currentId, on);
            if (_notes.FirstOrDefault(n => n.Id == _currentId) is Note meta) meta.SpellCheck = on;
            FlashStatus(Loc(on ? "Str_St_SpellOn" : "Str_St_SpellOff"));
        }

        /// <summary>Applies the state to the editor and updates the note-menu checkmark.
        /// TextElement.Foreground is inherited, so setting it on the icon Grid colors
        /// both the "abc" and the check mark at once.</summary>
        private void ApplySpellCheck(bool on)
        {
            // The load path's rescue: a note saved with spell check on that has since grown
            // past the cap must not re-hang the app the moment it opens.
            if (on && NoteTooBigForSpellCheck()) on = false;
            try { Editor.SpellCheck.IsEnabled = on; }
            catch { on = false; }   // OS spell checking unavailable - stay off quietly
        }

        // ---- Word wrap toggle (global view setting, remembered like zoom) ----
        // Wrap on (default): the document page width is auto, so text wraps to the editor
        // pane. Off: a wide fixed page width, so long lines and over-wide images/tables do
        // not wrap and the editor's horizontal scrollbar (MainWindow.xaml) can reach them.
        // The button lights in the accent while wrap is on. Editor.Document is reused across
        // note loads (Notes.cs OpenNote clears blocks, not the document), so the page width
        // persists; OpenNote re-asserts it after each load to be safe.
        private bool _wordWrap = true;
        private const double NoWrapPageWidth = 4000;

        private void InitWordWrap() => ApplyWordWrap(App.GetSetting("WordWrap") != "off");

        private void WordWrap_Click(object sender, RoutedEventArgs e)
        {
            ApplyWordWrap(!_wordWrap);
            App.SetSetting("WordWrap", _wordWrap ? "on" : "off");
            FlashStatus(Loc(_wordWrap ? "Str_St_WrapOn" : "Str_St_WrapOff"));
        }

        private void ApplyWordWrap(bool wrap)
        {
            _wordWrap = wrap;
#if NET48
            Editor.Document.PageWidth = wrap ? double.NaN : NoWrapPageWidth;
#else
            Editor.PageWidth = wrap ? double.NaN : NoWrapPageWidth;
#endif
            UpdatePagePadding();
        }

        // ---- Page width presets (#31; Services/PageWidth.cs) ----
        // Full, Wide, Medium and Narrow cap the text column and center it by turning the slack
        // into side padding, recomputed whenever the editor pane changes size. A global view
        // setting like word wrap. With wrap off the page is the 4000px no-wrap page, so the cap
        // is left alone there: it would only push the text off to the right.
        private PageWidthMode _pageWidth = PageWidthMode.Full;
        private Thickness _basePagePadding = new(5, 0, 5, 0);   // the RichTextBox's own document padding

        private void InitPageWidth()
        {
#if NET48
            Thickness own = Editor.Document.PagePadding;
            if (!double.IsNaN(own.Left) && !double.IsNaN(own.Right) && !double.IsNaN(own.Top) && !double.IsNaN(own.Bottom))
                _basePagePadding = own;
#else
            _basePagePadding = Editor.PagePadding;
#endif
            Editor.SizeChanged += (_, _) => UpdatePagePadding();
            // The vertical scrollbar coming or going changes the viewport width without resizing
            // the editor, so SizeChanged alone left the column off center by half a scrollbar.
            // No feedback loop: the column itself stays at the cap, so its line count is the same.
            Editor.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, e) => { if (e.ViewportWidthChange != 0) UpdatePagePadding(); }));
            foreach (var (radio, mode) in PageWidthRadios())
                DescribeSurface(radio, PageWidthLabel(mode), PageWidthGesture(mode));
            ApplyPageWidth(PageWidth.Parse(App.GetSetting(PageWidth.Setting)), announce: false);
        }

        private (RadioButton Radio, PageWidthMode Mode)[] PageWidthRadios() =>
        [
            (PageWidthFullRadio, PageWidthMode.Full), (PageWidthWideRadio, PageWidthMode.Wide),
            (PageWidthMediumRadio, PageWidthMode.Medium), (PageWidthNarrowRadio, PageWidthMode.Narrow),
        ];

        private static string PageWidthLabel(PageWidthMode mode) => "Str_PW_" + mode;

        private static string PageWidthGesture(PageWidthMode mode) => mode switch
        {
            PageWidthMode.Wide => "Alt+Shift+E",
            PageWidthMode.Medium => "Alt+Shift+M",
            PageWidthMode.Narrow => "Alt+Shift+N",
            _ => "Alt+Shift+W",
        };

        private void PageWidthFull_Click(object sender, RoutedEventArgs e) => ApplyPageWidth(PageWidthMode.Full);
        private void PageWidthWide_Click(object sender, RoutedEventArgs e) => ApplyPageWidth(PageWidthMode.Wide);
        private void PageWidthMedium_Click(object sender, RoutedEventArgs e) => ApplyPageWidth(PageWidthMode.Medium);
        private void PageWidthNarrow_Click(object sender, RoutedEventArgs e) => ApplyPageWidth(PageWidthMode.Narrow);

        /// <summary>A footer radio: Checked fires for the one the user clicked and again when
        /// ApplyPageWidth syncs the group, so the setting only changes when it is a real change.</summary>
        private void PageWidthRadio_Checked(object sender, RoutedEventArgs e)
        {
            foreach (var (radio, mode) in PageWidthRadios())
                if (ReferenceEquals(radio, sender) && mode != _pageWidth) ApplyPageWidth(mode);
        }

        private void ApplyPageWidth(PageWidthMode mode, bool announce = true)
        {
            bool changed = mode != _pageWidth;
            _pageWidth = mode;
            foreach (var (radio, m) in PageWidthRadios()) radio.IsChecked = m == mode;
            UpdatePagePadding();
            if (!changed) return;
            App.SetSetting(PageWidth.Setting, PageWidth.Serialize(mode));
            if (announce) FlashStatus(Loc(PageWidthLabel(mode)));
        }

        private void UpdatePagePadding()
        {
            Thickness want = _wordWrap
                ? PageWidth.Padding(_pageWidth, Editor.ViewportWidth, _basePagePadding)
                : _basePagePadding;
            want = WithTitleInset(want, _titleInset);   // room for the title riding the note (DockedTitle.cs)
#if NET48
            if (Editor.Document.PagePadding != want) Editor.Document.PagePadding = want;
#else
            if (Editor.PagePadding != want) Editor.PagePadding = want;
#endif
        }
    }
}
