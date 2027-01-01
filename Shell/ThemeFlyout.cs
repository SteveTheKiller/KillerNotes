using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerFamily.Accessibility;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private static readonly Theme[] PickerThemes =
        [
            Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure, Theme.Bruised,
            Theme.Mourning, Theme.Delirium, Theme.Sepulchre, Theme.Decay
        ];
        private static readonly (Accent Accent, string Color)[] DarkStripColors =
        [(Accent.Red,"#DD504B"),(Accent.Orange,"#E8962C"), (Accent.Yellow, "#EAD900"),(Accent.Green,"#1EA54C"),(Accent.Teal,"#1FB8A8"),(Accent.Blue,"#4580D9"),(Accent.Purple,"#B982E3"), (Accent.Magenta, "#FF52C9")];
        private static readonly (Accent Accent, string Color)[] LightStripColors =
        [(Accent.Red,"#FF6F61"),(Accent.Orange,"#FF9F33"), (Accent.Yellow, "#FFE81A"),(Accent.Green,"#6BE45C"),(Accent.Teal,"#38DCCB"),(Accent.Blue,"#5CC4FF"),(Accent.Purple,"#BB80FF"), (Accent.Magenta, "#FF7AD0")];
        private static readonly (Accent Accent, string Color)[] BlackStripColors =
        [(Accent.Red,"#FF2929"),(Accent.Orange,"#FF910A"), (Accent.Yellow, "#FFEB00"),(Accent.Green,"#00FF66"),(Accent.Teal,"#0AFFE7"),(Accent.Blue,"#298DFF"),(Accent.Purple,"#B829FF"), (Accent.Magenta, "#FF2BBD")];
        private static readonly (Accent Accent, string Color)[] SE98StripColors =
        [(Accent.Red,"#800000"),(Accent.Orange,"#A05000"), (Accent.Yellow, "#EAD900"),(Accent.Green,"#006000"),(Accent.Teal,"#008080"),(Accent.Blue,"#000080"),(Accent.Purple,"#5A376E"), (Accent.Magenta, "#750052")];
        // Red, Ember, Yellow, Moss, Teal, Cobalt, Violet, Rose.
        private static readonly (Accent Accent, string Color)[] TrashPolkaStripColors =
        [(Accent.Red,"#D7263D"),(Accent.Orange,"#EE7B22"), (Accent.Yellow, "#EED500"),(Accent.Green,"#7A9A3A"),(Accent.Teal,"#1E9A96"),(Accent.Blue,"#3A6FD0"),(Accent.Purple,"#8A4CC2"), (Accent.Magenta, "#E4588E")];
        // Oxblood, rust, dark amber, bottle green, deep teal, Prussian blue, aubergine, wine.
        private static readonly (Accent Accent, string Color)[] ExposureStripColors =
        [(Accent.Red,"#75090D"),(Accent.Orange,"#8A2D0B"), (Accent.Yellow, "#7C4906"),(Accent.Green,"#0F4C23"),(Accent.Teal,"#075156"),(Accent.Blue,"#0B366E"),(Accent.Purple,"#511D67"), (Accent.Magenta, "#720E3C")];
        private static readonly (Accent Accent, string Color)[] BruisedStripColors =
        [(Accent.Red,"#CC1A2B"),(Accent.Orange,"#E3701D"), (Accent.Yellow, "#EDD22E"),(Accent.Green,"#138A42"),(Accent.Teal,"#1A8888"),(Accent.Blue,"#1A7DB0"),(Accent.Purple,"#991FE8"), (Accent.Magenta, "#C63288")];
        private static readonly (Accent Accent, string Color)[] MourningStripColors =
        [(Accent.Red, "#D197A1"), (Accent.Orange, "#DBA682"), (Accent.Yellow, "#DBCD88"), (Accent.Green, "#9CB999"), (Accent.Teal, "#99CEC2"), (Accent.Blue, "#9EC5E1"), (Accent.Purple, "#AEA3C3"), (Accent.Magenta, "#C89EC3")];
        private static readonly (Accent Accent, string Color)[] DeliriumStripColors =
        [(Accent.Red,"#641D25"),(Accent.Orange,"#6E3A0C"), (Accent.Yellow, "#73510A"),(Accent.Green,"#0E4B31"),(Accent.Teal,"#365B58"),(Accent.Blue,"#17326F"),(Accent.Purple,"#5E1764"), (Accent.Magenta, "#6E144C")];
        private static readonly (Accent Accent, string Color)[] SepulchreStripColors =
        [(Accent.Red,"#8F5654"),(Accent.Orange,"#9D5113"), (Accent.Yellow, "#EDD14D"),(Accent.Green,"#507153"),(Accent.Teal,"#487074"),(Accent.Blue,"#4E6A8F"),(Accent.Purple,"#6E5F8C"), (Accent.Magenta, "#865772")];
        private readonly Dictionary<Theme, RadioButton> _themeRadios = [];
        private readonly List<Border> _accentStripDots = [];
        private Grid? _accentStripHost;
        private Grid? _accentStrip;
        private Theme _stripFamily = Theme.Dark;
        private bool _stripOpen;
        private CheckBox? _filmGrainCheck;
        // 7 gap from the divider, the 26px pill and its 2px right margin, with no slack, so the
        // pill's right edge lands 8px inside the card.
        private const double AccentStripWidth = 35;

        /// <summary>A second click on these buttons closes their menu. The language menu does it by itself.</summary>
        private void InitMenuButtons()
        {
            FlyoutPlacement.CloseOnSecondClick(ThemeMenu, ThemeButton);
            ThemeButton.ContextMenuOpening += RailMenu_Opening;   // after it and so not in the XAML, because it handles the event
            FlyoutPlacement.CloseOnSecondClick(NewMenu, NewMenuBtn);
            FlyoutPlacement.CloseOnSecondClick((ContextMenu)SortBtn.ContextMenu!, SortBtn);
        }

        private void RailMenu_Opening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            if (sender == ThemeButton) { OpenThemeMenu(); return; }
            if (sender is not FrameworkElement { ContextMenu: { } opened }) return;
            var menu = (ContextMenu)opened;
            if (sender == DictationRailBtn) FillDictationCard(menu);   // ContextCards.cs
            FlyoutPlacement.UsePane(ContentPane);
            if (sender == DictationRailBtn)
                FlyoutPlacement.AttachBesideButton(menu, DictationRailBtn);
            else
                FlyoutPlacement.Attach(menu, (UIElement)sender);
            menu.IsOpen = true;
        }

        private void ThemeButton_Click(object sender, RoutedEventArgs e) => OpenThemeMenu();
        private void UpdateThemeSwatchSelection() { }
        private void OpenThemeMenu()
        {
            if (ThemeMenu.IsOpen) { ThemeMenu.IsOpen = false; return; }
            BuildThemeMenu();
            FlyoutPlacement.UsePane(ContentPane);
            FlyoutPlacement.Attach(ThemeMenu, null);   // a big menu: always the pane corner
            ThemeMenu.IsOpen = true;
            ThemeMenu.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Controls.Anim.Length()));
        }

        private void BuildThemeMenu()
        {
            ThemeMenu.Items.Clear();
            _themeRadios.Clear();
            _accentStripDots.Clear();
            // Every hover row and accent pill sits 8px in from the card's outer edge (family rule):
            // the card's 1px border, then 15 left less the row's -8, 7 on top, and 5 right plus the
            // row's or pill's own 2. The theme column fills the menu (*), so when the Fonts row
            // makes the menu wider the hover still reaches across instead of stopping short.
            var picker = new Grid { Margin = new Thickness(15,7,5,2) };
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            picker.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            picker.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var panel = new StackPanel { MinWidth = 120 };
            Grid.SetColumn(panel, 0);
            picker.Children.Add(panel);
            foreach (Theme theme in PickerThemes)
            {
                var radio = new RadioButton { Content = ThemeName(theme), Tag = theme, GroupName = "ThemeGroup",
                    Style = (Style)FindResource("ThemeRadio"), IsChecked = ThemeManager.Saved == theme };
                radio.Checked += ThemeRadio_Checked;
                _themeRadios[theme] = radio;
                panel.Children.Add(radio);
            }
            picker.Children.Add(BuildAccentStrip());
            var fontsDivider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 4, 0, 0),
                Opacity = 0.18,
                IsHitTestVisible = false,
                OpacityMask = new LinearGradientBrush
                {
                    StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(1, 0),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0),
                        new GradientStop(Colors.Black, 0.15),
                        new GradientStop(Colors.Black, 0.85),
                        new GradientStop(Colors.Transparent, 1),
                    },
                },
            };
            fontsDivider.SetResourceReference(Border.BackgroundProperty, "TextBrush");
            Grid.SetRow(fontsDivider, 1);
            Grid.SetColumnSpan(fontsDivider, 2);
            picker.Children.Add(fontsDivider);
            // Film Grain: one switch for the grain texture on every surface (Services/FilmGrain.cs),
            // under the divider and above the Fonts row.
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var filmGrain = new CheckBox
            {
                Style = (Style)FindResource("ThemeCheck"),
                IsChecked = FilmGrain.Enabled,
                Margin = new Thickness(0, 8, 0, 0),
            };
            filmGrain.SetResourceReference(ContentControl.ContentProperty, "Str_Theme_FilmGrain");
            filmGrain.Click += (_, _) => FilmGrain.Set(filmGrain.IsChecked == true);
            Controls.DialogShortcuts.Describe(filmGrain, "Alt+Shift+G");
            _filmGrainCheck = filmGrain;
            Grid.SetRow(filmGrain, 2);
            Grid.SetColumnSpan(filmGrain, 2);
            picker.Children.Add(filmGrain);
            // The Killer icons for files and folders in the file picker, or the system's own (Icons/KillerIcons.cs).
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var killerIcons = new CheckBox
            {
                Style = (Style)FindResource("ThemeCheck"),
                IsChecked = KillerIcons.Enabled,
                Margin = new Thickness(0),
                ToolTip = TryFindResource(KillerIcons.TipKey) as string,
            };
            killerIcons.SetResourceReference(ContentControl.ContentProperty, "Str_Theme_KillerIcons");
            killerIcons.Click += (_, _) => KillerIcons.Set(killerIcons.IsChecked == true);
            Grid.SetRow(killerIcons, 3);
            Grid.SetColumnSpan(killerIcons, 2);
            picker.Children.Add(killerIcons);
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var postGrainDivider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 4, 0, 4),
                Opacity = 0.18,
                IsHitTestVisible = false,
                OpacityMask = fontsDivider.OpacityMask,
            };
            postGrainDivider.SetResourceReference(Border.BackgroundProperty, "TextBrush");
            Grid.SetRow(postGrainDivider, 4);
            Grid.SetColumnSpan(postGrainDivider, 2);
            picker.Children.Add(postGrainDivider);
            // No scroller of its own: the menu's template scrolls, and one inside it would keep the wheel to itself.
            // Its MenuItem container takes this name (ThemeMenu's ItemContainerStyle), so a screen reader hears "Theme".
            picker.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Str_TT_Theme");
            ThemeMenu.Items.Add(picker);
            UpdateAccentStrip(animate: false);
            // The row is a Button in MenuRowButton style, matching KillerShell's flyout: MDL2
            // glyph then the live menu font, hover on the row. As a MenuItem it took the implicit
            // MenuItem chrome and painted the whole row a solid accent bar with no icon.
            // The explicit Style is what keeps the TargetType=MenuItem ItemContainerStyle from
            // being applied to it - the same rule the Separator above follows.
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Glyph
            {
                Text = "\uE8D2",                      // MDL2 Font, the glyph KillerShell uses
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                Width = 16,                           // the radio ring's column, so the glyph centers under it
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            var fontsLabel = new TextBlock
            {
                Text = FindResource("Str_Fonts_Open") as string ?? "Fonts...",
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            };
            fontsLabel.SetResourceReference(TextBlock.FontFamilyProperty, "MenuFontFamily");
            row.Children.Add(fontsLabel);
            var fonts = new Button
            {
                Content = row,
                Style = (Style)FindResource("MenuRowButton"),
                // Its hover lines up with the ThemeRadio rows above, 8px in from the card's left,
                // right and bottom edges with the card's 1px border.
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(7, 0, 7, 7),
            };
            var shortcut = new TextBlock { Text = "Alt+X", Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            shortcut.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(KillerFamily.Layout.ShortcutHints.MenuVisibility))
            { Source = KillerFamily.Layout.ShortcutHints.Current });
            row.Children.Add(shortcut);
            Controls.DialogShortcuts.Describe(fonts, "Alt+X");
            // The content is a panel, so the row is named from its label for a screen reader.
            System.Windows.Automation.AutomationProperties.SetName(fonts, fontsLabel.Text);
            fonts.Click += FontsRow_Click;
            ThemeMenu.Items.Add(fonts);
        }

        // Alt+Shift+G: Film Grain on or off, kept in step with the theme menu's check box.
        private void ToggleFilmGrain()
        {
            FilmGrain.Set(!FilmGrain.Enabled);
            _filmGrainCheck?.IsChecked = FilmGrain.Enabled;
        }

        private Grid BuildAccentStrip()
        {
            _accentStripHost = new Grid { Width = 0, ClipToBounds = true };
            Grid.SetColumn(_accentStripHost, 1);
            var divider = new Border
            {
                Width = 1,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 6, 0, 6),
            };
            divider.SetResourceReference(Border.BackgroundProperty, "MenuBorderBrush");
            _accentStripHost.Children.Add(divider);
            _accentStrip = new Grid { Margin = new Thickness(7, 0, 2, 6) };
            for (int i = 0; i < 8; i++)
            {
                _accentStrip.RowDefinitions.Add(new RowDefinition());
                // A PressableBorder and a tab stop, so the keyboard and a screen reader can pick an
                // accent too; it is named after its color in PopulateAccentStrip.
                var dot = new PressableBorder
                {
                    Style = (Style)FindResource("AccentDot"),
                    Width = 26,
                    Height = double.NaN,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Margin = new Thickness(0, 0, 0, i == 7 ? 0 : 8),
                    RenderTransformOrigin = GradientPoint.At(0.5, 0.5),
                    RenderTransform = new ScaleTransform(),
                    Focusable = true,
                    BorderThickness = new Thickness(0),
                };
                // Its color is a piece of paper with a cut of its own, raised, and the ring runs along the edges.
                var face = new CutFace { BorderThickness = new Thickness(2), SnapsToDevicePixels = true, Stands = true };
                face.SetResourceReference(Border.CornerRadiusProperty, "AccentSwatchCornerRadius");
                CutTab.SetPlace(face, i);
                dot.Child = face;
                dot.FocusVisualStyle = AccessibleControls.FocusStyleFor(dot);
                dot.Invoked = () => PickAccent(dot);
                dot.KeyDown += (_, e) =>
                {
                    if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Enter or Key.Space)) return;
                    PickAccent(dot);
                    e.Handled = true;
                };
                dot.MouseLeftButtonUp += AccentDot_Click;
                dot.MouseEnter += (_, _) => RingAccentStrip();
                dot.MouseLeave += (_, _) => RingAccentStrip();
                Grid.SetRow(dot, i);
                _accentStripDots.Add(dot);
                _accentStrip.Children.Add(dot);
            }
            _accentStripHost.Children.Add(_accentStrip);
            return _accentStripHost;
        }

        private static bool HasAccents(Theme t) => ThemeManager.SupportsAccents(t);
        /// <summary>Localized display name for a theme, keyed Str_Theme_&lt;member&gt; - the same keys
        /// the rest of the family uses, so a translation is shared key for key across the apps.
        /// The picker showed raw enum members in every language until 1.3.0.
        /// SE98 is spelled 98SE for the user (a C# enum member cannot start with a digit) and the
        /// resource carries that in every locale, so the fallback below is the only place it is
        /// spelled out in code.</summary>
        private string ThemeName(Theme t)
        {
            string key = "Str_Theme_" + t;
            string name = Loc(key);
            // Loc hands back the key itself when a locale has no entry. Fall back to the enum
            // member so a theme added before its translations reads as a name, not as Str_Theme_X.
            return name == key ? (t == Theme.SE98 ? "98SE" : t.ToString()) : name;
        }

        private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton { Tag: Theme theme } && theme != ThemeManager.Saved) PickTheme(theme);
        }

        private void PickTheme(Theme theme)
        {
            CrossFade(() =>
            {
                ThemeManager.Apply(theme);
                ApplyThemeBorder(this);
                // Corner preference is owned by ApplyCornerState (never ApplyThemeBorder - see its
                // comment): re-evaluate here because 98SE squares even a floating window.
                ApplyCornerState();
                ApplyThemeElevation();
            });
            UpdateAccentStrip(animate: true);
        }

        /// <summary>Changes the window's look and fades the old one into the new one.</summary>
        private void CrossFade(Action change)
        {
            void Change()
            {
                change();
                // Trash Polka draws a new accent's ink on worker threads. The picture of the new look waits for it.
                Controls.ThemeMotif.FinishComposes();
            }
            if (Content is FrameworkElement page) Controls.ThemeTransition.CrossFade(page, Change);
            else Change();
        }

        /// <summary>98SE is intentionally flat. Clearing the effects themselves is more robust
        /// than changing only their opacity because WPF can retain a shared Freezable effect's
        /// previously resolved DynamicResource value across an in-place dictionary update.</summary>
        private void ApplyThemeElevation()
        {
            ResolveAndUpdateNotesFade();
            if (ThemeManager.Current == Theme.SE98)
            {
                FormatBar.Effect = null;
                return;
            }

            // Do not reuse the resource Freezables here. After 98SE resolves their dynamic
            // opacity to zero, reattaching those same objects can leave them permanently flat.
            FormatBar.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 6,
                ShadowDepth = 3,
                Direction = 270,
                Opacity = .38,
                RenderingBias = RenderingBias.Quality
            };
        }

        private static (Accent Accent, string Color)[] StripColorsFor(Theme family) => family switch
        {
            Theme.Light => LightStripColors,
            Theme.Black => BlackStripColors,
            Theme.SE98 => SE98StripColors,
            Theme.TrashPolka => TrashPolkaStripColors,
            Theme.Exposure => ExposureStripColors,
            Theme.Bruised => BruisedStripColors,
            Theme.Mourning => MourningStripColors,
            Theme.Delirium => DeliriumStripColors,
            Theme.Sepulchre => SepulchreStripColors,
            _ => DarkStripColors,
        };

        private static readonly Dictionary<(Theme, Accent), Brush> AccentStripBrushes = [];

        private static Brush AccentStripBrush(Theme family, Accent accent, string flatColor)
        {
            if (AccentStripBrushes.TryGetValue((family, accent), out var cached)) return cached;
            Brush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(flatColor));
            if (family != Theme.SE98)
            {
                // The accent a family bakes into its base palette has no overlay of its own.
                string path = accent.ToString() == ThemeAccentRules.BakedAccent(family.ToString())
                    ? $"Themes/{family}.xaml"
                    : $"Themes/Accents/{family}/{accent}.xaml";
                var palette = new ResourceDictionary
                {
                    Source = new Uri($"/KillerNotes;component/{path}", UriKind.Relative)
                };
                // Bruised selects in a cream that is the same in most of its colors, and Mourning in a second color. So there a pill shows the color itself,
                // shaded as a selection is.
                if ((family == Theme.Bruised ? palette["SelectionAccent"] : family == Theme.Mourning ? palette["TableHeadPaperBrush"] : null) is SolidColorBrush { Color: var own })
                {
                    var shaded = new LinearGradientBrush { StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(0, 1) };
                    shaded.GradientStops.Add(new GradientStop(own, 0));
                    shaded.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(own.R * 0.84), (byte)(own.G * 0.84), (byte)(own.B * 0.84)), 1));
                    brush = shaded;
                }
                // Delirium selects in a second color too, and its windows go from one color to another. A pill shows both, from top to bottom.
                else if (family == Theme.Delirium && palette["BackgroundBrush"] is LinearGradientBrush ground)
                {
                    var both = new LinearGradientBrush { StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(0, 1) };
                    foreach (var stop in ground.GradientStops) both.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
                    brush = both;
                }
                else if (palette["SelectionBg"] is Brush fill) brush = fill.CloneCurrentValue();
            }
            brush.Freeze();
            AccentStripBrushes[(family, accent)] = brush;
            return brush;
        }

        private void PopulateAccentStrip(Theme family)
        {
            var colors = StripColorsFor(family);
            for (int i = 0; i < _accentStripDots.Count; i++)
            {
                ((CutFace)_accentStripDots[i].Child!).Background = AccentStripBrush(family, colors[i].Accent, colors[i].Color);
                _accentStripDots[i].Tag = colors[i].Accent;
                System.Windows.Automation.AutomationProperties.SetName(_accentStripDots[i], AccentName(colors[i].Accent));
            }
            _stripFamily = family;
            RingAccentStrip();
        }

        private void RingAccentStrip()
        {
            if (_accentStrip is null) return;
            var ring = TryFindResource("TextBrush") as Brush ?? Brushes.White;
            var chosen = ThemeManager.AccentChoiceFor(_stripFamily);
            foreach (var dot in _accentStripDots)
            {
                ((CutFace)dot.Child!).BorderBrush = dot.IsMouseOver || (dot.Tag is Accent accent && accent == chosen)
                    ? ring : Brushes.Transparent;
                bool pop = dot.IsMouseOver && _stripFamily != Theme.SE98;
                if (dot.RenderTransform is ScaleTransform scale)
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                        new DoubleAnimation(pop ? 1.06 : 1, Controls.Anim.Length(Controls.Anim.HoverMs)));
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                        new DoubleAnimation(pop ? 1.03 : 1, Controls.Anim.Length(Controls.Anim.HoverMs)));
                }
                dot.Effect = pop
                    ? new DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = 0.25 }
                    : null;
            }
        }

        private void UpdateAccentStrip(bool animate)
        {
            var current = ThemeManager.Saved;   // a stand-in theme has no accents of its own to offer
            bool show = HasAccents(current);
            if (show)
            {
                if (animate && _stripOpen && _stripFamily != current && _accentStrip is not null)
                {
                    var target = current;
                    var fadeOut = new DoubleAnimation(1, 0, Controls.Anim.Length(Controls.Anim.FadeMs / 2));
                    fadeOut.Completed += (_, _) =>
                    {
                        PopulateAccentStrip(target);
                        _accentStrip.BeginAnimation(OpacityProperty,
                            new DoubleAnimation(0, 1, Controls.Anim.Length(Controls.Anim.FadeMs / 2)));
                    };
                    _accentStrip.BeginAnimation(OpacityProperty, fadeOut);
                }
                else PopulateAccentStrip(current);
            }
            SlideAccentStrip(show, animate);
        }

        private void SlideAccentStrip(bool show, bool animate)
        {
            if (_accentStripHost is null) return;
            if (show == _stripOpen && animate) return;
            _stripOpen = show;
            _accentStripHost.BeginAnimation(WidthProperty, null);
            if (!animate)
            {
                _accentStripHost.Width = show ? AccentStripWidth : 0;
                return;
            }
            double from = double.IsNaN(_accentStripHost.Width) ? _accentStripHost.ActualWidth : _accentStripHost.Width;
            var animation = new DoubleAnimation(from, show ? AccentStripWidth : 0,
                Controls.Anim.Length(Controls.Anim.TileMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            animation.Completed += (_, _) =>
            {
                _accentStripHost.BeginAnimation(WidthProperty, null);
                _accentStripHost.Width = _stripOpen ? AccentStripWidth : 0;
            };
            _accentStripHost.BeginAnimation(WidthProperty, animation);
        }

        private void AccentDot_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border dot && PickAccent(dot)) e.Handled = true;
        }

        private bool PickAccent(Border dot)
        {
            if (dot.Tag is not Accent accent) return false;
            CrossFade(() => ThemeManager.ApplyAccent(ThemeManager.Saved, accent));
            RingAccentStrip();
            return true;
        }

        /// <summary>An accent dot's spoken name: the color it paints, in the user's language.</summary>
        private string AccentName(Accent accent) => accent switch
        {
            Accent.Red => Loc("Str_Swatch_Red"),
            Accent.Orange => Loc("Str_Swatch_Orange"),
            Accent.Yellow => Loc("Str_Swatch_Yellow"),
            Accent.Green => Loc("Str_Swatch_Green"),
            Accent.Teal => Loc("Str_Swatch_Teal"),
            Accent.Blue => Loc("Str_Swatch_Blue"),
            Accent.Purple => Loc("Str_Swatch_Purple"),
            Accent.Magenta => Loc("Str_Swatch_Magenta"),
            _ => accent.ToString(),
        };
    }
}
