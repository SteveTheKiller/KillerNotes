using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Optional markdown/HTML preview. When the note's plain text looks like markdown or
    // HTML, a Preview submenu appears in the format bar with three picks: Source (raw),
    // Rendered (the WYSIWYG page), and Split (both side by side). F4 cycles them. The
    // rendered page is a WPF FlowDocument, drawn by WPF like every other surface: markdown
    // converts through MarkdownConvert, HTML through HtmlConvert, and neither runs
    // anything. The last picked mode persists per app - a note that opens as undetected
    // always starts in Source.
    public partial class MainWindow
    {
        private enum DocKind { None, Markdown, Html }
        private DocKind _docKind = DocKind.None;

        // Source: editor full width, no browser.  Rendered: browser full width, editor
        // hidden.  Split: both side by side (the pre-1.3.2 shape). Persisted app-wide
        // under the PreviewMode setting, so a tech who lives in Rendered gets Rendered
        // on the next detected note without re-picking every time.
        private enum PreviewMode { Source, Rendered, Split }
        private PreviewMode _previewMode = PreviewMode.Source;

        // Legacy shorthand: everything that used to ask "is the pane open" wants to know
        // "am I in Rendered or Split", so a computed alias keeps those call sites working.
        private bool PreviewOpen => _previewMode != PreviewMode.Source;

        private const string PreviewModeSettingKey = "PreviewMode";

        // Created on first preview open and dropped on Source, so an idle window carries no
        // second document. Read-only viewer with selection, so Ctrl+A / Ctrl+C still work.
#if NET48
        private FlowDocumentScrollViewer? _previewViewer;
#else
        private NoteView? _previewViewer;   // Linux/Preview.Linux.cs makes it and fills it
#endif
        private DispatcherTimer? _previewRefreshTimer;

        // The preview's body size and face, matching what the page used before.
        private const double PreviewFontSize = 13;
        private const string PreviewFont = "Segoe UI";

#if NET48
        private FlowDocumentScrollViewer PreviewViewerLazy()
        {
            if (_previewViewer == null)
            {
                _previewViewer = new FlowDocumentScrollViewer
                {
                    IsToolBarVisible = false,
                    IsSelectionEnabled = true,
                    Focusable = true,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    BorderBrush = Brushes.Transparent,
                    SelectionOpacity = Services.AppTheme.ReadingSelectionOpacity,
                };
                _previewViewer.SetResourceReference(Control.ForegroundProperty, "TextBrush");
                _previewViewer.SetResourceReference(FlowDocumentScrollViewer.SelectionBrushProperty, "ReadingSelectionBrush");
                _previewViewer.Loaded += (box, _) => SelectionTextAdorner.Attach((Control)box);
                _previewViewer.AddHandler(Hyperlink.RequestNavigateEvent,
                    new System.Windows.Navigation.RequestNavigateEventHandler(PreviewLink_RequestNavigate));
                _previewViewer.PreviewKeyDown += PreviewViewer_PreviewKeyDown;
                // The preview's card: Copy and Select all as tiles (Shell/NoteCards.cs, the KillerUI card
                // rules). Copy keeps its spot and dims while nothing is selected; the text editor opens
                // this menu itself, so its state is set as the card opens.
                var viewer = _previewViewer;
                ContextMenu PreviewCard()
                {
                    string copyName = Loc("Str_Ctx_Copy");
                    var menu = NoteCards.Build(null, new[]
                    {
                        new KillerFamily.Controls.CardTile("", copyName, "Ctrl+C",
                            () => ApplicationCommands.Copy.Execute(null, viewer)),
                        new KillerFamily.Controls.CardTile("", Loc("Str_Ctx_SelectAll"), "Ctrl+A",
                            () => ApplicationCommands.SelectAll.Execute(null, viewer)),
                    });
                    menu.Opened += (_, _) =>
                    {
                        foreach (var tile in NoteCards.Tiles(menu))
                            if (System.Windows.Automation.AutomationProperties.GetName(tile) == copyName)
                                tile.IsEnabled = viewer.Selection is { IsEmpty: false };
                    };
                    return menu;
                }
                _previewViewer.ContextMenu = PreviewCard();
                // The tiles carry their captions as text, so a language switch builds the card again.
                LocaleManager.LocaleChanged += () => viewer.ContextMenu = PreviewCard();

                // The same film grain every other surface carries, behind the text.
                var grain = new Border { IsHitTestVisible = false };
                grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
                grain.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
                grain.SetBinding(Border.CornerRadiusProperty,
                    new System.Windows.Data.Binding(nameof(Border.CornerRadius)) { Source = PreviewPane });

                var host = new Grid();
                host.Children.Add(grain);
                host.Children.Add(_previewViewer);
                PreviewPane.Child = host;
            }
            return _previewViewer;
        }

        private ScrollViewer? PreviewScroller() =>
            _previewViewer?.Template?.FindName("PART_ContentHost", _previewViewer) as ScrollViewer;

        /// <summary>Reading keys for the preview: Home, End, Page Up/Down, the arrows and Space
        /// scroll it, the same set the editor answers to.</summary>
        private void PreviewViewer_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var sv = PreviewScroller();
            if (sv == null || Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ||
                Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            switch (e.Key)
            {
                case Key.Home:     sv.ScrollToTop(); break;
                case Key.End:      sv.ScrollToBottom(); break;
                case Key.PageUp:   sv.PageUp(); break;
                case Key.PageDown: sv.PageDown(); break;
                case Key.Up:       sv.ScrollToVerticalOffset(sv.VerticalOffset - 40); break;
                case Key.Down:     sv.ScrollToVerticalOffset(sv.VerticalOffset + 40); break;
                case Key.Space:    if (shift) sv.PageUp(); else sv.PageDown(); break;
                default: return;
            }
            e.Handled = true;
        }

        // Clicked links open in the default browser. The converters only ever make http,
        // https and mailto links, so nothing else can arrive here.
        private void PreviewLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            e.Handled = true;
            if (e.Uri == null) return;
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { /* no browser - ignore */ }
        }
#endif

        /// <summary>The top meets the format bar; only the outer bottom corners are rounded.</summary>
        private void ApplyPreviewCorners()
        {
            var r = TryFindResource("PanelCornerRadius") is CornerRadius cr ? cr : new CornerRadius(4);
            // The bottom-right corner belongs to the outline when it is open beside the preview.
            double right = _outlineOpen ? 0 : r.BottomRight;   // Headings.cs
            PreviewPane.CornerRadius = _previewMode == PreviewMode.Rendered
                ? new CornerRadius(0, 0, right, r.BottomLeft)
                : new CornerRadius(0, 0, right, 0);
        }

        private string EditorPlainText() =>
#if NET48
            new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;
#else
            Documents.NoteText.Of(Editor.Engine.Note);
#endif

        /// <summary>App-wide switch for the markdown/HTML detection (#14). On unless turned off.
        /// The detector itself is the real fix for the false positives - this is the blunt "stop
        /// guessing" option for anyone who never wants a preview offered.</summary>
        private static bool DetectMarkdownGlobally =>
            App.GetSetting("DetectMarkdown") != "off";

        /// <summary>The app-wide off switch for detection.</summary>
        private void PreviewDetectGlobal_Click(object? sender, RoutedEventArgs e)
        {
            bool on = !DetectMarkdownGlobally;
            App.SetSetting("DetectMarkdown", on ? "on" : "off");
            AboutDetectMarkdown.IsChecked = on;   // the App Settings row mirrors Alt+V
            RefreshList(preserveScroll: true);
            UpdatePreviewState();
            FlashStatus(Loc(on ? "Str_St_PreviewGlobalOn" : "Str_St_PreviewGlobalOff"));
        }

        /// <summary>The settings row for the same switch (1.7.0; it used to be a note-menu row).</summary>
        private void AboutDetectMarkdown_Click(object? sender, RoutedEventArgs e)
        {
            if ((AboutDetectMarkdown.IsChecked == true) != DetectMarkdownGlobally) PreviewDetectGlobal_Click(sender, e);
        }

        /// <summary>Re-applies the note's effective kind; shows/hides the picker and refreshes an
        /// open pane. Called after a note loads and after every autosave. On a note that stops
        /// being detected mid-edit, the mode snaps back to Source and the browser is torn down
        /// exactly as it would be on an explicit pick.</summary>
        private void UpdatePreviewState(bool preserveScroll = false)
        {
            string text = EditorPlainText();
            var previousKind = _docKind;
            // A note stored as markdown is markdown whatever its text looks like, so it always
            // gets the preview and F4. Detection only guesses for rich-text notes.
            _docKind = CurrentIsMarkdown ? DocKind.Markdown
                : DetectMarkdownGlobally ? DetectDocKind(text) : DocKind.None;
            foreach (var note in _notes.Concat(_sidebarItems.OfType<Models.Note>()).Where(n => n.Id == _currentId))
                note.DetectedMarkdown = _docKind == DocKind.Markdown;
            // The outline reads # headings from a detected markdown note (Headings.cs), and it is
            // built before this runs on a note load, so a change of kind rebuilds it.
            if (_docKind != previousKind) RefreshOutline();
            ApplyFormatMode();
            bool detected = _docKind != DocKind.None;
            PreviewMenuItem.Visibility = detected ? Visibility.Visible : Visibility.Collapsed;
            PreviewModeBtn.Visibility = PreviewMenuItem.Visibility;
            UpdatePreviewPickerVisibility();
            SyncPreviewMenuChecks();
            if (!detected && PreviewOpen) SetPreviewMode(PreviewMode.Source, persist: false);
            else if (PreviewOpen) RenderPreview(text, preserveScroll);
        }

        /// <summary>Puts a freshly loaded note in the mode last picked. Note load only: autosave also
        /// runs UpdatePreviewState, and a pick made on this note must survive that.</summary>
        private void RestorePreviewMode()
        {
            if (_docKind == DocKind.None || _loadFailed) return;
            SetPreviewMode(OpeningPreviewMode(App.GetSetting(PreviewModeSettingKey),
                string.IsNullOrWhiteSpace(EditorPlainText()) || _findOpen || GlobalSearchHasWords), persist: false);
        }

        /// <summary>Find paints and scrolls the editor, so it brings the editor back. The pick stays saved.</summary>
        private void ShowEditorForFind()
        {
            if (_previewMode == PreviewMode.Rendered) SetPreviewMode(PreviewMode.Source, persist: false);
        }

        /// <summary>The mode last picked, except that a note that needs its editor opens in Source: a
        /// blank one is written there, and a search shows its hits there.</summary>
        private static PreviewMode OpeningPreviewMode(string? saved, bool needsEditor) =>
            !needsEditor && Enum.TryParse(saved, out PreviewMode mode) && Enum.IsDefined(typeof(PreviewMode), mode)
                ? mode : PreviewMode.Source;

        /// <summary>Marks the current mode on the three-way submenu and clears the others.
        /// One is always shown as picked so the picker never looks empty.</summary>
        private void SyncPreviewMenuChecks()
        {
            _syncingPreviewPickers = true;
            try
            {
                foreach (var picker in new[] { PreviewModeBtn, PreviewTitleBtn })
                {
                    if (picker.Items.Count == 0) FillPreviewPicker(picker);
                    picker.SelectedValue = _previewMode.ToString();
                }
            }
            finally { _syncingPreviewPickers = false; }
        }

        private bool _syncingPreviewPickers;

        private void UpdatePreviewPickerVisibility() =>
            PreviewTitleBtn.Visibility = _docKind != DocKind.None && (FormatBar.Visibility != Visibility.Visible || _fmtMinimized)
                ? Visibility.Visible : Visibility.Collapsed;

        private void FillPreviewPicker(ComboBox picker)
        {
            foreach (var (mode, label, gesture, glyph) in new[]
            {
                (PreviewMode.Source, "Str_Preview_Source", "Ctrl+Shift+F6", "</>"),
                (PreviewMode.Rendered, "Str_Preview_Rendered", "Ctrl+Shift+F7", "\uE7B3"),
                (PreviewMode.Split, "Str_Preview_Split", "Ctrl+Shift+F8", "\uE89A"),
            })
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new TextBlock { Text = glyph, Width = 20, Margin = new Thickness(0,0,4,0),
                    FontFamily = new FontFamily(mode == PreviewMode.Source ? "Consolas" : "Segoe MDL2 Assets"), FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center });
                var text = new TextBlock();
                text.SetResourceReference(TextBlock.TextProperty, label);
                content.Children.Add(text);
                var item = new ComboBoxItem { Content = content, Tag = mode.ToString() };
                item.SetResourceReference(Control.FontFamilyProperty, "UiFont");
                item.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, label);
                System.Windows.Automation.AutomationProperties.SetAcceleratorKey(item, gesture);
                item.ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(Loc(label), gesture);
                item.ToolTipOpening += (_, _) => item.ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(Loc(label), gesture);
                picker.Items.Add(item);
            }
            void FitWidth() => FitPreviewPickerWidth(picker);
            picker.Loaded += (_, _) => FitWidth();
            LocaleManager.LocaleChanged += FitWidth;
            ThemeManager.ThemeChanged += FitWidth;
            Closed += (_, _) =>
            {
                LocaleManager.LocaleChanged -= FitWidth;
                ThemeManager.ThemeChanged -= FitWidth;
            };
            FitWidth();
        }

        private void FitPreviewPickerWidth(ComboBox picker)
        {
            double dip = VisualTreeHelper.GetDpi(picker).PixelsPerDip;
            double TextWidth(string text, Typeface face, double size) => new FormattedText(text, CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, face, size, picker.Foreground ?? Brushes.Black, dip).WidthIncludingTrailingWhitespace;
            var font = new Typeface(picker.FontFamily, picker.FontStyle, picker.FontWeight, picker.FontStretch);
            double label = Math.Max(TextWidth(Loc("Str_Preview_Source"), font, picker.FontSize),
                Math.Max(TextWidth(Loc("Str_Preview_Rendered"), font, picker.FontSize), TextWidth(Loc("Str_Preview_Split"), font, picker.FontSize)));
            // Loaded runs again whenever the title moves (DockedTitle.cs), and a late one can land while
            // the theme dictionaries are being swapped out. Without the theme's combo tokens there is
            // nothing to measure; the next theme or locale change fits the width again.
            if (picker.TryFindResource("ComboChevMargin") is not Thickness arrowMargin ||
                picker.TryFindResource("ComboChevGlyphMargin") is not Thickness glyphMargin ||
                picker.TryFindResource("ComboButtonMinWidth") is not double minArrow ||
                picker.TryFindResource("ComboChevGlyph") is not string glyph ||
                picker.TryFindResource("ComboChevFont") is not FontFamily glyphFont) return;
            double arrow = Math.Max(minArrow,
                TextWidth(glyph,
                    new Typeface(glyphFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 8)
                + glyphMargin.Left + glyphMargin.Right) + arrowMargin.Left + arrowMargin.Right;
            // Reserve the icon, its gap, and the family dropdown's own padding and arrow.
            picker.Width = Math.Ceiling(24 + label + arrow + picker.Padding.Left + picker.Padding.Right
                + picker.BorderThickness.Left + picker.BorderThickness.Right + 2);
        }

        private void PreviewMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_syncingPreviewPickers && sender is ComboBox { SelectedValue: string value }
                && Enum.TryParse(value, out PreviewMode mode) && mode != _previewMode) SetPreviewMode(mode);
        }

        private void PreviewPicker_ToolTipOpening(object sender, ToolTipEventArgs e) =>
            ((ComboBox)sender).ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(
                Loc("Str_Preview_Source") + " / " + Loc("Str_Preview_Rendered") + " / " + Loc("Str_Preview_Split"), "F4");

        private void QueuePreviewRefresh()
        {
            if (!PreviewOpen || _loadingNote) return;
            if (_previewRefreshTimer == null)
            {
                _previewRefreshTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250),
                };
                _previewRefreshTimer.Tick += (_, _) =>
                {
                    _previewRefreshTimer.Stop();
                    UpdatePreviewState(preserveScroll: true);
                };
            }
            _previewRefreshTimer.Stop();
            _previewRefreshTimer.Start();
        }

        // HTML detection requires real HTML tags outside Markdown code spans and fences.
        // Angle-bracket placeholders in technical notes are ordinary text.
        private static DocKind DetectDocKind(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return DocKind.None;
            if (PreviewDocument.HasHtml(t)) return DocKind.Html;

            return PreviewDocument.IsMarkdown(t) ? DocKind.Markdown : DocKind.None;
        }

        // Three submenu picks - one radio-style choice at a time. Each drives the same
        // SetPreviewMode; the click handlers exist only because MenuItem.Click needs a
        // named target.
        private void PreviewSource_Click(object sender, RoutedEventArgs e)   => SetPreviewMode(PreviewMode.Source);
        private void PreviewRendered_Click(object sender, RoutedEventArgs e) => SetPreviewMode(PreviewMode.Rendered);
        private void PreviewSplit_Click(object sender, RoutedEventArgs e)    => SetPreviewMode(PreviewMode.Split);

        /// <summary>F4 handler. Cycles Source -> Rendered -> Split -> Source on a detected
        /// note, and is a no-op on an undetected one so the key never fires blind.</summary>
        private void CyclePreviewMode()
        {
            if (PreviewMenuItem.Visibility != Visibility.Visible) return;
            PreviewMode next = _previewMode switch
            {
                PreviewMode.Source   => PreviewMode.Rendered,
                PreviewMode.Rendered => PreviewMode.Split,
                _                    => PreviewMode.Source,
            };
            SetPreviewMode(next);
        }

        /// <summary>Applies a mode change: swaps the two column widths, toggles the editor's
        /// visibility, and brings up or drops the preview viewer.</summary>
        private void SetPreviewMode(PreviewMode mode, bool persist = true)
        {
            if (mode == _previewMode) { SyncPreviewMenuChecks(); return; }
            _previewMode = mode;
            switch (mode)
            {
                case PreviewMode.Source:
                    _previewRefreshTimer?.Stop();
                    EditorCol.Width = new GridLength(1, GridUnitType.Star);
                    Editor.Visibility = Visibility.Visible;
                    PreviewCol.Width = new GridLength(0);
                    PreviewPane.Visibility = Visibility.Collapsed;
                    if (_previewViewer != null)
                    {
                        // Focus leaving with the viewer would land nowhere, so hand it to the note.
                        bool hadFocus = _previewViewer.IsKeyboardFocusWithin;
                        _previewViewer = null;
                        PreviewPane.Child = null;
                        if (hadFocus) Editor.Focus();
                    }
                    break;

                case PreviewMode.Rendered:
                    EditorCol.Width = new GridLength(0);
                    Editor.Visibility = Visibility.Collapsed;
                    PreviewCol.Width = new GridLength(1, GridUnitType.Star);
                    PreviewPane.Visibility = Visibility.Visible;
                    RenderPreview(EditorPlainText());
                    break;

                case PreviewMode.Split:
                    EditorCol.Width = new GridLength(1, GridUnitType.Star);
                    Editor.Visibility = Visibility.Visible;
                    PreviewCol.Width = new GridLength(1, GridUnitType.Star);
                    PreviewPane.Visibility = Visibility.Visible;
                    RenderPreview(EditorPlainText());
                    break;
            }
            // Only Split has a draggable divider, and only Split needs the limits that keep either
            // side from being dragged away to nothing. The other modes set a column to 0.
            bool split = mode == PreviewMode.Split;
            PreviewPane.BorderThickness = split ? new Thickness(1, 0, 0, 0) : new Thickness(0);
            PreviewDividerCol.Width = new GridLength(split ? 6 : 0);
            EditorCol.MinWidth = split ? 200 : 0;
            PreviewCol.MinWidth = split ? 200 : 0;
            PreviewSplitter.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
            ApplyFormatMode();
            QueuePreviewMinimum();
            SyncPreviewMenuChecks();
            if (persist) App.SetSetting(PreviewModeSettingKey, mode.ToString());
        }

        private readonly WindowMinimumPolicy _previewMinimumPolicy = new();

        private void InitPreviewMinimum()
        {
            ScaleHost.LayoutUpdated += (_, _) => QueuePreviewMinimum();
            LocationChanged += (_, _) => QueuePreviewMinimum();
            StateChanged += (_, _) => QueuePreviewMinimum();
        }

        private double PreviewMinimumWidth()
        {
            if (_previewMode != PreviewMode.Split) return 720;
            double scale = _appScale > 0 ? _appScale : 1;
            double chrome = RootBorder.BorderThickness.Left + RootBorder.BorderThickness.Right
                + RootGrid.Margin.Left + RootGrid.Margin.Right;
            double paneChrome = ContentPane.Margin.Left + ContentPane.Margin.Right
                + ContentPane.BorderThickness.Left + ContentPane.BorderThickness.Right;
            double columns = SidebarCol.ActualWidth + GutterCol.ActualWidth + OutlineCol.ActualWidth
                + PreviewDividerCol.Width.Value + 400;
            return Math.Max(720, Math.Ceiling(chrome + (columns + paneChrome) * scale));
        }

        private void QueuePreviewMinimum()
        {
            if (_previewMode == PreviewMode.Split && EditorArea.ActualWidth > 0)
            {
                double width = EditorArea.ActualWidth;
                bool constrained = PreviewMinimumWidth() > PreviewWorkAreaWidth();
                GutterCol.MaxWidth = constrained ? width * .15 : double.PositiveInfinity;
                OutlineCol.MaxWidth = constrained ? width * .3 : double.PositiveInfinity;
                double remaining = Math.Max(0, width - Math.Min(GutterCol.ActualWidth, GutterCol.MaxWidth)
                    - Math.Min(OutlineCol.ActualWidth, OutlineCol.MaxWidth) - PreviewDividerCol.Width.Value);
                EditorCol.MinWidth = PreviewCol.MinWidth = constrained ? Math.Min(200, remaining / 2) : 200;
            }
            else
            {
                GutterCol.MaxWidth = OutlineCol.MaxWidth = double.PositiveInfinity;
            }
            _previewMinimumPolicy.Queue(this, PreviewMinimumWidth, PreviewWorkAreaWidth);
        }

#if NET48
        private double PreviewWorkAreaWidth()
        {
            IntPtr monitor = MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return SystemParameters.WorkArea.Width;
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            return Math.Max(1, (info.rcWork.right - info.rcWork.left) / scale);
        }

        private void RenderPreview(string text, bool preserveScroll = false)
        {
            try
            {
                var viewer = PreviewViewerLazy();
                double? keep = preserveScroll ? PreviewScroller()?.VerticalOffset : null;

                FlowDocument doc = PreviewDocument.Render(text, PreviewFontSize);
                doc.FontFamily = new FontFamily(PreviewFont);
                doc.PagePadding = new Thickness(12, 12, 18, 12);
                doc.Background = Brushes.Transparent;
                doc.SetResourceReference(FlowDocument.ForegroundProperty, "TextBrush");
                StylePreviewBlocks(doc.Blocks);
                // Each rendered line reads its own way; code blocks stay left to right (NoteTextDirection.cs).
                NoteTextDirection.Apply(doc, markdown: false, LayoutDirection.Current);

                ApplyPreviewCorners();
                viewer.Document = doc;

                if (keep.HasValue)
                    Dispatcher.BeginInvoke(new Action(() => PreviewScroller()?.ScrollToVerticalOffset(keep.Value)),
                        DispatcherPriority.Loaded);
                // Rendered mode hides the editor, so give the preview the keyboard: Home, End,
                // Page Up/Down and the arrows then scroll it.
                if (_previewMode == PreviewMode.Rendered && !preserveScroll
                    && !PreviewModeBtn.IsDropDownOpen && !PreviewTitleBtn.IsDropDownOpen
                    && !PreviewModeBtn.IsKeyboardFocusWithin && !PreviewTitleBtn.IsKeyboardFocusWithin)
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        // Arrowing through the notes list stays in the list.
                        if (!SidebarPanel.IsKeyboardFocusWithin) _previewViewer?.Focus();
                    }), DispatcherPriority.Input);
            }
            catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_PreviewFailed"), ex.Message); }
        }

        /// <summary>Theme-live colors for the converted document: links take the accent, code
        /// takes the code tint. Resource references, so a theme switch restyles them in place.</summary>
        private static void StylePreviewBlocks(BlockCollection blocks)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Paragraph p:
                        if (IsCodeFont(p.FontFamily)) p.SetResourceReference(TextElement.BackgroundProperty, "CardBorderBrush");
                        StylePreviewInlines(p.Inlines);
                        break;
                    case Section s:
                        StylePreviewBlocks(s.Blocks);
                        break;
                    case List l:
                        foreach (var li in l.ListItems) StylePreviewBlocks(li.Blocks);
                        break;
                    case Table t:
                        t.SetResourceReference(Block.BorderBrushProperty, "TextBrush");
                        foreach (var g in t.RowGroups)
                            foreach (var row in g.Rows)
                                foreach (var cell in row.Cells)
                                {
                                    cell.SetResourceReference(TableCell.BorderBrushProperty, "TextBrush");
                                    StylePreviewBlocks(cell.Blocks);
                                }
                        break;
                }
            }
        }

        private static void StylePreviewInlines(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case Hyperlink h:
                        h.SetResourceReference(TextElement.ForegroundProperty, "PrimaryBrush");
                        StylePreviewInlines(h.Inlines);
                        break;
                    case Span s:
                        StylePreviewInlines(s.Inlines);
                        break;
                    case Run r when r.ReadLocalValue(TextElement.FontFamilyProperty) is FontFamily f && IsCodeFont(f):
                        r.SetResourceReference(TextElement.BackgroundProperty, "CardBorderBrush");
                        break;
                }
            }
        }

        private static bool IsCodeFont(FontFamily? f) =>
            f != null && f.Source.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0;
#endif

        // Theme color as #RRGGBB for the HTML export (ImportExport.cs), as the note has it in the app.
        private static string BrushHex(string key, string fallback) =>
            Controls.GrainTexture.PlainColor(KillerFamily.Theming.PaneColors.Find(key)) is Color c
                ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
                : fallback;
    }
}
