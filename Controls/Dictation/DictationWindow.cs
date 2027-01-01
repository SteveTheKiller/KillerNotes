using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;   // PlacementMode, for the waveform's editing menu
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerFamily.Accessibility;
using KillerFamily.Controls;

namespace KillerNotes.Controls.Dictation
{
    /// <summary>The chip an Embed or Save changes left in a note: its recording's hash, and the
    /// note and database it sits in. The pad keeps it so the next Save replaces that chip.</summary>
    internal readonly record struct EmbeddedRecording(string Hash, long NoteId, string? Database);

    /// <summary>Turns a recording into text, as DictationRecorder.Transcribe does.</summary>
    internal delegate Heard? Recognizer(byte[] wav, Action<string, int> said, Func<int, bool> step);

    /// <summary>
    /// Dictation pad (F8). A modeless companion window, built the same way as the SketchPad: family
    /// card chrome, a themed caption band, bevels on the beveled themes, and a fade in and out.
    ///
    /// Record -> stop -> transcribe, then either drop the text into the note at the caret or embed
    /// the recording itself for playback. Recording and recognition are both offline
    /// (Services/DictationRecorder.cs) - nothing is uploaded.
    /// </summary>
    internal sealed partial class DictationWindow : Window
    {
        private readonly Action<string> _printText;
        /// <summary>The edit ordinal, note, and database travel together when the pad saves. What
        /// comes back is the chip now in the note, or null when nothing was placed.</summary>
        private readonly Func<byte[], int, string?, long, string?, EmbeddedRecording?> _embedAudio;

        private PickerBorder _outerBorder = null!;
        private Border _bevelLight = null!, _bevelDark = null!;
        private Grid _body = null!;   // the padded content grid, for live margin re-apply on theme switch
        private Border _grainB = null!;   // root grain layer - its corner radius tracks the card's

        /// <summary>Re-asserts the card chrome (corner radius, drop shadow, grain rounding) from
        /// the CURRENT theme. Called at Loaded and on every live theme switch: these were baked
        /// once at construction, so a switched theme kept the old card shape (2026-08-08).</summary>
        private void EnsureCardChrome()
        {
            // Halo 0 on a flat theme - 98SE declares DialogHaloMargin 0 and a flush window; the
            // hardcoded 20 left a phantom band outside the frame (same fix as the SketchPad).
            bool flat = TryFindResource("UseDialogCaption") is true;
            _outerBorder.Margin = flat ? new Thickness(0) : new Thickness(20);
            // The resize grab must TRACK the halo (same fix as the SketchPad's 24): with the halo
            // at 0 the 8px band sits ON the window and eats the top of the caption - the cursor
            // turns into a resize handle where the drag and the X should be. 4 is the Win98-style
            // thin frame grab.
            WindowChrome.SetWindowChrome(this, new WindowChrome
            { CaptionHeight = 0, ResizeBorderThickness = new Thickness((flat ? 4 : 8) * KillerFamily.Windowing.DialogScale.Drawn(this)), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
            _outerBorder.CornerRadius = Application.Current.TryFindResource("WindowCornerRadius") is CornerRadius r
                ? r : new CornerRadius(0);
            double so = Application.Current.TryFindResource("PaneShadowOpacity") is double v ? v : 0.60;
            _outerBorder.Effect = so > 0
                ? new DropShadowEffect
                  { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = so,
                    RenderingBias = RenderingBias.Quality }
                : null;
            _grainB?.CornerRadius = _outerBorder.CornerRadius;
            // Inner pane shadows (waveform, transcript) follow the theme live too.
            foreach (var shadow in _paneShadows) shadow.Effect = PaneShadowOrNull();
        }
        private Button _recordBtn = null!, _transcribeBtn = null!, _printBtn = null!, _embedBtn = null!, _playBtn = null!;
        private TextBox _transcript = null!;
        private TextBlock _status = null!, _elapsed = null!;
        private WaveformView _wave = null!;
        // 100ms: fast enough that the waveform scrolls smoothly against a 50ms envelope bucket,
        // slow enough not to repaint the window pointlessly.
        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) };

        private byte[]? _wav;
        private int _durationMs;
        private bool _closeFaded;
        private readonly Recognizer? _recognize;

        internal DictationWindow(Window? owner, Action<string> printText, Func<byte[], int, string?, long, string?, EmbeddedRecording?> embedAudio,
                                 Recognizer? recognize = null, Action<EmbeddedRecording, string>? keepWords = null, Func<long>? openNote = null)
        {
            _keepWords = keepWords;
            _openNote = openNote;
            _printText = printText;
            _embedAudio = embedAudio;
            _recognize = recognize;

            Title = "KillerNotes - " + L("Str_Dict_Title", "Dictation");
            SetResourceReference(FontFamilyProperty, "UiFont");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.CanResize;
            // In the taskbar and Alt+Tab, same as the SketchPad (free sibling windows need a
            // taskbar entry to switch between; 2026-08-08).
            ShowInTaskbar = true;
            Background = Brushes.Transparent;
            // Text rendering, matching MainWindow.xaml:10 and FileDialog.xaml:16-17. This window set
            // neither, so its text fell back to Ideal formatting with default (grayscale) rendering
            // and came out soft next to every other window in the app.
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            // Landscape, not portrait: the waveform is the thing being worked on and it reads along
            // the X axis, so width is what buys precision when slicing. The transcript is a couple
            // of sentences and does not need the depth it had.
            // Defaults AT the minimums - the pad opens as small as it can legally be and grows with
            // its text (DictationWindow.Size.cs).
            Width = 520; Height = 360;
            MinWidth = 520; MinHeight = 360;
            TakeOwnSize();
            WatchSize();
            // 8 on the normal themes; thin on a flat theme or it eats the caption - see the
            // matching logic in EnsureCardChrome, which re-derives this on every theme change.
            WindowChrome.SetWindowChrome(this, new WindowChrome
            { CaptionHeight = 0, ResizeBorderThickness = new Thickness(TryFindResource("UseDialogCaption") is true ? 4 : 8), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });

            BuildUi();
            ToolWindow.OpenOver(this, owner);   // never Owner = owner
            DialogShortcuts.Button(this, _recordBtn, "Alt+R", Key.R, ModifierKeys.Alt);
            DialogShortcuts.Button(this, _playBtn, "Alt+P", Key.P, ModifierKeys.Alt);
            DialogShortcuts.Button(this, _transcribeBtn, "Alt+T", Key.T, ModifierKeys.Alt);
            DialogShortcuts.Button(this, _printBtn, "Ctrl+Enter", Key.Enter, ModifierKeys.Control);
            DialogShortcuts.Button(this, _embedBtn, "Alt+E", Key.E, ModifierKeys.Alt);
            void WaveKey(string gesture, Key key, string action) => DialogShortcuts.Bind(this, _wave,
                gesture, key, ModifierKeys.Alt, () => WaveAction(action), () => _wav != null && !DictationRecorder.IsRecording && !_transcribing);
            WaveKey("Alt+S", Key.S, "slice");
            WaveKey("Alt+C", Key.C, "copy");
            WaveKey("Alt+D", Key.D, "delete");
            WaveKey("Alt+V", Key.V, "paste");
            WaveKey("Alt+L", Key.L, "clear");
            WaveKey("Alt+Z", Key.Z, "undo");
            WaveKey("Alt+Left", Key.Left, "back");
            WaveKey("Alt+Right", Key.Right, "forward");
            DialogShortcuts.Describe(_wave, "Alt+S / Alt+C / Alt+D / Alt+V / Alt+L / Alt+Z / Alt+Left / Alt+Right");
            // Screen readers get the keys above; sighted users see them beside each verb on the
            // waveform's right-click menu, so no tooltip lists all eight over the waveform.
            ToolTipService.SetIsEnabled(_wave, false);

            // Margins are Thickness values and cannot be resource references, so a live theme
            // switch re-applies them; grain and the caption swap are resource-driven already.
            void OnThemeChanged()
            {
                _body.Margin = TryFindResource("UseDialogCaption") is true
                    ? new Thickness(4, 4, 4, 6) : new Thickness(16, 10, 16, 14);
                EnsureCardChrome();   // radius + shadow + grain rounding follow the new theme live
            }
            KillerNotes.Services.ThemeManager.ThemeChanged += OnThemeChanged;
            Closed += (_, _) => KillerNotes.Services.ThemeManager.ThemeChanged -= OnThemeChanged;

            Opacity = 0;
            Loaded += (_, _) => { EnsureCardChrome(); Anim.FadeIn(this); };
            _tick.Tick += (_, _) =>
            {
                _elapsed.Text = Format(DictationRecorder.ElapsedMs);
                _wave.SetPeaks(DictationRecorder.EnvelopeSnapshot());
            };

            // Esc closes. WindowStyle.None means there are no caption buttons, so without this and
            // the X on the title band the window could only be dismissed by closing the app.
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                Close();
                e.Handled = true;
            };
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!KeepUnfinished() || !MayLetGo()) { e.Cancel = true; return; }
            // Abandon an in-flight take rather than leaving the capture device open.
            // HoldsDevice too: a Stop whose teardown failed has already cleared IsRecording but
            // still holds the microphone open.
            if (DictationRecorder.IsRecording || DictationRecorder.HoldsDevice) DictationRecorder.Cancel();
            _tick.Stop();
            // The take only ever lived in memory, so closing without embedding leaves no audio of
            // the user anywhere on disk.
            _playTick?.Stop();
            _scrubTick?.Stop();
            DictationPlayer.StopFor(this);   // a chip playing in the note keeps playing
            KeepWords();
            _wav = null;
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        private static string Format(long ms) => DurationText.Format(ms);

        private static string L(string key, string fallback) =>
            Application.Current.TryFindResource(key) as string ?? fallback;

        private static Style? S(string key) => Application.Current.TryFindResource(key) as Style;

        private static void SetButtonFace(Button button, int glyph, string caption)
        {
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            face.Children.Add(new KillerFamily.Controls.CutIcon
            {
                Size = 20, Icon = glyph == 0xE8D2 ? "transcribe" : null,
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = char.ConvertFromUtf32(glyph), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15 },
            });
            face.Children.Add(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center });
            button.Content = face;
            button.ToolTip = caption;
            System.Windows.Automation.AutomationProperties.SetName(button, caption);
        }

        private void BuildUi()
        {
            _outerBorder = new PickerBorder
            {
                BorderThickness = new Thickness(1),
                CornerRadius = Application.Current.TryFindResource("WindowCornerRadius") is CornerRadius r ? r : new CornerRadius(0),
                // Flat themes are FLUSH from the first frame (DialogHaloMargin 0 on 98SE);
                // EnsureCardChrome keeps this current across live switches.
                Margin = TryFindResource("UseDialogCaption") is true ? new Thickness(0) : new Thickness(20),
            };
            _outerBorder.SetResourceReference(Border.BorderBrushProperty, "WindowEdgeBrush");
            _outerBorder.SetResourceReference(Border.BorderThicknessProperty, "WindowEdgeThickness");
            _outerBorder.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
            double shadowOp = Application.Current.TryFindResource("PaneShadowOpacity") is double so ? so : 0.60;
            if (shadowOp > 0)
                _outerBorder.Effect = new DropShadowEffect
                { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = shadowOp,
                  RenderingBias = RenderingBias.Quality };

            var root = new Grid();
            // Grain via RESOURCE REFERENCES, not values baked at build: a pad built under a
            // grainy theme kept its texture after a live switch to 98SE, whose GrainOpacity is
            // 0 (2026-08-08). Same fix as the SketchPad's two grain layers.
            _grainB = new Border { IsHitTestVisible = false, CornerRadius = _outerBorder.CornerRadius };
            _grainB.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            _grainB.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
            root.Children.Add(_grainB);

            var shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // caption band
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });  // content
            root.Children.Add(shell);

            shell.Children.Add(BuildTitleBand());

            // Skinny sides on a beveled theme, same notepad treatment as the SketchPad; the
            // standard themes keep their full air. (2026-08-08)
            var body = new Grid
            {
                Margin = TryFindResource("UseDialogCaption") is true
                    ? new Thickness(4, 4, 4, 6) : new Thickness(16, 10, 16, 14)
            };
            _body = body;
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                        // 0 controls
            // Waveform and transcript SHARE the flexible space, each with a FLOOR. A short window
            // used to crush the transcript to a sliver while the waveform kept its full 132px
            // (2026-08-08): the waveform row now gives ground too - never below 72px, never
            // above the 132 it was fixed at - and the transcript never drops below 64px.
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 72, MaxHeight = 140 });   // 1 waveform (140 = 132 + its 8px bottom margin)
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                        // 2 status
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 64 });   // 3 transcript
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                        // 4 buttons
            Grid.SetRow(body, 1);
            shell.Children.Add(body);

            BuildControls(body);
            BuildTranscript(body);
            BuildButtons(body);

            // (The close button is built INSIDE the caption band - see BuildTitleBand. It used to be
            // parented onto the card here and top-aligned, which is why it sat flush against the
            // window edge instead of centered in the bar like the main window's.)

            // Bevels last, so the raised edge draws over everything (family pattern).
            _bevelLight = new Border { IsHitTestVisible = false };
            _bevelLight.SetResourceReference(Border.BorderBrushProperty, "BevelLightBrush");
            _bevelLight.SetResourceReference(Border.BorderThicknessProperty, "BevelLightThickness");
            _bevelDark = new Border { IsHitTestVisible = false };
            _bevelDark.SetResourceReference(Border.BorderBrushProperty, "BevelDarkBrush");
            _bevelDark.SetResourceReference(Border.BorderThicknessProperty, "BevelDarkThickness");
            root.Children.Add(_bevelLight);
            root.Children.Add(_bevelDark);

            // The shared window frame - DialogChrome.WindowFrame, the same 5px sizing border the
            // main window, SketchPad and every dialog draw. The pair above is the shared CONTROL
            // bevel and is a different thing. Nothing on a flat theme. (2026-08-07)
            // Shared corner grip (DialogChrome) - the pad was ALREADY resizable, but with the
            // resize border hidden out in the shadow halo nothing said so; the visible grip is
            // the same one the SketchPad carries. (2026-08-08)
            root.Children.Add(KillerNotes.Controls.DialogFrame.ResizeGrip(this));
            root.Children.Add(KillerNotes.Controls.DialogFrame.WindowFrame());
            KillerNotes.Controls.DialogFrame.InsetForFrame(shell);

            _outerBorder.Child = root;
            Content = _outerBorder;
        }

        private Border BuildTitleBand()
        {
            // TitleBarPadding and TitleBarHeight - the SAME two keys the main window's caption uses,
            // not a hardcoded 14px inset and the separate DialogTitleBarHeight. Those two differences
            // are exactly why this bar never lined up with the main one.
            // NO Padding on the band. It used to take TitleBarPadding here, but the close button
            // inside it separately carries CaptionButtonsMargin, and once that key gained a top
            // inset the two stacked and the button sat 4px down instead of 2. SketchPad has always
            // done it the other way - a bare band, with the padding on the MARK only - and that is
            // the one that lines up, so this now matches it. The mark takes the padding below.
            var band = new Border { Cursor = DragCursors.Open };
            band.SetResourceReference(Border.BackgroundProperty, "DialogTitleBarBrush");
            band.SetResourceReference(HeightProperty, "TitleBarHeight");
            band.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else if (e.ButtonState == MouseButtonState.Pressed)
                {
                    // DragMove blocks for the whole move, so the override brackets it rather than
                    // being cleared from a button-up handler that never runs.
                    DragCursors.BeginDrag();
                    try { DragMove(); } catch { } finally { DragCursors.EndDrag(); }
                }
            };
            // The wordmark, same as SketchPad and Databases - this used to be the bare word
            // "Dictation" in the content font, which is why this one dialog looked like it came
            // from a different app. DialogChrome owns the mark now (see that file).
            var caption = DialogChrome.Wordmark(L("Str_Dict_Title", "Dictation"));
            // The inset the band used to apply, moved onto the mark - SketchPad's arrangement.
            ((FrameworkElement)caption).SetResourceReference(FrameworkElement.MarginProperty, "TitleBarPadding");

            // The close button lives IN the band, right-aligned and vertically centered - the same
            // placement as the main window's. DialogChrome sizes it from CaptionButtonWidth/Height
            // and insets it with CaptionButtonsMargin, so it is the identical button.
            var head = new Grid();
            head.Children.Add(caption);
            var close = DialogChrome.CloseGlyph(L("Str_Dict_Close", "Close (Esc)"), Close);
            close.SetResourceReference(MarginProperty, "ToolWindowCloseMargin");
            DialogShortcuts.Describe(close, "Esc");
            head.Children.Add(close);
            // No grain layer of its own: DialogTitleBarBrush is transparent on every grainy theme, so the
            // window's grain already shows through, and a second coat made the caption speckle.
            band.Child = head;
            Grid.SetRow(band, 0);
            return band;
        }

        private void BuildControls(Grid body)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };

            _recordBtn = new Button { Content = L("Str_Dict_Record", "Record"), MinWidth = 96, Height = 30,
                                      Style = S("SurfaceButton") };
            SetButtonFace(_recordBtn, 0xE720, L("Str_Dict_Record", "Record"));
            _recordBtn.Click += (_, _) => ToggleRecord();
            row.Children.Add(_recordBtn);

            _playBtn = new Button { Content = L("Str_Dict_Play", "Play"), MinWidth = 76, Height = 30,
                                    Margin = new Thickness(8, 0, 0, 0), IsEnabled = false, Style = S("SurfaceButton") };
            SetButtonFace(_playBtn, 0xE768, L("Str_Dict_Play", "Play"));
            _playBtn.Click += (_, _) => Play();
            row.Children.Add(_playBtn);

            _transcribeBtn = new Button { Content = L("Str_Dict_Transcribe", "Transcribe"), MinWidth = 96, Height = 30,
                                          Margin = new Thickness(8, 0, 0, 0), IsEnabled = false, Style = S("SurfaceButton") };
            SetButtonFace(_transcribeBtn, 0xE8D2, L("Str_Dict_Transcribe", "Transcribe"));
            _transcribeBtn.Click += (_, _) => Transcribe();
            row.Children.Add(_transcribeBtn);

            _elapsed = new TextBlock { Text = "0:00", FontSize = 14,
                                       VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            _elapsed.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            row.Children.Add(_elapsed);

            Grid.SetRow(row, 0);
            body.Children.Add(row);

            // Live waveform, in its own framed strip under the controls. Window = 0 throughout, so
            // it always fits the WHOLE take across the full width - see WaveformView.Window for why
            // the scrolling tail was dropped.
            var waveFrame = new Border
            {
                // NO fixed Height: the row definition owns the size now (72 to 132, giving ground
                // to the transcript when the window is short - see the body row comments). The
                // waveform is still the editing surface and still gets first claim on the space.
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
            };
            // PaneBorderBrush, not InputBorderBrush. The waveform is a content PANE - it displays,
            // it is not typed into - and its face is PaneBrush, so it takes the pane edge like
            // every other pane in the app. InputBorderBrush is the edge of a text field and is a
            // deliberately brighter tone on several themes (#787878 on Black against a #1c1c1c
            // pane edge), which made this one box glare next to everything around it.
            waveFrame.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            waveFrame.SetResourceReference(PaneEdge.LineProperty, "PaneBorderBrush");
            if (Application.Current.TryFindResource("ControlCornerRadius") is CornerRadius wr)
                waveFrame.CornerRadius = wr;

            // The inset is on the waveform, not the frame's Padding, so the grain layer beside it
            // covers the frame edge to edge instead of leaving a bare ring inside the border.
            _wave = new WaveformView { Window = 0, Cursor = Cursors.Hand, Margin = new Thickness(4, 3, 4, 3),
                Focusable = true, ContextMenu = KillerNotes.Shell.NoteCards.Menu() };
            _wave.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Str_Dict_Title");
            _wave.GotKeyboardFocus += (_, _) => waveFrame.SetResourceReference(PaneEdge.LineProperty, "PrimaryBrush");
            _wave.LostKeyboardFocus += (_, _) => waveFrame.SetResourceReference(PaneEdge.LineProperty, "PaneBorderBrush");
            // Scrub: press to jump, hold and move to scrape through the take. Capture so a drag that
            // wanders outside the waveform keeps seeking instead of stopping dead at the edge.
            _wave.MouseLeftButtonDown += (_, ev) =>
            {
                if (_wav == null) return;
                _wave.Focus();
                _wave.CaptureMouse();
                SeekTo(_wave.FractionAt(ev.GetPosition(_wave).X));
            };
            _wave.MouseMove += (_, ev) =>
            {
                if (_wav == null || !_wave.IsMouseCaptured || ev.LeftButton != MouseButtonState.Pressed) return;
                ScrubTo(_wave.FractionAt(ev.GetPosition(_wave).X));
            };
            _wave.MouseLeftButtonUp += (_, _) => _wave.ReleaseMouseCapture();
            // Right-click selects the segment under the cursor and opens the editing menu, so the
            // thing being acted on is highlighted before any of the verbs are read.
            _wave.ContextMenuOpening += (_, ev) =>
            {
                ev.Handled = true;
                if (_wav == null) return;
                bool keyboard = ev.CursorLeft < 0;
                _menuFraction = keyboard ? Math.Max(0, _wave.Progress) : _wave.FractionAt(Mouse.GetPosition(_wave).X);
                _wave.SelectedSegment = _wave.SegmentAt(_menuFraction);
                ShowWaveMenu(keyboard);
            };
            waveFrame.Child = Grained(_wave, waveFrame.CornerRadius);
            var waveHost = Sunken(waveFrame, waveFrame.Margin);
            waveFrame.Margin = new Thickness(0);
            Grid.SetRow(waveHost, 1);
            body.Children.Add(waveHost);

            _status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) };
            _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            // Say up front when the machine has no recognizer, rather than after a take is recorded.
            _status.Text = CanRecognize ? L("Str_Dict_Ready", "Ready. Record, then transcribe or embed the audio.") : NoEngineText;
            Grid.SetRow(_status, 2);
            body.Children.Add(_status);
        }

        private void BuildTranscript(Grid body)
        {
            _transcript = new TextBox
            {
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Style = S("DarkTextBox"),
            };
            _transcript.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Str_Dict_Title");
            _transcript.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control || !_printBtn.IsEnabled) return;
                PrintText();
                e.Handled = true;
            };
            // Overridden on the INSTANCE, not in DarkTextBox: that style is shared by every text
            // field in the app and an input edge is right for those. Here the transcript reads as
            // the second half of a pair with the waveform above it, so it takes the same pane edge
            // rather than standing out as a form field on a card.
            _transcript.SetResourceReference(Control.BorderBrushProperty, "PaneBorderBrush");
            // The grain goes UNDER the text, not over it: a layer on top of a TextBox would tint
            // the glyphs and the caret. Painting the box's own face transparent lets the textured
            // pane behind show through, so the surface is grained while the text stays clean.
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            if (Application.Current.TryFindResource("ControlCornerRadius") is CornerRadius tr)
                face.CornerRadius = tr;
            _transcript.Background = Brushes.Transparent;
            face.Child = Grained(null, face.CornerRadius);

            var stack = new Grid();
            stack.Children.Add(face);
            stack.Children.Add(_transcript);
            var host = Sunken(stack, new Thickness(0));
            Grid.SetRow(host, 3);
            body.Children.Add(host);
        }

        /// <summary>
        /// Puts a film-grain layer over a pane's own face.
        ///
        /// The window-level grain layer sits UNDER the content, so any pane that paints its own
        /// PaneBrush face covers it and comes out flat. That is why the waveform and the transcript
        /// were the only two untextured surfaces in the pad. Resource references rather than baked
        /// values, for the same reason the window layer uses them: a pad built under a grainy theme
        /// kept its texture after a live switch to 98SE, whose GrainOpacity is 0.
        /// </summary>
        private static UIElement Grained(UIElement? content, CornerRadius radius)
        {
            var g = new Grid();
            if (content != null) g.Children.Add(content);
            var grain = new Border { IsHitTestVisible = false, CornerRadius = radius };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
            g.Children.Add(grain);
            return g;
        }

        /// <summary>
        /// Wraps a pane in the crossed SUNKEN bevel, so it reads as recessed into the window face
        /// the way a Win98 client area does. Both brushes are transparent on every theme that does
        /// not ask for them, so this adds nothing anywhere else.
        ///
        /// The bevels are SIBLINGS of the pane inside a Grid, never children of it. A bevel nested
        /// inside a bordered element draws inside that element's own border and comes up short at
        /// every corner - the defect the Killculator readout had. The pane's margin moves to the
        /// host for the same reason: the bevel has to land ON the pane's edge, not outside it.
        /// </summary>
        // The waveform and transcript panes' shadow siblings, re-derived on live theme switches
        // by EnsureCardChrome - both panes need it (2026-08-08).
        private readonly List<Border> _paneShadows = [];

        /// <summary>The family pane shadow, or null on a 0-opacity (flat) theme - never an
        /// invisible effect, which still costs an offscreen surface.</summary>
        private static DropShadowEffect? PaneShadowOrNull()
        {
            double so = Application.Current.TryFindResource("PaneShadowOpacity") is double v ? v : 0.60;
            return so > 0
                ? new DropShadowEffect
                  { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = so,
                    RenderingBias = RenderingBias.Quality }
                : null;
        }

        private Grid Sunken(FrameworkElement pane, Thickness margin)
        {
            var host = new Grid { Margin = margin };
            // The elevation shadow rides a CHILDLESS sibling behind the pane, never the pane
            // itself: an Effect rasterises everything inside it and text loses ClearType (the
            // family rule). Both pads' inner panes cast the same shadow the main window's
            // content panes do.
            var shadow = new Border { IsHitTestVisible = false, Effect = PaneShadowOrNull() };
            shadow.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            shadow.SetResourceReference(Border.CornerRadiusProperty, "ControlCornerRadius");
            _paneShadows.Add(shadow);
            host.Children.Add(shadow);
            host.Children.Add(pane);
            var dark = new Border { IsHitTestVisible = false };
            dark.SetResourceReference(Border.BorderBrushProperty, "PaneBevelDarkBrush");
            dark.SetResourceReference(Border.BorderThicknessProperty, "BevelLightThickness");
            var light = new Border { IsHitTestVisible = false };
            light.SetResourceReference(Border.BorderBrushProperty, "PaneBevelLightBrush");
            light.SetResourceReference(Border.BorderThicknessProperty, "BevelDarkThickness");
            host.Children.Add(dark);
            host.Children.Add(light);
            return host;
        }

        private void BuildButtons(Grid body)
        {
            // Left-aligned, primary first, the same as the Record row above, so the corner stays
            // clear for the resize grip.
            var row = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
                                       Margin = new Thickness(0, 12, 0, 0) };

            _printBtn = new Button { Content = L("Str_Dict_Print", "Print to note"), MinWidth = 120, Height = 30,
                                     IsDefault = true, Style = S("PrimaryButton") };
            SetButtonFace(_printBtn, 0xED0E,L("Str_Dict_Print", "Print to note"));
            _printBtn.Click += (_, _) => PrintText();
            row.Children.Add(_printBtn);

            _embedBtn = new Button { Content = L("Str_Dict_Embed", "Embed recording"), MinWidth = 130, Height = 30,
                                     Margin = new Thickness(8, 0, 0, 0), IsEnabled = false, Style = S("SurfaceButton") };
            SetButtonFace(_embedBtn, 0xE723, L("Str_Dict_Embed", "Embed recording"));
            _embedBtn.Click += (_, _) => Embed();
            row.Children.Add(_embedBtn);

            Grid.SetRow(row, 4);
            body.Children.Add(row);
        }

        // ---- Actions ----

        /// <summary>Lock now (Shell/LockNow.cs): the microphone is never live behind a locked
        /// screen. The take is kept, as if Stop had been pressed, but not transcribed: that can
        /// open the speech model chooser, and a lock must not wait on a dialog.</summary>
        internal void StopForLock()
        {
            if (DictationRecorder.IsRecording) ToggleRecord(transcribe: false);
        }

        /// <summary>The password of its database changed, which gives it a new id, so a recording
        /// open for editing still writes back to it.</summary>
        internal void RebindDatabase(string database)
        {
            if (_editDatabase != null) _editDatabase = database;
        }

        private void ToggleRecord(bool transcribe = true)
        {
            if (_transcribing || _closeFaded) return;
            if (DictationRecorder.IsRecording)
            {
                _durationMs = (int)DictationRecorder.ElapsedMs;
                _wav = DictationRecorder.Stop();
                _tick.Stop();
                SetButtonFace(_recordBtn, 0xE720, L("Str_Dict_Record", "Record"));
                _elapsed.Text = Format(_durationMs);
                SyncPlayButton();

                if (_wav == null)
                {
                    _playBtn.IsEnabled = false;
                    _wave.Clear();
                    _status.Text = DictationRecorder.LastError
                        ?? L("Str_Dict_Empty", "Nothing was captured. Check that a microphone is connected.");
                    return;
                }
                _isTakeLoose = true;
                // Swap the scrolling tail for the whole take, so what is left on screen is the
                // shape of the thing about to be embedded.
                _wave.Window = 0;
                _wave.SetPeaks(PadPeaks(_wav));
                _playBtn.IsEnabled = true;
                _embedBtn.IsEnabled = true;
                _transcribeBtn.IsEnabled = true;

                // Transcribe straight away rather than waiting to be asked. Stopping a dictation
                // take always means "now turn that into text" - the button stays as a way to run it
                // again, but it is no longer a step you have to remember. With nothing to recognize
                // the words, only the first take brings up the offer of a speech model.
                if (transcribe && (CanRecognize || !_modelOffered)) Transcribe();
                else _status.Text = L("Str_Dict_Recorded", "Recorded. Transcribe it, embed it, or both.");
                return;
            }

            // Starting a new take discards the previous one - two recordings in one window would
            // leave the embed button ambiguous about which it means.
            if (!MayLetGo(textStays: true)) return;
            KeepWords();
            TakeIsNew();
            _wav = null;
            // The old take's playback, undo step and slice marks go with it: left running, the
            // speaker feeds the old audio into the new recording, and the leftovers would act on
            // audio they were never made for.
            StopPlayback();
            // A chip playing in the note would be recorded too, so a new take silences it as well.
            // The chip's own timer sees the player close and puts its glyph back at rest.
            DictationPlayer.Stop();
            _undo = null;
            _wave.ClearCuts();
            _playBtn.IsEnabled = _embedBtn.IsEnabled = _transcribeBtn.IsEnabled = false;

            if (!DictationRecorder.Start())
            {
                _status.Text = DictationRecorder.LastError
                    ?? L("Str_Dict_NoMic", "Could not open the microphone.");
                return;
            }
            // A new take is a NEW recording, whatever the pad was opened for. Without this, starting
            // a fresh recording after having opened one to edit left Embed still pointed at the old
            // ordinal, so it overwrote that instead of adding.
            _editHash = null;
            _editNoteId = -1;
            _editDatabase = null;
            _takeNoteId = _openNote?.Invoke() ?? -1;
            SetButtonFace(_embedBtn, 0xE723, L("Str_Dict_Embed", "Embed recording"));

            _wave.Clear();
            SetButtonFace(_recordBtn, 0xE71A, L("Str_Dict_Stop", "Stop"));
            _status.Text = L("Str_Dict_Recording", "Recording...");
            _elapsed.Text = "0:00";
            _playBtn.IsEnabled = true;
            SyncPlayButton();
            _tick.Start();
        }

        /// <summary>
        /// Loads an already-embedded recording for editing. The caller has decoded it to PCM, so
        /// slicing works on it exactly as on a fresh take; re-embedding overwrites the original
        /// rather than adding a second copy (Editor.Dictation.cs).
        /// </summary>
        internal bool LoadForEdit(byte[] wav, string hash, long noteId, string? database)
        {
            if (DictationRecorder.IsRecording || _transcribing || _closeFaded || !MayLetGo()) return false;

            // The recording being edited lives HERE, not in MainWindow. Held there it outlived the
            // edit - close the pad, record something new, press Embed, and the fresh take silently
            // overwrote the recording that had been opened for editing hours earlier instead of
            // being added. The window knows when that context ends; the host does not.
            KeepWords();
            _editHash = hash;
            _editNoteId = noteId;
            _editDatabase = database;
            _wav = _embeddedWav = wav;
            _durationMs = WavEdit.DurationMs(wav);
            _undo = null;                 // the edit history belongs to the previous take
            _wave.Window = 0;             // whole take, not the scrolling tail
            _wave.ClearCuts();
            _wave.SetPeaks(PadPeaks(wav));
            _wave.Progress = -1;
            _elapsed.Text = Format(_durationMs);
            _transcript.Text = "";        // words from the last take, not this recording
            TakeIsNew();
            _isOldTextLoose = false;
            Shrink();

            _playBtn.IsEnabled = _embedBtn.IsEnabled = _transcribeBtn.IsEnabled = true;
            SetButtonFace(_embedBtn, 0xE74E, L("Str_Dict_SaveChanges", "Save changes"));
            _status.Text = L("Str_Dict_Editing", "Editing an embedded recording. Slice it, then save your changes.");
            Activate();
            return true;
        }

        /// <summary>
        /// Envelope for the pad's waveform, at a bucket count taken from how wide the waveform
        /// actually is. EnvelopeOf's default of 96 was sized for the chip; on the landscape pad it
        /// filled about half the width and the rest read as a rendering fault. Asking for one bucket
        /// per two pixels also means resizing the window sharpens the waveform rather than
        /// stretching it.
        /// </summary>
        private float[] PadPeaks(byte[] wav)
        {
            int buckets = _wave.ActualWidth > 0 ? (int)(_wave.ActualWidth / 2) : 240;
            return DictationRecorder.EnvelopeOf(wav, Math.Max(96, Math.Min(1200, buckets)));
        }

        // ---- waveform editing ----

        /// <summary>Where the editing menu was opened, as a 0..1 position. Captured on the click
        /// because by the time an item is chosen the mouse is over the menu.</summary>
        private double _menuFraction;

        /// <summary>The last copied segment, as a standalone WAV. Kept in the window rather than on
        /// the system clipboard: this is audio being spliced within one recording, and putting it on
        /// the clipboard would trample whatever the user was copying elsewhere.</summary>
        private byte[]? _clip;

        /// <summary>One undo level, taken before every destructive edit.</summary>
        private byte[]? _undo;
        private Run? _run;   // the transcription that is on its way
        private bool _transcribing => _run != null;
        internal bool IsTranscribing => _transcribing;
        private bool CanEditWave => _wav != null && !DictationRecorder.IsRecording && !_transcribing;

        private void WaveAction(string action)
        {
            if (_wav == null || !CanEditWave) return;
            _menuFraction = Math.Max(0, _wave.Progress);
            _wave.SelectedSegment = _wave.SegmentAt(_menuFraction);
            var (from, to) = _wave.SegmentBounds(_wave.SelectedSegment);
            switch (action)
            {
                case "slice": _wave.AddCut(_menuFraction); _wave.SelectedSegment = -1; break;
                case "copy": _clip = WavEdit.Extract(_wav, MsAt(from), MsAt(to)); break;
                case "delete": if (_wave.Cuts.Count > 0) ApplyEdit(WavEdit.Remove(_wav, MsAt(from), MsAt(to)), from); break;
                case "paste": if (_clip != null) ApplyEdit(WavEdit.Insert(_wav, MsAt(_menuFraction), _clip), _menuFraction); break;
                case "clear": _wave.ClearCuts(); break;
                case "undo": if (_undo != null) { _wav = _undo; _undo = null; RefreshAfterEdit(0); } break;
                case "back": SeekTo(Math.Max(0, _menuFraction - 0.05)); break;
                case "forward": SeekTo(Math.Min(1, _menuFraction + 0.05)); break;
            }
        }

        private void ShowWaveMenu(bool keyboard)
        {
            var menu = BuildWaveCard();
            _wave.ContextMenu = menu;
            CardBuilder.Open(menu, _wave, keyboard, new Rect(_menuFraction * _wave.ActualWidth, _wave.ActualHeight / 2, 0, 0));
        }

        /// <summary>
        /// The waveform's editing card, on the family card rules (Shell/NoteCards.cs): two full rows of
        /// tiles, Slice, Copy and Paste over Undo, Clear slices and Delete segment, the destructive one
        /// last. A tile that does not apply right now (nothing to paste or undo, no slices yet) stays
        /// in its place, dimmed. Each tile keeps the Alt shortcut WaveKey binds for it and acts on the
        /// segment and position captured when the card opened.
        /// </summary>
        internal ContextMenu BuildWaveCard()
        {
            var menu = KillerNotes.Shell.NoteCards.Menu();
            menu.Items.Add(KillerNotes.Shell.NoteCards.Header(menu, L("Str_Dict_Chip", "Recording")));

            var (from, to) = _wave.SegmentBounds(_wave.SelectedSegment);
            bool wholeThing = _wave.Cuts.Count == 0;
            bool canEdit = CanEditWave;
            Action Guard(Action run) => () => { if (CanEditWave) run(); };
            CardTile Tile(string id, string glyph, string caption, string tip, string keys, Action run, bool enabled) =>
                new(glyph, caption, keys, Guard(run), false, enabled) { Id = id, Hint = CardBuilder.Tip(tip, keys) };

            // Deleting the only segment would delete the recording, which is what Record does over.
            menu.Items.Add(KillerNotes.Shell.NoteCards.Grid(menu, new[]
            {
                Tile("slice", "\uE8C6", L("Str_Dict_Slice", "Slice here"), L("Str_Dict_Slice", "Slice here"), "Alt+S", () =>
                {
                    _wave.AddCut(_menuFraction);
                    _wave.SelectedSegment = -1;
                }, canEdit),
                Tile("copy", "\uE8C8", L("Str_Ctx_Copy", "Copy"), L("Str_Dict_CopySeg", "Copy segment"), "Alt+C",
                    () => _clip = WavEdit.Extract(_wav!, MsAt(from), MsAt(to)), canEdit),
                Tile("paste", "\uE77F", L("Str_Ctx_Paste", "Paste"), L("Str_Dict_PasteSeg", "Paste segment here"), "Alt+V",
                    () => { if (_clip != null) ApplyEdit(WavEdit.Insert(_wav!, MsAt(_menuFraction), _clip), _menuFraction); }, canEdit && _clip != null),
                Tile("undo", "\uE7A7", L("Str_Kb_Undo", "Undo"), L("Str_Dict_UndoEdit", "Undo edit"), "Alt+Z", () =>
                {
                    if (_undo == null) return;
                    _wav = _undo; _undo = null;
                    RefreshAfterEdit(0);
                }, canEdit && _undo != null),
                Tile("clearcuts", "\uE75C", L("Str_Dict_ClearCuts", "Clear slices"), L("Str_Dict_ClearCuts", "Clear slices"), "Alt+L",
                    () => _wave.ClearCuts(), canEdit && !wholeThing),
                Tile("deleteseg", "\uE74D", L("Str_Dict_DeleteSeg", "Delete segment"), L("Str_Dict_DeleteSeg", "Delete segment"), "Alt+D",
                    () => ApplyEdit(WavEdit.Remove(_wav!, MsAt(from), MsAt(to)), from), canEdit && !wholeThing),
            }));
            return menu;
        }

        /// <summary>A 0..1 position as milliseconds into the current recording.</summary>
        private int MsAt(double fraction) => (int)(fraction * _durationMs);

        /// <summary>Commits an edit, keeping one undo level. A null result means the edit would have
        /// left nothing behind, and is ignored rather than emptying the pad.</summary>
        private void ApplyEdit(byte[]? result, double keepAt)
        {
            if (result == null || _wav == null) return;
            _undo = _wav;
            _wav = result;
            RefreshAfterEdit(keepAt);
        }

        private void RefreshAfterEdit(double keepAt)
        {
            if (_wav == null) return;
            StopPlayback();
            _durationMs = WavEdit.DurationMs(_wav);
            _wave.Window = 0;
            _wave.SetPeaks(PadPeaks(_wav));
            // Cuts are fractions of a recording whose length just changed, so they no longer point
            // at the audio they were placed against. Clearing is honest; rescaling would silently
            // move every mark to somewhere the user did not put it.
            _wave.ClearCuts();
            // Embed or Save switched this off for the take as it was; an edit makes it a different
            // take that has not been saved.
            _embedBtn.IsEnabled = true;
            _elapsed.Text = Format(_durationMs);
            _status.Text = L("Str_Dict_Edited", "Edited. Play it back, or transcribe it again.");
            _wave.Progress = keepAt > 0 ? Math.Min(1, keepAt) : -1;
        }

        /// <summary>Drives the playhead and the Play/Pause caption. Separate from the recording
        /// timer, which is measuring something else entirely.</summary>
        private DispatcherTimer? _playTick;

        /// <summary>Whether the speech-model offer has already been made this session. Asked once,
        /// not once per take.</summary>
        private bool _modelOffered;

        /// <summary>True when something here can turn speech into text. Without it the Transcribe button still
        /// works: it offers the download of a speech model.</summary>
        private bool CanRecognize => _recognize != null || RecognizerInstalled();

        /// <summary>What this machine has, which a test can stand in for.</summary>
        internal static Func<bool> RecognizerInstalled { get; set; } = DictationRecorder.RecognizerAvailable;

        private static string NoEngineText => L("Str_Dict_NoEngine", "Transcription needs a speech model. After recording, choose Transcribe to download one. Recording and embedding work without it.");

        /// <summary>The embedded recording being edited (its payload hash), or null for a new take.
        /// Decides whether Embed replaces or adds. Reset whenever recording starts, because a new
        /// take is a new recording however the pad was opened.</summary>
        private string? _editHash;
        private long _editNoteId = -1;
        private string? _editDatabase;

        /// <summary>The note that was open when the take began. Closing puts it there, whichever is open by then.</summary>
        private long _takeNoteId = -1;
        private readonly Func<long>? _openNote;

        /// <summary>The take as the recording in the note has it. After a cut _wav is another one until it is saved.</summary>
        private byte[]? _embeddedWav;
        private readonly TakeWords _words = new();
        private readonly Action<EmbeddedRecording, string>? _keepWords;

        /// <summary>Hands what the recording in the note says to the host, for the exports. Called whenever the words
        /// or the recording are new, and before the pad lets go of them, because they can be corrected until then.</summary>
        private void KeepWords()
        {
            if (_keepWords == null || _editHash == null || !ReferenceEquals(_wav, _embeddedWav)) return;
            if (_words.Of(_wav, _transcript.Text ?? "") is { } words) _keepWords(new(_editHash, _editNoteId, _editDatabase), words);
        }

        /// <summary>Play / Pause / Resume, on the one button. Which of the three it is comes from
        /// the player's own state rather than a flag kept here, so the caption cannot drift out of
        /// step with what is actually coming out of the speaker.</summary>
        private void Play()
        {
            if (DictationRecorder.IsRecording) { TogglePauseRecording(); return; }
            if (_wav == null) return;

            // Only the pad's own take: a chip playing in the note shares the player, and pressing
            // Play here means play this take, not pause that one.
            if (DictationPlayer.IsOpenFor(this) && !DictationPlayer.IsFinished)
            {
                if (DictationPlayer.IsPaused) DictationPlayer.Resume();
                else DictationPlayer.Pause();
                SyncPlayButton();
                return;
            }

            if (!DictationPlayer.Play(_wav, 0, this))
            {
                _status.Text = DictationPlayer.LastError ?? L("Str_Dict_Failed", "Playback failed.");
                return;
            }
            StartPlayTick();
        }

        private void StartPlayTick()
        {
            SyncPlayButton();
            _playTick ??= new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50),
            };
            if (_playTick.Tag == null)   // wire the handler once, not once per play
            {
                _playTick.Tag = "wired";
                _playTick.Tick += (_, _) =>
                {
                    // A chip in the note took the player over: put the pad back at rest.
                    if (!DictationPlayer.IsOpenFor(this) || DictationPlayer.IsFinished) { StopPlayback(); return; }
                    int total = DictationPlayer.DurationMs;
                    if (total <= 0) return;
                    _wave.Progress = Math.Min(1, DictationPlayer.PositionMs / (double)total);
                    _elapsed.Text = Format(DictationPlayer.PositionMs);
                };
            }
            _playTick.Start();
        }

        private void StopPlayback()
        {
            _playTick?.Stop();
            DictationPlayer.StopFor(this);
            _wave.Progress = -1;
            if (_wav != null) _elapsed.Text = Format(_durationMs);
            SyncPlayButton();
        }

        /// <summary>While recording, the Play button pauses and resumes the take: the microphone
        /// stays open, nothing is captured while paused, and Stop still ends the take as usual.
        /// Playback has nothing to do during a recording, so the button is free.</summary>
        private void TogglePauseRecording()
        {
            if (DictationRecorder.IsPaused)
            {
                DictationRecorder.Resume();
                _status.Text = L("Str_Dict_Recording", "Recording...");
            }
            else
            {
                DictationRecorder.Pause();
                _status.Text = L("Str_Dict_Paused", "Paused. Press Resume to carry on, or Stop to finish.");
            }
            SyncPlayButton();
        }

        private void SyncPlayButton()
        {
            if (DictationRecorder.IsRecording)
            {
                SetButtonFace(_playBtn, DictationRecorder.IsPaused ? 0xE768 : 0xE769,
                    DictationRecorder.IsPaused ? L("Str_Dict_Resume", "Resume") : L("Str_Dict_Pause", "Pause"));
                return;
            }
            bool playing = DictationPlayer.IsOpenFor(this) && !DictationPlayer.IsPaused && !DictationPlayer.IsFinished;
            SetButtonFace(_playBtn, playing ? 0xE769 : 0xE768,
                playing ? L("Str_Dict_Pause", "Pause") : L("Str_Dict_Play", "Play"));
        }

        /// <summary>Click or drag anywhere on the waveform to move the playhead. The waveform is the
        /// scrubber - a separate slider under it would say the same thing twice.</summary>
        private void SeekTo(double fraction)
        {
            if (_wav == null) return;

            // Seeking something that has finished, or was never started, begins playback there
            // rather than doing nothing - which is what clicking into a waveform implies.
            if (!DictationPlayer.IsOpenFor(this) || DictationPlayer.IsFinished)
            {
                if (!DictationPlayer.Play(_wav, (int)(fraction * _durationMs), this)) return;
                StartPlayTick();
            }
            else DictationPlayer.Seek((int)(fraction * DictationPlayer.DurationMs));

            _wave.Progress = fraction;
            SyncPlayButton();
        }

        private DispatcherTimer? _scrubTick;
        private double _scrubAt;

        /// <summary>A seek restarts playback from the new spot - it reopens the audio device and
        /// copies the rest of the take - so a drag, which reports the mouse many times a second,
        /// only remembers where it is now and seeks there once per short interval.</summary>
        private void ScrubTo(double fraction)
        {
            _scrubAt = fraction;
            if (_scrubTick == null)
            {
                _scrubTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                _scrubTick.Tick += (_, _) => { _scrubTick.Stop(); SeekTo(_scrubAt); };
            }
            if (!_scrubTick.IsEnabled) _scrubTick.Start();
        }

        /// <summary>One transcription. What it still says after it was stopped isn't listened to.</summary>
        private sealed class Run
        {
            internal volatile bool IsStopped;
            internal string Heard = "";
            internal int Reached;          // how far into the take the words go, in milliseconds
            internal string Before = "", Added = "";   // what was in the box, and what was put behind it
            internal bool BoxWasEmpty;
        }

        // The one that was stopped last, with everything the box held then if nobody had changed it.
        private (byte[] Wav, string Before, string Box)? _stopped;

        /// <summary>The button is Stop while it works, and so is its key.</summary>
        private void Transcribe()
        {
            if (_transcribing) { StopTranscribing(); return; }
            if (_wav == null || DictationRecorder.IsRecording || _closeFaded) return;

            // One line per native saying whether it embedded, extracted and loaded. If the model
            // chooser does not appear, this says which of the three failed.
#if NET48
            Services.AudioNativeBootstrap.Trace();
#endif

            // Offer the better engine BEFORE spending time on the worse one. This fires once: after
            // a model is installed, or after the user declines, _modelOffered keeps the pad from
            // nagging on every take.
            // With nothing else to transcribe with, it is offered every time the button is pressed.
            if (_recognize == null && (!_modelOffered || !CanRecognize) && DictationRecorder.CanOfferBetterRecognition())
            {
                _modelOffered = true;
                var dlg = new WhisperModelDialog(this);
                dlg.ShowDialog();
                // We carry straight on and transcribe, since a user who just waited for a download
                // should not have to ask twice. Declining means SAPI where the machine has it.
                if (!CanRecognize) { _status.Text = NoEngineText; return; }
            }

            byte[] wav = _wav;
            // It starts over, so the words of one that was stopped would be there twice. Corrected ones stay.
            if (_stopped is { } last && ReferenceEquals(last.Wav, wav) && _transcript.Text == last.Box) _transcript.Text = last.Before;
            _stopped = null;
            string before = _transcript.Text ?? "";
            var run = _run = new Run { Before = before, BoxWasEmpty = string.IsNullOrWhiteSpace(before) };
            ShowWork(0);
            SyncTranscribeButton();

            // Off the UI thread: a minute of audio takes seconds to recognize and would otherwise
            // freeze the window mid-click.
            System.Threading.Tasks.Task.Run(() =>
            {
                int shown = 0;
                var heard = (_recognize ?? DictationRecorder.Transcribe)(wav, (words, to) => Post(() => Say(run, wav, words, to)), percent =>
                {
                    if (percent > shown) { shown = percent; Post(() => ShowWork(percent)); }
                    return !run.IsStopped;
                });
                string? err = DictationRecorder.LastError;
                Post(() => Finish(run, wav, heard, err));
            });

            void Post(Action action)
            {
                if (run.IsStopped || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(() => { if (_run == run && !_closeFaded && ReferenceEquals(wav, _wav)) action(); }));
            }
        }

        private void ShowWork(int percent) => _status.Text = L("Str_Dict_Working", "Transcribing...") + " " + percent + "%";

        // The next words. They go to the end, because what is in the box may be corrected meanwhile, and what was there
        // before is not thrown away.
        private void Say(Run run, byte[] wav, string words, int to)
        {
            string text = run.Heard.Length > 0 || run.BoxWasEmpty || string.IsNullOrWhiteSpace(_transcript.Text) ? words : " " + words;
            run.Heard += words;
            run.Added += text;
            run.Reached = to;
            _isTextLoose |= _isTakeLoose;
            _words.Heard(wav, run.Heard, run.BoxWasEmpty, StoppedLine(run));
#if NET48
            _transcript.AppendText(text);
            if (!_transcript.IsKeyboardFocusWithin) _transcript.ScrollToEnd();
#else
            var (from, end) = (_transcript.SelectionStart, _transcript.SelectionEnd);
            _transcript.Text += text;
            if (_transcript.IsKeyboardFocusWithin) (_transcript.SelectionStart, _transcript.SelectionEnd) = (from, end);
            else _transcript.CaretIndex = _transcript.Text!.Length;   // which it scrolls to
#endif
            Grow();
        }

        private string StoppedLine(Run run) =>
            string.Format(L("Str_Dict_CutAt", "Stopped at {0} of {1}"), Format(run.Reached), Format(_durationMs));

        private void Finish(Run run, byte[] wav, Heard? heard, string? error)
        {
            _run = null;
            SyncTranscribeButton();
            if (heard != null && run.Heard.Length > 0)
            {
                _words.Heard(wav, run.Heard, run.BoxWasEmpty);   // all of it
                _isAllHeard = true;
            }
            KeepWords();
            _status.Text = heard == null ? error ?? L("Str_Dict_Failed", "Transcription failed.")
                : run.Heard.Length == 0 ? L("Str_Dict_NoSpeech", "No speech was recognized in that recording.")
                : L("Str_Dict_Done", "Transcribed. Edit it here, then print to the note.");
        }

        /// <summary>Stops at once, whatever the engine is still busy with. The words so far stay.</summary>
        private void StopTranscribing()
        {
            if (_run is not { } run) return;
            run.IsStopped = true;
            _run = null;
            if (_wav != null) _stopped = (_wav, run.Before, run.Before + run.Added);
            SyncTranscribeButton();
            KeepWords();
            _status.Text = run.Heard.Length == 0 ? L("Str_Dict_Recorded", "Recorded. Transcribe it, embed it, or both.")
                : string.Format(L("Str_Dict_Stopped", "Stopped at {0} of {1}. The words up to there are kept."), Format(run.Reached), Format(_durationMs));
        }

        private void SyncTranscribeButton()
        {
            _recordBtn.IsEnabled = _printBtn.IsEnabled = !_transcribing;
            if (_transcribing) SetButtonFace(_transcribeBtn, 0xE71A, L("Str_Dict_StopWords", "Stop transcribing"));
            else SetButtonFace(_transcribeBtn, 0xE8D2, L("Str_Dict_Transcribe", "Transcribe"));
        }

        /// <summary>The pad or the app is closing. A long recording that is still being transcribed goes into the note
        /// first, with the words so far. False when the note doesn't take it: then the pad stays and says why.</summary>
        internal bool KeepUnfinished()
        {
            if (!_transcribing) return true;
            // One that is in a note already stays as it is there. What was cut goes in with Save changes alone.
            if (_embedBtn.IsEnabled && _editHash == null && !Embed(_takeNoteId)) return false;
            StopTranscribing();
            return true;
        }

        private void PrintText()
        {
            string text = (_transcript.Text ?? "").Trim();
            if (text.Length == 0) { _status.Text = L("Str_Dict_NoText", "There is no text to print."); return; }
            try { _printText(text); }
            catch (InvalidOperationException ex) { _status.Text = ex.Message; return; }   // the note doesn't take it
            TextIsInNote();
            KeepWords();
            _status.Text = L("Str_Dict_Printed", "Printed to the note.");
        }

        /// <summary>True when the recording is in the note now.</summary>
        /// <param name="into">The note a new take goes into, or -1 for the open one.</param>
        private bool Embed(long into = -1)
        {
            if (_wav == null) return false;
            try
            {
                if (_embedAudio(_wav, _durationMs, _editHash, _editHash == null ? into : _editNoteId, _editDatabase) is not { } chip)
                {
                    _status.Text = L("Str_Dict_EmbedFailed", "The recording could not be saved to this note.");
                    return false;
                }
                // The chip now in the note is the one the next Embed or Save replaces, whether this
                // press added it or replaced the one opened for editing (whose hash has just changed).
                _editHash = chip.Hash;
                _editNoteId = chip.NoteId;
                _editDatabase = chip.Database;
                _embeddedWav = _wav;
                TakeIsInNote();
                KeepWords();
                _status.Text = L("Str_Dict_Embedded", "Recording embedded in the note.");
                // Disabled after a successful embed: the take stays loaded so it can still be
                // played or transcribed, and pressing Embed a second time would put a DUPLICATE
                // chip in the note. Recording again, or loading one to edit, re-enables it.
                _embedBtn.IsEnabled = false;
                return true;
            }
            catch (Exception ex) { _status.Text = ex.Message; return false; }
        }
    }
}
