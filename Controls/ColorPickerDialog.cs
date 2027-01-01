using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using KillerFamily.Accessibility;

namespace KillerNotes.Controls
{
    /// <summary>
    /// KillerUI kit. A small themed RGB color picker ported from KillerPDF: saturation/value
    /// square + hue strip, RGB and HTML-hex inputs, a desktop-wide crosshair eyedropper, and
    /// a row of 9 user swatches persisted app-wide ("UserSwatches" setting). Replace overwrites
    /// one slot with the current color; Reset restores defaults. Opaque RGB only. Used by the
    /// text/highlight "More..." buttons and the per-note title color. The layout and the
    /// ColorNotes caption follow KillerPDF 1.9.7's ColorPDF picker.
    /// </summary>
    internal sealed class ColorPickerDialog : Window
    {
        // Cancel the first close, fade out, then close for real (Anim.FadeOutAndClose).
        private bool _closeFaded;

        public new bool? ShowDialog() { KillerFamily.Windowing.DialogScale.Apply(this); return base.ShowDialog(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        public Color SelectedColor { get; private set; }

        /// <summary>True when OK confirmed the pick. Callers read THIS, never ShowDialog's
        /// return: the fade in OnClosing cancels the first close, and WPF nulls DialogResult
        /// whenever a close is canceled (Anim.cs header), so ShowDialog returns null and a
        /// `== true` check silently discards the pick - which is exactly how the tag color
        /// picker came to change nothing. Same shape as ConfirmDialog/PasswordDialog's
        /// Confirmed.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>Fires on every color change (SV/hue drag, RGB/hex, eyedropper, swatch)
        /// so a caller can preview the color live. Not fired for the initial value set in
        /// the constructor (no subscriber is attached yet at that point).</summary>
        public event Action<Color>? ColorChanged;
        private double _h, _s = 1, _v = 1;     // HSV state (h 0..360, s/v 0..1)
        private bool _updating;                // guards the field<->thumb<->preview sync from feedback loops
        private Border _svArea = null!;
        private Canvas _svThumb = null!;
        private FrameworkElement _hueThumb = null!;
        private const double HueThumbH = 12;
        private Rectangle _svHue = null!;
        private TextBox _rBox = null!, _gBox = null!, _bBox = null!, _hexBox = null!;
        private Border _newSwatch = null!;
        private System.Windows.Controls.Primitives.UniformGrid _savedRow = null!;
        private ToggleButton _replaceBtn = null!;
        private bool _replaceArmed;            // when on, the next swatch click is overwritten, not selected

        // SvW is only the fallback before layout; the square takes whatever width the strip leaves.
        private const int SvW = 220, SvH = 170, HueW = 18;
        private Grid _svGrid = null!;
        private const int SwatchCols = 9, SwatchMax = 9;   // one clean row of 9 fixed slots
        // KillerPDF's values block: 24px fields with a 6px gap, a 44px preview and eyedropper row.
        private const double FieldHeight = 24, InputGap = 6, SwatchRowHeight = 44, SwatchGap = 6;
        private const string SavedKey = "UserSwatches";

        /// <summary>The caption's play on the name, as KillerPDF's picker reads ColorPDF.</summary>
        internal const string ColorNotesTitle = "ColorNotes";
        // Assembly-qualified so it resolves from a test host too, where the entry assembly differs.
        private static readonly Uri ColorIconUri = new("pack://application:,,,/KillerNotes;component/Resources/color-icon.ico");

        // First-run / Reset palette: the flyout's fixed swatches plus useful extras, white last.
        private static readonly Color[] DefaultSwatches =
        [
            (Color)ColorConverter.ConvertFromString("#DD504B"),
            (Color)ColorConverter.ConvertFromString("#E8962C"),
            (Color)ColorConverter.ConvertFromString("#E8D44B"),
            (Color)ColorConverter.ConvertFromString("#1EA54C"),
            (Color)ColorConverter.ConvertFromString("#50AEE8"),
            (Color)ColorConverter.ConvertFromString("#9A6AE8"),
            (Color)ColorConverter.ConvertFromString("#E85CA8"),
            (Color)ColorConverter.ConvertFromString("#9A9A9A"),
            Colors.White,
        ];

        /// <summary>Returns Brush, NOT SolidColorBrush. Several palettes define BackgroundBrush and
        /// TitleBarBrush as a LinearGradientBrush, and the hard cast threw InvalidCastException the
        /// moment this dialog opened on one of them. Nothing here needs the concrete type - every
        /// caller assigns it to a Background/BorderBrush/Foreground, all of which take Brush.</summary>
        // Not Resources[key]: on Linux that leaves out the merged dictionaries, where the theme lives.
        private static Brush? R(string key) => Application.Current.TryFindResource(key) as Brush;
        private static string L(string key, string fallback) =>
            Application.Current.TryFindResource(key) as string ?? fallback;

        public ColorPickerDialog(Window? owner, Color initial)
        {
            Title = ColorNotesTitle;
            System.Windows.Automation.AutomationProperties.SetAutomationId(this, "ColorPickerDialog");
            // The caption is a joke wordmark, so a screen reader still hears what the window is for.
            System.Windows.Automation.AutomationProperties.SetName(this, L("Str_Dlg_PickColor", "Pick a color"));
            Width = 300;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Owner = owner;
            WindowStartupLocation = owner != null
                ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SelectedColor = initial;
            (_h, _s, _v) = RgbToHsv(initial);
            BuildUi();
            SyncFromHsv();
            PreviewKeyDown += ColorShortcut_KeyDown;
            // No window-level Escape/Enter handler. The Cancel button is IsCancel and the OK button
            // IsDefault (see BuildUi), so WPF already routes both keys for us. The handler that used
            // to live here duplicated that: Escape ran DialogResult=false AND Close(), and assigning
            // DialogResult is itself a close request - so the first close was canceled by the fade in
            // OnClosing and the second arrived with _closeFaded already true and closed instantly.
            // Escape therefore skipped the fade that the X and Cancel both play. Same shape as the
            // duplicate Cancel_Click that was removed for the same reason.
        }

        // ---- UI ----

        /// <summary>A themed corner radius, falling back to the value this dialog used to
        /// hardcode. Every radius in here was a literal, so a square-cornered palette got a
        /// dialog full of rounded chips inside a square card.</summary>
        private static CornerRadius Rad(string key, double fallback) =>
            Application.Current.TryFindResource(key) is CornerRadius c ? c : new CornerRadius(fallback);

        private void BuildUi()
        {
            // Corner radius and shadow follow the THEME, not hardcoded 6 / 0.55 - a square-cornered
            // palette was getting a rounded card, and a flat one still got a drop shadow.
            CornerRadius radius = Application.Current.TryFindResource("PanelCornerRadius") is CornerRadius cr
                ? cr : new CornerRadius(6);
            double shadowOp = Application.Current.TryFindResource("FlyoutShadowOpacity") is double so ? so : 0.55;

            var card = new PickerBorder
            {
                // BackgroundBrush, the window face - NOT SurfaceBrush. SurfaceBrush is the raised
                // material used for panes and bars (Sepulchre's brown), so this dialog was the one
                // card in the family wearing a pane color instead of the window color. About,
                // Confirm and the rest all use BackgroundBrush.
                Background = R("BackgroundBrush"),
                BorderBrush = R("WindowEdgeBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = radius,
                Margin = new Thickness(14),
                Effect = shadowOp <= 0 ? null : new DropShadowEffect
                { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = shadowOp }
            };
            // Top 4: the square sits as close under the caption band as KillerPDF's does (6px gap, -2).
            var panel = new StackPanel { Margin = new Thickness(18, 4, 18, 16) };
            // Film grain over the card, same treatment as ConfirmDialog.
            var root = new Grid();
            if (Application.Current.TryFindResource("GrainTileBrush") is Brush grain)
            {
                double grainOp = Application.Current.TryFindResource("GrainOpacity") is double go ? go : 0.12;
                root.Children.Add(new Border { Background = grain, Opacity = grainOp, CornerRadius = radius, IsHitTestVisible = false });
            }
            root.Children.Add(panel);
            card.Child = root;

            // Raised edge as SIBLINGS of the card, sharing its margin so they land on its outer
            // edge - the family pattern. Transparent and zero-thickness except on beveled themes.
            var shellGrid = new Grid();
            shellGrid.Children.Add(card);
            foreach (var (brushKey, thickKey) in new[]
                     { ("BevelLightBrush", "BevelLightThickness"), ("BevelDarkBrush", "BevelDarkThickness") })
            {
                var bevel = new Border { Margin = new Thickness(14), IsHitTestVisible = false };
                bevel.SetResourceReference(Border.BorderBrushProperty, brushKey);
                bevel.SetResourceReference(Border.BorderThicknessProperty, thickKey);
                shellGrid.Children.Add(bevel);
            }
            Content = shellGrid;
            Opacity = 0;
            Loaded += (_, _) => Anim.FadeIn(this);

            // A real caption BAND, not a heading floating inside the padding. The band is its own
            // row spanning the card, so it can carry TitleBarBrush - a gradient on the themes that
            // define one, identical to the card face on the themes that do not. Same treatment the
            // SketchPad and the file picker got.
            // BuiltTitlePadding (Services/AppTheme.cs) has nothing at the right but 98SE's 2: more floated the
            // close X off the corner (same fix as WhisperModelDialog, 2026-08-08).
            var titleBand = new Border { Cursor = DragCursors.Open };
            titleBand.SetResourceReference(Border.PaddingProperty, "BuiltTitlePadding");
            titleBand.SetResourceReference(Border.BackgroundProperty, "DialogTitleBarBrush");
            titleBand.SetResourceReference(FrameworkElement.HeightProperty, "DialogTitleBarHeight");
            titleBand.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                // DragMove blocks for the whole move, so the override brackets it rather than
                // being cleared from a button-up handler that never runs.
                DragCursors.BeginDrag();
                try { DragMove(); } catch { } finally { DragCursors.EndDrag(); }
            };
            // KillerPDF's ColorPDF caption, KillerNotes style: the color wheel and ColorNotes in one piece, plus the
            // family close X. 98SE has the icon and the name in letters.
            var caption = DialogChrome.Wordmark("", ColorNotesTitle, 5, ColorIconUri, KillerFamily.Controls.WordmarkArtColor.Own);
            var close = DialogChrome.CloseGlyph(L("Str_Btn_Cancel", "Cancel"), Close);
            DialogShortcuts.Describe(close, "Esc");
            var bandGrid = new Grid();
            bandGrid.Children.Add(caption);
            bandGrid.Children.Add(close);
            titleBand.Child = bandGrid;   // the card's grain shows through the transparent band

            // The band goes above the padded content, so it reaches the card's edges.
            var cardRows = new Grid();
            cardRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(titleBand, 0);
            cardRows.Children.Add(titleBand);
            // Detach from root BEFORE re-parenting: WPF throws if an element that already has a
            // parent is added to another panel.
            root.Children.Remove(panel);
            Grid.SetRow(panel, 1);
            cardRows.Children.Add(panel);
            root.Children.Add(cardRows);

            // SV square + hue strip
            // The strip docks right and the square fills the rest, so the strip always meets the
            // right margin whatever width the card leaves (KillerPDF's layout).
            var pickRow = new DockPanel { LastChildFill = true };
            _svHue = new Rectangle { Height = SvH };
            var svWhite = new Rectangle { Height = SvH, IsHitTestVisible = false,
                Fill = Ramp(Color.FromArgb(255, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), down: false) };
            var svBlack = new Rectangle { Height = SvH, IsHitTestVisible = false,
                Fill = Ramp(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(255, 0, 0, 0), down: true) };
            _svThumb = new Canvas { Height = SvH, IsHitTestVisible = false };
            var svDot = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Transparent,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 2, ShadowDepth = 0, Opacity = 0.8 } };
            _svThumb.Children.Add(svDot);
            _svGrid = new Grid { Height = SvH };
            var svGrid = _svGrid;
            svGrid.Children.Add(_svHue); svGrid.Children.Add(svWhite); svGrid.Children.Add(svBlack); svGrid.Children.Add(_svThumb);
            svGrid.SizeChanged += (_, _) => SyncFromHsv();
            // ClipToBounds off so the indicator dot shows fully when it sits at an edge/corner.
            _svArea = new Border { Height = SvH + 2, CornerRadius = Rad("SmallCornerRadius", 3), ClipToBounds = false,
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1), Child = svGrid, Cursor = Cursors.Cross };
            _svArea.MouseLeftButtonDown += (s, e) => { _svArea.CaptureMouse(); SvPick(e.GetPosition(svGrid)); };
            _svArea.MouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) SvPick(e.GetPosition(svGrid)); };
            _svArea.MouseLeftButtonUp += (s, e) => _svArea.ReleaseMouseCapture();
            _svArea.Focusable = true;
            _svArea.ToolTip = L("Str_Dlg_PickColor", "Pick a color") + " (Alt+S, arrows)";
            System.Windows.Automation.AutomationProperties.SetName(_svArea, L("Str_Dlg_PickerSquare", "Saturation and brightness"));
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(_svArea, "Alt+S");
            _svArea.KeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
                double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.01;
                if (e.Key == Key.Left) _s = Math.Max(0, _s - step);
                else if (e.Key == Key.Right) _s = Math.Min(1, _s + step);
                else if (e.Key == Key.Down) _v = Math.Max(0, _v - step);
                else if (e.Key == Key.Up) _v = Math.Min(1, _v + step);
                else return;
                SyncFromHsv(); e.Handled = true;
            };

            var hueRect = new Rectangle { Width = HueW, Height = SvH, Fill = HueStripBrush() };
            // KillerPDF's handle: the theme's slider thumb turned on its side, overhanging 3px each side.
            _hueThumb = SliderThumbHandle(HueW + 6, HueThumbH);
            var hueCanvas = new Canvas { Width = HueW, Height = SvH };
            Canvas.SetLeft(_hueThumb, -3);
            hueCanvas.Children.Add(_hueThumb);
            var hueGrid = new Grid();
            hueGrid.Children.Add(hueRect); hueGrid.Children.Add(hueCanvas);
            // The gap sits outside the border so the outline hugs the strip.
            var hueArea = new Border { Child = hueGrid, Cursor = Cursors.SizeNS, CornerRadius = Rad("SmallCornerRadius", 3),
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1), Margin = new Thickness(8, 0, 0, 0) };
            hueArea.MouseLeftButtonDown += (s, e) => { hueArea.CaptureMouse(); HuePick(e.GetPosition(hueRect)); };
            hueArea.MouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) HuePick(e.GetPosition(hueRect)); };
            hueArea.MouseLeftButtonUp += (s, e) => hueArea.ReleaseMouseCapture();
            hueArea.Focusable = true;
            hueArea.ToolTip = L("Str_Dlg_PickColor", "Pick a color") + " (Alt+H, Up/Down)";
            System.Windows.Automation.AutomationProperties.SetName(hueArea, L("Str_Dlg_PickerHue", "Hue"));
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(hueArea, "Alt+H");
            hueArea.KeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
                if (e.Key is not (Key.Up or Key.Down)) return;
                double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                _h = (_h + (e.Key == Key.Up ? -step : step) + 360) % 360;
                SyncFromHsv(); e.Handled = true;
            };
            _keyboardHueArea = hueArea;
            DockPanel.SetDock(hueArea, Dock.Right);
            pickRow.Children.Add(hueArea);
            pickRow.Children.Add(_svArea);
            panel.Children.Add(pickRow);

            // Values in two even rows under the square, as KillerPDF lays them out: the preview and a
            // wide eyedropper side by side, then Hex, R, G and B with small captions over the boxes.
            var topRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _newSwatch = new Border { Height = SwatchRowHeight, CornerRadius = Rad("SmallCornerRadius", 3),
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1) };
            topRow.Children.Add(_newSwatch);
            var eyedrop = new Button
            {
                Style = Application.Current.TryFindResource("SurfaceButton") as Style,
                Height = SwatchRowHeight, HorizontalAlignment = HorizontalAlignment.Stretch,
                // The crosshair cursor belongs to the capture window that opens on click.
                Content = CrosshairIcon()
            };
            System.Windows.Automation.AutomationProperties.SetName(eyedrop, L("Str_TT_Eyedropper", "Pick a color from anywhere on screen"));
            eyedrop.Click += (_, _) => RunEyedropper();
            eyedrop.ToolTip = L("Str_TT_Eyedropper", "Pick a color from anywhere on screen") + " (Alt+E)";
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(eyedrop, "Alt+E");
            Grid.SetColumn(eyedrop, 2);
            topRow.Children.Add(eyedrop);
#if !NET48
            OfferEyedropper(eyedrop);
#endif
            panel.Children.Add(topRow);

            var fieldRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            for (int i = 0; i < 3; i++)
            {
                fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
                fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            _hexBox = MakeTextBox(double.NaN);
            _hexBox.MaxLength = 7;
            _hexBox.LostFocus += (_, _) => CommitHex();
            _hexBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitHex(); };
            fieldRow.Children.Add(FieldGroup("Hex", _hexBox, L("Str_Color_Hex", "Hex color")));
            _rBox = NumBox(); _gBox = NumBox(); _bBox = NumBox();
            var rgb = new[]
            {
                FieldGroup("R", _rBox, L("Str_Color_Red", "Red")),
                FieldGroup("G", _gBox, L("Str_Color_Green", "Green")),
                FieldGroup("B", _bBox, L("Str_Color_Blue", "Blue")),
            };
            for (int i = 0; i < rgb.Length; i++)
            {
                Grid.SetColumn(rgb[i], 2 + i * 2);
                fieldRow.Children.Add(rgb[i]);
            }
            panel.Children.Add(fieldRow);

            // Saved swatches: nine even cells across the full width, then Replace and Reset as an
            // even pair under them, the same height as the fields above.
            _savedRow = new System.Windows.Controls.Primitives.UniformGrid { Columns = SwatchCols, Rows = 1,
                Margin = new Thickness(-SwatchGap / 2, 12, -SwatchGap / 2, 0) };
            panel.Children.Add(_savedRow);
            var swActions = new Grid { Margin = new Thickness(0, InputGap, 0, 0) };
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _replaceBtn = Chip<ToggleButton>("SurfaceToggle", L("Str_Btn_Replace", "Replace"),
                L("Str_TT_ReplaceSwatch", "Click, then click a swatch to set it to the current color") + " (Alt+R)", ToggleSwatchReplace);
            var resetBtn = Chip<Button>("SurfaceButton", L("Str_Card_EditResetShort", "Reset"),
                L("Str_TT_ResetSwatches", "Reset swatches to defaults") + " (Alt+D)", ResetSavedSwatches);
            Grid.SetColumn(resetBtn, 2);
            swActions.Children.Add(_replaceBtn);
            swActions.Children.Add(resetBtn);
            panel.Children.Add(swActions);
            UpdateReplaceChip();
            RebuildSavedRow();

            // OK / Cancel - the shared family button styles.
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            // IsCancel ALONE. It already sets DialogResult=false and closes on click (and on Esc),
            // so the explicit Click handler that did the same fired a SECOND close: the first was
            // canceled by the fade in OnClosing, the second arrived with _closeFaded already true
            // and closed instantly - so Cancel skipped the fade and raced the fade timer into
            // closing an already-closed window.
            var cancel = new Button { Content = L("Str_Btn_Cancel", "Cancel"), MinWidth = 74, IsCancel = true,
                Style = Application.Current.TryFindResource("SurfaceButton") as Style };
            var ok = new Button { Content = "OK", Width = 74, Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
                Style = Application.Current.TryFindResource("PrimaryButton") as Style };
            System.Windows.Automation.AutomationProperties.SetAutomationId(cancel, "PickerCancel");
            System.Windows.Automation.AutomationProperties.SetAutomationId(ok, "PickerOK");
            ok.Click += (_, _) => Accept();
            btnRow.Children.Add(cancel); btnRow.Children.Add(ok);
            panel.Children.Add(btnRow);
        }

        // Confirmed + Close(), never DialogResult: the fade-canceled first close nulls
        // DialogResult (see the Confirmed doc above), so the result rides a plain property
        // and ONE Close() call keeps the single close request the fade needs.
        private void Accept() { SelectedColor = HsvToRgb(_h, _s, _v); Confirmed = true; Close(); }

        // ---- Interaction ----

        private double SvWidth => _svGrid.ActualWidth > 0 ? _svGrid.ActualWidth : SvW;
        private void SvPick(Point p) { _s = Clamp01(p.X / SvWidth); _v = Clamp01(1 - p.Y / SvH); SyncFromHsv(); }
        private void HuePick(Point p) { _h = Clamp01(p.Y / SvH) * 360; SyncFromHsv(); }
        private void CommitHex() { if (TryParseHex(_hexBox.Text, out Color c)) SetFromColor(c); else SyncFromHsv(); }
        private void CommitRgb()
        {
            if (byte.TryParse(_rBox.Text, out byte r) && byte.TryParse(_gBox.Text, out byte g) && byte.TryParse(_bBox.Text, out byte b))
                SetFromColor(Color.FromRgb(r, g, b));
            else SyncFromHsv();
        }
        private void SetFromColor(Color c) { (_h, _s, _v) = RgbToHsv(c); SyncFromHsv(); }

        // Push current HSV out to every control (hue background, thumbs, RGB, hex, preview).
        private void SyncFromHsv()
        {
            if (_updating) return;
            _updating = true;
            var c = HsvToRgb(_h, _s, _v);
            _svHue.Fill = new SolidColorBrush(HsvToRgb(_h, 1, 1));
            Canvas.SetLeft((UIElement)_svThumb.Children[0], _s * SvWidth - 6);
            Canvas.SetTop((UIElement)_svThumb.Children[0], (1 - _v) * SvH - 6);
            Canvas.SetTop(_hueThumb, Math.Max(0, Math.Min(SvH - HueThumbH, _h / 360.0 * SvH - HueThumbH / 2)));   // keep the handle inside the strip
            _rBox.Text = c.R.ToString(); _gBox.Text = c.G.ToString(); _bBox.Text = c.B.ToString();
            _hexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            _newSwatch.Background = new SolidColorBrush(c);
            _updating = false;
            ColorChanged?.Invoke(c);
        }

        // ---- Eyedropper (desktop-wide) ----

#if !NET48
        /// <summary>The preview has the whole row until the desktop says that it can pick a color.</summary>
        private async void OfferEyedropper(Button eyedrop)
        {
            eyedrop.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(_newSwatch, 3);
            if (!await KillerFamily.Compat.ScreenColor.Offered) return;
            Grid.SetColumnSpan(_newSwatch, 1);
            eyedrop.Visibility = Visibility.Visible;
        }

        private async void RunEyedropper() { if (await KillerFamily.Compat.ScreenColor.Pick() is { } picked) SetFromColor(picked); }
#else
        private void RunEyedropper()
        {
            var capture = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Cursor = Cursors.Cross,
                Left = SystemParameters.VirtualScreenLeft, Top = SystemParameters.VirtualScreenTop,
                Width = SystemParameters.VirtualScreenWidth, Height = SystemParameters.VirtualScreenHeight, Owner = this
            };
            void PickPixel()
            {
                // GetCursorPos returns physical screen pixels; the desktop DC's GetPixel uses the same
                // space, so this is correct regardless of per-monitor DPI scaling.
                if (GetCursorPos(out POINT pt))
                {
                    IntPtr dc = GetDC(IntPtr.Zero);
                    uint cref = GetPixel(dc, pt.X, pt.Y);
                    ReleaseDC(IntPtr.Zero, dc);
                    capture.DialogResult = true; capture.Close();
                    SetFromColor(Color.FromRgb((byte)(cref & 0xFF), (byte)((cref >> 8) & 0xFF), (byte)((cref >> 16) & 0xFF)));
                    return;
                }
                capture.DialogResult = false; capture.Close();
            }
            capture.MouseLeftButtonDown += (_, _) => PickPixel();
            capture.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { capture.DialogResult = false; e.Handled = true; }
                else if (e.Key == Key.Enter) { PickPixel(); e.Handled = true; }
                else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
                {
                    if (GetCursorPos(out POINT pt))
                    {
                        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
                        SetCursorPos(pt.X + (e.Key == Key.Right ? step : e.Key == Key.Left ? -step : 0), pt.Y + (e.Key == Key.Down ? step : e.Key == Key.Up ? -step : 0));
                    }
                    e.Handled = true;
                }
            };
            capture.ShowDialog();
        }

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);
#endif

        // ---- Saved swatches ----

        // Shared with the SketchPad tool strip so both show the same slots and the picker's
        // Replace / Reset edits them for both.
        public static List<Color> UserSwatches()
        {
            var raw = App.GetSetting(SavedKey);
            if (string.IsNullOrWhiteSpace(raw)) return [.. DefaultSwatches];   // first run = defaults
            var list = new List<Color>();
            foreach (var part in raw!.Split(','))
                if (TryParseHex(part.Trim(), out Color c)) list.Add(c);
            return list.Count > 0 ? list : [.. DefaultSwatches];
        }

        private List<Color> LoadSaved() => UserSwatches();

        private void StoreSaved(List<Color> list) =>
            App.SetSetting(SavedKey, string.Join(",", list.Take(SwatchMax).Select(c => $"#{c.R:X2}{c.G:X2}{c.B:X2}")));

        private void UpdateReplaceChip()
        {
            if (_replaceBtn is null) return;
            _replaceBtn.IsChecked = _replaceArmed;
        }

        private void RebuildSavedRow()
        {
            _savedRow.Children.Clear();
            var saved = LoadSaved().Take(SwatchMax).ToList();
            for (int i = 0; i < saved.Count; i++)
            {
                var c = saved[i];
                int idx = i;
                // Each swatch fills its ninth of the row, as KillerPDF's do.
                // It is a cut piece with raised edges, and has a line only while one of them is about to be replaced. 98SE always has the line.
                var face = new CutFace { CornerRadius = Rad("SmallCornerRadius", 3), Background = new SolidColorBrush(c), BorderThickness = new Thickness(_replaceArmed ? 2 : 1),
                    Stands = true, NoLine = !_replaceArmed, SnapsToDevicePixels = true };
                CutTab.SetPlace(face, i);
                if (_replaceArmed) face.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush"); else face.BorderBrush = R("InputBorderBrush");
                var sw = new PressableBorder { Height = 22, Margin = new Thickness(SwatchGap / 2, 0, SwatchGap / 2, 0), Child = face,
                    Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    ToolTip = _replaceArmed
                        ? L("Str_TT_SwatchReplace", "Click to set this swatch to the current color")
                        : L("Str_TT_SwatchUse", "Click to use this color") };
                sw.ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(sw.ToolTip as string ?? "", "Alt+" + (idx + 1));
                sw.MouseLeftButtonUp += (_, _) => UseSavedSwatch(idx);
                // Nine swatches sharing one tooltip all spoke the same name (#22); each is named for its color.
                System.Windows.Automation.AutomationProperties.SetName(sw, SpokenColor.Name(c));
                System.Windows.Automation.AutomationProperties.SetAcceleratorKey(sw, "Alt+" + (idx + 1));
                EnableColorChipKeys(sw, () => UseSavedSwatch(idx));
                _savedRow.Children.Add(sw);
            }
        }

        private Border _keyboardHueArea = null!;

        private void ToggleSwatchReplace() { _replaceArmed = !_replaceArmed; UpdateReplaceChip(); RebuildSavedRow(); }
        private void ResetSavedSwatches() { StoreSaved([.. DefaultSwatches]); _replaceArmed = false; UpdateReplaceChip(); RebuildSavedRow(); }
        private void UseSavedSwatch(int index)
        {
            var saved = LoadSaved(); if (index < 0 || index >= saved.Count) return;
            if (_replaceArmed) { saved[index] = HsvToRgb(_h, _s, _v); StoreSaved(saved); _replaceArmed = false; UpdateReplaceChip(); RebuildSavedRow(); }
            else SetFromColor(saved[index]);
        }
        private static void EnableColorChipKeys(Border chip, Action action)
        {
            chip.Focusable = true;
            // A screen reader reads the name, then the tooltip as help. Anything already named keeps it.
            string tip = chip.ToolTip?.ToString() ?? "";
            if (string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(chip)))
                System.Windows.Automation.AutomationProperties.SetName(chip, tip);
            else
                System.Windows.Automation.AutomationProperties.SetHelpText(chip, tip);
            if (chip is PressableBorder pressable) pressable.Invoked = action;
            chip.KeyDown += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Space or Key.Enter) { if (!e.IsRepeat) action(); e.Handled = true; } };
        }
        private void ColorShortcut_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Alt) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.E) { if (!e.IsRepeat) RunEyedropper(); }
            else if (key == Key.R) { if (!e.IsRepeat) ToggleSwatchReplace(); }
            else if (key == Key.D) { if (!e.IsRepeat) ResetSavedSwatches(); }
            else if (key == Key.S) _svArea.Focus();
            else if (key == Key.H) _keyboardHueArea.Focus();
            else if (key >= Key.D1 && key <= Key.D9) { if (!e.IsRepeat) UseSavedSwatch(key - Key.D1); }
            else return;
            e.Handled = true;
        }

        // ---- Small themed control builders ----

        /// <summary>A short caption over the box; screen readers get the full name.</summary>
        private StackPanel FieldGroup(string label, TextBox box, string name)
        {
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, Foreground = R("MutedTextBrush"), FontSize = 11, Margin = new Thickness(1, 0, 0, 3),
                TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(box);
            return sp;
        }

        private TextBox NumBox()
        {
            var b = MakeTextBox(double.NaN);
            b.MaxLength = 3;
            b.TextAlignment = TextAlignment.Center;
            b.LostFocus += (_, _) => CommitRgb();
            b.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitRgb(); };
            return b;
        }

        // NaN stretches the box across its grid cell.
        private TextBox MakeTextBox(double width) => new()
        {
            Width = width, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            Height = FieldHeight, VerticalContentAlignment = VerticalAlignment.Center,
            // TextFieldBrush, not BackgroundBrush directly: an edit field is a CLIENT area, and on a
            // theme whose "darkest tone" is the button face the hex box came out the same gray as
            // the dialog behind it. Defaults to BackgroundBrush, so nothing else moves.
            Background = R("TextFieldBrush"), Foreground = R("TextBrush"),
            BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1),
            CaretBrush = R("TextBrush"), SelectionBrush = R("TextSelectionBrush"),   // the style's selected letters fit this fill
            Padding = new Thickness(4, 0, 4, 0),
#if NET48
            Template = MakeTextBoxTemplate()
#endif
        };

        /// <summary>
        /// KillerPDF's DarkSliderThumb, drawn here because the kit's slider thumb is inline in
        /// ThinSlider and has no key: an accent frame around the scroll thumb gray, and the raised
        /// Win98 knob on a theme that draws the classic caption.
        /// </summary>
        private static FrameworkElement SliderThumbHandle(double width, double height)
        {
            var handle = new Grid { Width = width, Height = height, IsHitTestVisible = false };
            var modern = new Border { Padding = new Thickness(1.5) };
            modern.SetResourceReference(Border.BackgroundProperty, "RadioAccent");
            var inner = new Border();
            inner.SetResourceReference(Border.BackgroundProperty, "ScrollThumbHoverBrush");
            modern.Child = inner;
            var classic = new Grid();
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            classic.Children.Add(face);
            foreach (var (key, edge, inset) in new[]
                     {
                         ("BevelLightBrush", new Thickness(1, 1, 0, 0), 0.0), ("BevelOuterDarkBrush", new Thickness(0, 0, 1, 1), 0.0),
                         ("BevelInnerLightBrush", new Thickness(1, 1, 0, 0), 1.0), ("BevelDarkBrush", new Thickness(0, 0, 1, 1), 1.0),
                     })
            {
                var ring = new Border { BorderThickness = edge, Margin = new Thickness(inset) };
                ring.SetResourceReference(Border.BorderBrushProperty, key);
                classic.Children.Add(ring);
            }
            bool se98 = Application.Current.TryFindResource("UseDialogCaption") is true;
            modern.Visibility = se98 ? Visibility.Collapsed : Visibility.Visible;
            classic.Visibility = se98 ? Visibility.Visible : Visibility.Collapsed;
            handle.Children.Add(modern);
            handle.Children.Add(classic);
            return handle;
        }

        // A crosshair/target glyph drawn in vectors, big enough to read as a tool on the wide button.
        private UIElement CrosshairIcon(string color = "SecondaryTextBrush")
        {
            var g = new Grid { Width = 26, Height = 26 };
            var vertical = new Rectangle { Width = 2, HorizontalAlignment = HorizontalAlignment.Center };
            var horizontal = new Rectangle { Height = 2, VerticalAlignment = VerticalAlignment.Center };
            var ring = new Ellipse { Width = 15, Height = 15, StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Fill = Brushes.Transparent };
            // In the accent, as KillerPDF's is, so the eyedropper reads as a tool.
            foreach (var shape in new FrameworkElement[] { vertical, horizontal, ring })
                shape.SetResourceReference(shape is Ellipse ? Shape.StrokeProperty : Shape.FillProperty, color);
            g.Children.Add(vertical);
            g.Children.Add(horizontal);
            g.Children.Add(ring);
            return g;
        }

        /// <summary>
        /// A swatch action chip with its localized label, stretched to its half of the pair under
        /// the swatches. The full wording stays in the tooltip. The style is the kit's, so it looks and
        /// hovers like every other gray button.
        /// </summary>
        private static T Chip<T>(string style, string text, string tip, Action click) where T : ButtonBase, new()
        {
            var b = new T { Style = Application.Current.TryFindResource(style) as Style,
                Height = FieldHeight, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11,
                Padding = new Thickness(6, 0, 6, 0), ToolTip = tip,
                Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } };
            // Spoken by its label; the tooltip becomes help text.
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            System.Windows.Automation.AutomationProperties.SetHelpText(b, tip);
            b.Click += (_, _) => click();
            return b;
        }

#if NET48
        private static ControlTemplate MakeTextBoxTemplate()
        {
            var b = new FrameworkElementFactory(typeof(Border));
            foreach (var (dp, prop) in new[] { (Border.BackgroundProperty, "Background"), (Border.BorderBrushProperty, "BorderBrush"), (Border.BorderThicknessProperty, "BorderThickness") })
                b.SetBinding(dp, new Binding(prop) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            b.SetValue(Border.CornerRadiusProperty, Rad("SmallCornerRadius", 3));
            var sv = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
            sv.SetValue(ScrollViewer.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(sv);

            // The SUNKEN edge, crossed: the dark brush takes the LIGHT thickness (top/left) and the
            // light brush the dark one. That inversion is what makes an edit field read as pressed
            // into the dialog rather than sitting on it. Transparent on the other twelve themes.
            //
            // The bevels are siblings of the field inside a GRID, not extra children of the Border.
            // A Border accepts exactly one child and already has the content host, so appending them
            // to it throws ArgumentException the moment the dialog is constructed.
            var root = new FrameworkElementFactory(typeof(Grid));
            root.AppendChild(b);
            foreach (var (brushKey, thickKey) in new[] { ("PaneBevelDarkBrush", "BevelLightThickness"),
                                                         ("PaneBevelLightBrush", "BevelDarkThickness") })
            {
                var bevel = new FrameworkElementFactory(typeof(Border));
                bevel.SetResourceReference(Border.BorderBrushProperty, brushKey);
                bevel.SetResourceReference(Border.BorderThicknessProperty, thickKey);
                bevel.SetValue(UIElement.IsHitTestVisibleProperty, false);
                root.AppendChild(bevel);
            }
            return new ControlTemplate(typeof(TextBox)) { VisualTree = root };
        }
#endif

        private static LinearGradientBrush HueStripBrush()
        {
            var g = new LinearGradientBrush { StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(0, 1) };
            for (int i = 0; i <= 6; i++) g.GradientStops.Add(new GradientStop(HsvToRgb(i * 60, 1, 1), i / 6.0));
            return g;
        }

        /// <summary>One color running into another, to the right or down.</summary>
        private static LinearGradientBrush Ramp(Color from, Color to, bool down)
        {
            var g = new LinearGradientBrush { StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(down ? 0 : 1, down ? 1 : 0) };
            g.GradientStops.Add(new GradientStop(from, 0));
            g.GradientStops.Add(new GradientStop(to, 1));
            return g;
        }

        // ---- Color math / parsing ----

        private static double Clamp01(double v) => Math.Max(0, Math.Min(1, v));

        private static bool TryParseHex(string? s, out Color c)
        {
            c = Colors.Black;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s!.Trim().TrimStart('#');
            if (s.Length == 3) s = string.Concat(s.Select(ch => $"{ch}{ch}"));
            if (s.Length != 6) return false;
            if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
            c = Color.FromRgb((byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF));
            return true;
        }

        private static (double h, double s, double v) RgbToHsv(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            double h = 0;
            if (d > 0.00001)
            {
                if (max == r) h = 60 * (((g - b) / d) % 6);
                else if (max == g) h = 60 * (((b - r) / d) + 2);
                else h = 60 * (((r - g) / d) + 4);
            }
            if (h < 0) h += 360;
            double s = max <= 0 ? 0 : d / max;
            return (h, s, max);
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60.0 % 2) - 1)), m = v - c;
            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

#if NET48
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr hdc, int x, int y);
#endif
    }
}
