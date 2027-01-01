using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace KillerNotes.Screens
{
    /// <summary>A button that is nothing but its content and a color while it is pressed. Never a shadow. Its color is clean while it
    /// can be tapped, and has the film grain while it can't.</summary>
    internal class Tap : Button
    {
        private IBrush? _rest, _down;
        private Panel? _face;
        private Grain? _off;

        internal Palette? Look { get; init; }

        internal static bool IsFace(IBrush? fill) => fill is not (null or ISolidColorBrush { Color.A: 0 });

        internal Tap()
        {
            Template = new FuncControlTemplate<Tap>((tap, _) =>
            {
                var inside = new ContentPresenter
                {
                    [!ContentPresenter.ContentProperty] = tap[!ContentProperty],
                    [!ContentPresenter.PaddingProperty] = tap[!PaddingProperty],
                    [!ContentPresenter.HorizontalContentAlignmentProperty] = tap[!HorizontalContentAlignmentProperty],
                    [!ContentPresenter.VerticalContentAlignmentProperty] = tap[!VerticalContentAlignmentProperty],
                };
                tap.ClipToBounds = !Cut.GetIsOn(tap);   // the corners reach past the button
                if (Cut.GetIsOn(tap)) return new Cut
                {
                    [!Cut.FillProperty] = tap[!BackgroundProperty],
                    [!Cut.LineProperty] = tap[!BorderBrushProperty],
                    [!Cut.RaisedProperty] = tap[!RaisedProperty],
                    [!Decorator.PaddingProperty] = tap[!BorderThicknessProperty],
                    [!RenderTransformProperty] = tap[!SunkProperty],
                    Look = tap.Look,
                    Child = inside,
                };
                (tap._face, tap._off) = (new Panel { Children = { inside, new RaisedEdges { [!IsVisibleProperty] = tap[!RaisedProperty], [!RaisedEdges.FillProperty] = tap[!BackgroundProperty] } } }, null);
                tap.ShowOff();
                return new Border
                {
                    [!Border.BackgroundProperty] = tap[!BackgroundProperty],
                    [!Border.BorderBrushProperty] = tap[!BorderBrushProperty],
                    [!Border.BorderThicknessProperty] = tap[!BorderThicknessProperty],
                    [!Border.CornerRadiusProperty] = tap[!CornerRadiusProperty],
                    [!RenderTransformProperty] = tap[!SunkProperty],
                    Child = tap._face,
                };
            });
            HorizontalContentAlignment = HorizontalAlignment.Center;
            VerticalContentAlignment = VerticalAlignment.Center;
            Background = Brushes.Transparent;   // the whole area takes the finger
        }

        /// <summary>It stands out now (Cut.Raised), as everything with the selection's color does until a finger is on it.</summary>
        private static readonly StyledProperty<bool> RaisedProperty = AvaloniaProperty.Register<Tap, bool>("Raised");
        // Where it is while a finger is on it: one lower. A phone has no pointer that could lift it before.
        private static readonly StyledProperty<ITransform?> SunkProperty = AvaloniaProperty.Register<Tap, ITransform?>("Sunk");
        private static readonly ITransform OneLower = new ImmutableTransform(Matrix.CreateTranslation(0, 1));
        private bool _stands;

        /// <summary>Its color at rest and while a finger is on it. One that <paramref name="stands"/> has raised edges at rest.</summary>
        internal void Colors(IBrush? rest, IBrush? down, bool stands = false)
        {
            (_rest, _down, _stands) = (rest ?? Brushes.Transparent, down, stands);
            Paint();
        }

        private void Paint()
        {
            bool isHeld = IsPressed || IsMarked;
            Background = _down != null && isHeld ? _down : _rest;
            SetValue(RaisedProperty, _stands && !isHeld && IsEffectivelyEnabled);
            SetValue(SunkProperty, IsPressed && Look is { Theme: not "98SE" } ? OneLower : null);
            ShowOff();
        }

        private void ShowOff()
        {
            if (_face == null || Look == null) return;
            bool isOff = !IsEffectivelyEnabled && IsFace(Background);
            if (isOff && _off == null) _face.Children.Insert(0, _off = new Grain(Look));
            else if (!isOff && _off != null) { _face.Children.Remove(_off); _off = null; }
        }

        /// <summary>Keeps the color of a pressed button, while its menu is open.</summary>
        internal bool IsMarked { get; set { field = value; Paint(); } }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsPressedProperty && _down != null) Paint();
            if (change.Property != IsEffectivelyEnabledProperty) return;
            Opacity = IsEffectivelyEnabled ? 1 : Faded;
            if (_rest == null) ShowOff(); else Paint();
        }

        /// <summary>How much is left of what can't be tapped.</summary>
        internal const double Faded = 0.45;
    }

    /// <summary>Makes the app's controls in one theme and one language. After a change of either, a new
    /// one builds the screens again. The app's own half has its name and icon, and the names of a few words and colors.</summary>
    internal sealed partial class Kit(Palette palette, Words words, Ink? ink = null)
    {
        internal static readonly FontFamily Sans = new("avares://KillerNotes.Screens/Assets/KillerSansUI-Regular.ttf#Killer Sans UI, $Default");
        private static readonly FontFamily Lacquer = new("avares://KillerNotes.Screens/Assets/Lacquer-Regular.ttf#Lacquer, $Default");
        private static readonly FontFamily Punktype = new("avares://KillerNotes.Screens/Assets/Punktype.ttf#Punktype, $Default");

        /// <summary>The smallest thing a finger is asked to hit.</summary>
        internal const double Finger = 48;

        internal Palette P { get; } = palette;
        internal Words W { get; } = words;

        /// <summary>What makes the controls on a pane, the app's main page. It is this one, except in a theme whose panes have
        /// colors of their own.</summary>
        internal Kit Pane => _pane ??= ReferenceEquals(P.Pane, P) ? this : new(P.Pane, W, ink) { Failed = Failed, Told = Told };
        private Kit? _pane;

        /// <summary>What a page, the panel or a card stands on: the theme's color, with its ink if it has any.</summary>
        internal IBrush Ground(string name) => ink?[name] ?? P[name];
        internal bool HasInk => ink != null;

        internal TextBlock Text(string text, double size = 16, string color = "TextBrush", TextWrapping wrap = TextWrapping.Wrap) => new()
        {
            Text = text,
            FontSize = size,
            Foreground = P.Flat(color),
            TextWrapping = wrap,
            TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // Whether the theme on the screen has the Killer icons, and whether it is dark and they are silver. 98SE keeps the line icons.
        private static bool _own, _silver;
        private readonly bool _hasOwn = _own = palette.Theme != "98SE", _hasSilver = _silver = palette.Color("TextBrush") is var ink && ink.R + ink.G + ink.B >= 384;

        /// <summary>An icon by the name the screens use for it, or by a Killer icon's own name (KillerIcon.cs). A Killer icon has its own
        /// colors, so <paramref name="color"/> is that of a mark and of 98SE's icons.</summary>
        internal Control Icon(string name, double size = 20, string color = "TextBrush") => Icon(name, size, P.Flat(color), _hasOwn, _hasSilver, null);

        internal static Control Icon(string name, double size, IBrush brush) => Icon(name, size, brush, _own, _silver, null);

        /// <summary>The same with a color that says something, such as the one that was picked. The outline keeps its own.</summary>
        internal Control Icon(string name, double size, string color, IBrush body) => Icon(name, size, P.Flat(color), _hasOwn, _hasSilver, body);

        private static Control Icon(string name, double size, IBrush brush, bool own, bool silver, IBrush? body)
        {
            Control icon = own && KillerIcon.Make(name, size, body, silver) is { } killer ? killer : new Viewbox
            {
                Width = size,
                Height = size,
                Child = new Canvas
                {
                    Width = 24,
                    Height = 24,
                    Children = { new Avalonia.Controls.Shapes.Path { Data = Icons.Get(name), Stroke = brush, StrokeThickness = Dots.Contains(name) ? 2 : 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round } },
                },
            };
            if (!Directions.Contains(name)) icon.FlowDirection = FlowDirection.LeftToRight;
            return icon;
        }

        internal Tap Button(Control content, string name, Action action, double size = Finger)
        {
            var tap = new Tap { Look = P, Content = content, MinWidth = size, MinHeight = size };
            tap.Colors(null, Held);
            // What a tap does can fail, as on a full disk, and nothing above this would catch it.
            tap.Click += (_, _) => Try(action);
            AutomationProperties.SetName(tap, name);
            return tap;
        }

        private void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) when (Failed != null && ex is not OutOfMemoryException) { Failed(ex); }
        }

        /// <summary>Hears what went wrong in a button.</summary>
        internal Action<Exception>? Failed { get; init; }

        /// <summary>Whether a choice is on, for a screen reader. Everybody else sees it by its color.</summary>
        internal void SayOn(Control control, bool isOn) => AutomationProperties.SetItemStatus(control, isOn ? W[ChosenWord] : "");

        /// <summary>The name of the chosen one, for a screen reader. Android gets only a control's name from Avalonia 12.2,
        /// so it has to be said there.</summary>
        internal string Chosen(string name) => name + ", " + W[ChosenWord];

        internal Tap IconButton(string icon, string name, Action action, double size = 20, double touch = Finger, string color = "TextBrush") =>
            Button(Icon(icon, size, color), name, action, touch);

        // An icon that says it alone, or one with words where it would leave somebody guessing. A screen reader
        // always gets the words. Words that are too long for the button take a second line.
        private Control Face(string icon, string text, double size, string color, bool words)
        {
            if (!words) return Icon(icon, 21, color);
            var said = Text(text, size, color);
            Grid.SetColumn(said, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Children = { Icon(icon, 18, color), said } };
        }

        /// <summary>Something to do, in a button without a face of its own.</summary>
        internal Tap Act(string icon, string text, Action action, string color = "PrimaryBrush", bool words = false)
        {
            var tap = Button(Face(icon, text, 16, color, words), text, action);
            tap.Padding = new(14, 0);
            if (!words) SaysItself(tap, text);
            return tap;
        }

        /// <summary>The answer that destroys something: its icon in red. Dialogs.Apart puts it alone on its side.</summary>
        internal Tap Danger(string icon, string text, Action action)
        {
            var red = new ImmutableSolidColorBrush(P.DangerWords);
            var tap = Button(Icon(icon, 21, red, _hasOwn, _hasSilver, red), text, action);
            tap.Padding = new(14, 0);
            SaysItself(tap, text);
            return tap;
        }

        // Holding an icon shows its word. The finger going up afterwards is not a tap.
        private void SaysItself(Tap tap, string word)
        {
            bool held = false;
            tap.AddHandler(InputElement.PointerPressedEvent, (_, _) => held = false, RoutingStrategies.Tunnel, true);
            tap.AddHandler(InputElement.HoldingEvent, (_, e) =>
            {
                if (e.HoldingState != HoldingState.Started || Told == null) return;
                held = true;
                Told(word);
            });
            tap.AddHandler(InputElement.PointerReleasedEvent, (_, e) => { if (held) { e.Handled = true; e.Pointer.Capture(null); } }, RoutingStrategies.Tunnel, true);
        }

        /// <summary>Shows the word of an icon that is held.</summary>
        internal Action<string>? Told { get; init; }

        internal Tap Primary(string icon, string text, Action action, bool words = false)
        {
            var tap = Button(Face(icon, text, 17, OnPrimary, words), text, action);
            tap.MinHeight = 50;
            tap.HorizontalAlignment = HorizontalAlignment.Stretch;
            MakePrimary(tap);
            return tap;
        }

        // Trash Polka buttons never have a solid face. They are outlined and fill while pressed.
        internal bool IsOutlined => P.Theme == "TrashPolka";

        /// <summary>The name of the color for what is on a primary button.</summary>
        internal string OnPrimary => IsOutlined ? "TextBrush" : OnPicked;

        internal void MakePrimary(Tap tap)
        {
            if (IsOutlined)
            {
                tap.BorderBrush = P["PrimaryBrush"];
                tap.BorderThickness = new(1);
                tap.Colors(ink?[Ink.Button] ?? P["BackgroundBrush"], Picked);
            }
            else MakePicked(tap);
        }

        // 98SE keeps its flat accent.
        private bool IsClassic => P.Theme == "98SE";

        /// <summary>What fills a main button and everything that is picked, on or selected, and the name of the color for what is on it.</summary>
        internal IBrush Picked => IsClassic ? P.Fill : P["SelectionBg"];
        internal string OnPicked => IsClassic ? "OnPrimaryBrush" : "SelectionFg";

        internal void MakePicked(Tap tap) => tap.Colors(Picked, Pressed(Picked), stands: !IsClassic);

        /// <summary>An icon of the rail, or any other, whose panel is <paramref name="isOpen"/>: it has the selection's color until it closes.</summary>
        internal void ShowOpen(Tap tap, string icon, double size, bool isOpen)
        {
            if (isOpen) MakePicked(tap); else tap.Colors(null, Held);
            tap.Content = Icon(icon, size, isOpen ? OnPicked : "TextBrush");
            SayOn(tap, isOpen);
        }

        /// <summary>A little of the text color over whatever is behind, which shows in every theme.</summary>
        internal IBrush Veil(double strength) => new ImmutableSolidColorBrush(P.Color("TextBrush"), strength);

        /// <summary>A button without a face while a finger is on it.</summary>
        internal IBrush Held => Over(P.Color("TextBrush"), 0.14);

        /// <summary>That much of a color over what buttons stand on, as one clean color: through a see-through one the film grain of the
        /// page would show. It is mixed with the ground nearest to the text, so it can be told from every other one too.</summary>
        internal IBrush Over(Color color, double strength)
        {
            if (P.GrainOpacity <= 0) return new ImmutableSolidColorBrush(color, strength);
            var text = P.Color("TextBrush");
            var ground = new[] { "BackgroundBrush", "PaneBrush", "MenuBackgroundBrush" }.Select(P.Color).MinBy(one => Palette.Contrast(one, text));
            byte Part(byte from, byte to) => (byte)Math.Round(from + (to - from) * strength);
            return new ImmutableSolidColorBrush(Color.FromRgb(Part(ground.R, color.R), Part(ground.G, color.G), Part(ground.B, color.B)));
        }

        /// <summary>The round corners that 98SE keeps. In the other themes every corner is square.</summary>
        internal CornerRadius Round(double radius) => IsClassic ? new(radius) : default;

        /// <summary>Only words: an address, or a choice that has no picture of its own.</summary>
        internal Tap TextButton(string text, Action action, string color = "PrimaryBrush")
        {
            var tap = Button(Text(text, 16, color), text, action);
            tap.Padding = new(14, 0);
            return tap;
        }

        /// <summary>One of several choices that are all in sight. Solid while it is chosen, in a color of its own
        /// if it has one.</summary>
        internal ToggleButton Chip(string text, bool isOn, Action action, string? icon = null, string? heard = null, Color? color = null)
        {
            string ink = isOn && color == null ? "SelectionFg" : "TextBrush";
            IBrush edge = color is { } own ? new ImmutableSolidColorBrush(own) : isOn ? P["SelectionBg"] : P["InputBorderBrush"];
            var words = Text(text, 15, wrap: TextWrapping.NoWrap);
            if (isOn) words.Foreground = color is { } fill ? new ImmutableSolidColorBrush(Palette.On(fill)) : P.Flat("SelectionFg");
            var chip = new ToggleButton
            {
                IsChecked = isOn, MinHeight = 42, MinWidth = 42, Padding = new(13, 0), BorderThickness = new(1), BorderBrush = edge,
                Background = !isOn ? Brushes.Transparent : color == null ? P["SelectionBg"] : edge,
                Content = icon == null ? words : text.Length == 0 ? Icon(icon, 20, ink) : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { Icon(icon, icon == "x" ? 13 : 17, ink), words } },
                Template = new FuncControlTemplate<ToggleButton>((chip, _) => new Border
                {
                    [!Border.BackgroundProperty] = chip[!TemplatedControl.BackgroundProperty],
                    [!Border.BorderBrushProperty] = chip[!TemplatedControl.BorderBrushProperty],
                    [!Border.BorderThicknessProperty] = chip[!TemplatedControl.BorderThicknessProperty],
                    [!Border.PaddingProperty] = chip[!TemplatedControl.PaddingProperty],
                    Child = new ContentPresenter { [!ContentPresenter.ContentProperty] = chip[!ContentControl.ContentProperty], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                }),
            };
            chip.Click += (_, _) => Try(action);
            AutomationProperties.SetName(chip, heard ?? text);
            return chip;
        }

        internal IBrush Pressed(Color color) => new ImmutableSolidColorBrush(Pressed(color, IsPale(color)));

        private static bool IsPale(Color color) => Palette.Luminance(color) > 0.5;

        // A pale one gets darker and a dark one lighter. Ink gets paler, never darker.
        private Color Pressed(Color color, bool isPale) =>
            P.HasInk ? new Color(color.A, (byte)((color.R + 255) / 2), (byte)((color.G + 255) / 2), (byte)((color.B + 255) / 2))
            : isPale
            ? new Color(color.A, (byte)(color.R * 0.8), (byte)(color.G * 0.8), (byte)(color.B * 0.8))
            : new Color(color.A, (byte)(color.R + (255 - color.R) / 5), (byte)(color.G + (255 - color.G) / 5), (byte)(color.B + (255 - color.B) / 5));

        /// <summary>The same for a color that runs into another. The first one says which way all of it goes, or it would run the other way round.</summary>
        internal IBrush Pressed(IBrush brush) => brush switch
        {
            ILinearGradientBrush { GradientStops: { Count: > 0 } stops } run => new ImmutableLinearGradientBrush([.. stops.Select(s => new ImmutableGradientStop(s.Offset, Pressed(s.Color, IsPale(stops[0].Color))))], startPoint: run.StartPoint, endPoint: run.EndPoint),
            ISolidColorBrush flat => Pressed(flat.Color),
            _ => brush,
        };

        /// <summary>A text box without any frame of its own.</summary>
        internal TextBox Box(string placeholder, double size = 16)
        {
            var box = new TextBox
            {
                PlaceholderText = placeholder,
                PlaceholderForeground = P.Flat("DimTextBrush"),
                Background = Brushes.Transparent,
                BorderThickness = default,
                Padding = default,
                MinHeight = 0,
                FontSize = size,
                Foreground = P.Flat("TextBrush"),
                CaretBrush = P.Flat("PrimaryBrush"),
                SelectionBrush = new ImmutableSolidColorBrush(P.FillColor, P.HasInk ? 0.6 : 0.35),
                VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(box, placeholder);
            return box;
        }

        /// <summary>A text box in the recessed field the app uses, with things beside it.</summary>
        internal Border Field(TextBox box, Control? after = null, Control? before = null, double height = 50)
        {
            var row = new DockPanel();
            if (before != null) { before.Margin = new(0, 0, 10, 0); DockPanel.SetDock(before, Dock.Left); row.Children.Add(before); }
            if (after != null) { DockPanel.SetDock(after, Dock.Right); row.Children.Add(after); }
            row.Children.Add(box);
            double end = after == null ? 12 : 0;
            var off = new Grain(P) { Margin = new(-12, 0, -end, 0) };
            var field = new Border
            {
                Child = new Panel { Children = { off, row } },
                MinHeight = height,
                Padding = new(12, 0, end, 0),
                Background = P[FieldBrush],
                BorderBrush = P["InputBorderBrush"],
                BorderThickness = new(1),
            };
            // The text box fades by itself, so only what is behind it is left to fade.
            off.Opacity = Tap.Faded;
            void Show()
            {
                bool isOff = off.IsVisible = !box.IsEffectivelyEnabled && !IsClassic;
                field.Background = isOff ? new ImmutableSolidColorBrush(P.Color(FieldBrush), Tap.Faded) : P[FieldBrush];
            }
            box.PropertyChanged += (_, e) => { if (e.Property == InputElement.IsEffectivelyEnabledProperty) Show(); };
            Show();
            box.GotFocus += (_, _) => field.BorderBrush = P["PrimaryBrush"];
            box.LostFocus += (_, _) => field.BorderBrush = P["InputBorderBrush"];
            // Anywhere in the field is the text box.
            field.Tapped += (_, _) => box.Focus();
            return field;
        }

        /// <summary>A password field with the eye that shows what was typed.</summary>
        internal (Border Field, TextBox Box) Password(string name)
        {
            var box = Box(name);
            box.PasswordChar = '•';
            TextInputOptions.SetContentType(box, TextInputContentType.Password);
            TextInputOptions.SetIsSensitive(box, true);
            Tap eye = null!;
            eye = IconButton("eye", W[ShowWord], () =>
            {
                box.RevealPassword = !box.RevealPassword;
                eye.Content = Icon(box.RevealPassword ? "eyeoff" : "eye", 20, "DimTextBrush");
                AutomationProperties.SetName(eye, W[box.RevealPassword ? HideWord : ShowWord]);
            }, color: "DimTextBrush");
            return (Field(box, eye), box);
        }

        internal Control Switch(bool on, string name, Action<bool> changed)
        {
            Avalonia.Controls.Shapes.Shape knob = IsClassic ? new Ellipse() : new Rectangle();
            var off = new Grain(P);
            var track = new Border { Width = 44, Height = 24, CornerRadius = Round(12), BorderThickness = new(2), Child = new Panel { Children = { off, knob } }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var toggle = new ToggleButton
            {
                IsChecked = on,
                MinWidth = Finger,
                MinHeight = Finger,
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Template = new FuncControlTemplate<ToggleButton>((_, _) => new Panel { Background = Brushes.Transparent, Children = { track } }),
            };
            void Draw()
            {
                bool isOn = toggle.IsChecked == true;
                track.Background = isOn ? Picked : Brushes.Transparent;
                track.BorderBrush = !isOn ? P.Flat("DimTextBrush") : IsClassic ? P["PrimaryBrush"] : Picked;
                off.IsVisible = isOn && !toggle.IsEffectivelyEnabled;   // it fades by itself
                knob.Width = knob.Height = isOn ? 16 : 12;
                knob.Fill = P.Flat(isOn ? OnPicked : "DimTextBrush");
                knob.HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                knob.Margin = new(isOn ? 2 : 3);
            }
            toggle.IsCheckedChanged += (_, _) => { Draw(); Try(() => changed(toggle.IsChecked == true)); };
            toggle.PropertyChanged += (_, e) => { if (e.Property == InputElement.IsEffectivelyEnabledProperty) Draw(); };
            AutomationProperties.SetName(toggle, name);
            Draw();
            return toggle;
        }

        internal const double CardPadding = 14;

        /// <summary>What a card casts on the screen behind it. Nothing in 98SE, as on the desktop.</summary>
        internal BoxShadows Lift(string shadow) => P.Theme == "98SE" ? default : BoxShadows.Parse(shadow);

        /// <summary>The card that menus and questions are on.</summary>
        internal Border Card(Control content)
        {
            var card = new Surface
            {
                Child = content,
                Background = Ground("MenuBackgroundBrush"),
                BorderBrush = P["MenuBorderBrush"],
                BorderThickness = new(1),
                BoxShadow = Lift("0 8 28 0 #B0000000"),
                Padding = new(CardPadding),
                MaxWidth = 420,
            };
            card.Cover(P, card: true);
            if (P.Theme != "98SE") card.Raise(P["MenuBackgroundBrush"]);
            return card;
        }

        /// <summary>One row of a list to choose from.</summary>
        internal Tap Row(string text, Action action, string? icon = null, bool isChosen = false, string? hint = null, Control? before = null, Control? after = null)
        {
            var line = new DockPanel();
            // The tick has its own place at the start, kept free in every row, so the words never move.
            // Where a row has an icon, the tick takes the icon's place.
            var front = new Border { Width = 22, Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = isChosen ? Icon("tick", 18, "PrimaryBrush") : icon == null ? null : Icon(icon, 20) };
            DockPanel.SetDock(front, Dock.Left);
            line.Children.Add(front);
            if (before != null) { before.Margin = new(0, 0, 12, 0); before.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(before, Dock.Left); line.Children.Add(before); }
            if (after != null) { after.Margin = new(12, 0, 0, 0); after.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(after, Dock.Right); line.Children.Add(after); }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(text) } };
            if (hint != null) words.Children.Add(Text(hint, 12.5, "DimTextBrush"));
            line.Children.Add(words);
            var row = Button(line, isChosen ? Chosen(text) : text, action);
            SayOn(row, isChosen);
            Stretch(row);
            return row;
        }

        internal static void Stretch(Tap row)
        {
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            row.Padding = new(8, 4);
        }

        internal static void Focus(Control control) => Avalonia.Threading.Dispatcher.UIThread.Post(() => control.Focus(), Avalonia.Threading.DispatcherPriority.Input);
    }
}
