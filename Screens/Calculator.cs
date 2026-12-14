using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The Killculator below the note, in the place of the on-screen keyboard, so the number is
    /// seen going into the note. The arithmetic is the Windows app's own (Services/CalcEngine.cs).</summary>
    internal sealed class Calculator : Grained
    {
        // The face, what the engine calls it, and the text that names it. Digits name themselves.
        private static readonly (string Face, string Token, string? Name)[] Keypad =
        [
            ("C", "clear", "KS_CalcClear"), ("±", "neg", "Kalc_Negate"), ("%", "pct", "Kalc_Percent"), ("÷", "div", "Kalc_Divide"),
            ("7", "7", null), ("8", "8", null), ("9", "9", null), ("×", "mul", "Kalc_Multiply"),
            ("4", "4", null), ("5", "5", null), ("6", "6", null), ("−", "sub", "Kalc_Subtract"),
            ("1", "1", null), ("2", "2", null), ("3", "3", null), ("+", "add", "Kalc_Add"),
            ("0", "0", null), (".", "dot", "Kalc_Decimal"), ("", "back", "Kalc_Backspace"), ("=", "eq", "Kalc_Equals"),
        ];

        private readonly AppView _app;
        private readonly NotePane _pane;
        private readonly CalcEngine _engine;
        private readonly TextBlock _number, _line;
        private readonly UniformGrid _keys;
        private readonly Grid _all;
        private readonly Control _readout, _prints;

        internal Calculator(AppView app, NotePane pane, CalcEngine engine)
        {
            (_app, _pane, _engine) = (app, pane, engine);
            Background = K.Ground("BackgroundBrush");
            BorderBrush = K.P["MenuBorderBrush"];
            BorderThickness = new(0, 1, 0, 0);
            Cover(K);
            Focusable = true;
            FocusAdorner = null;
            // Numbers and their keys read from left to right in every language.
            FlowDirection = FlowDirection.LeftToRight;
            AutomationProperties.SetName(this, W.Name("TT_CalcRail"));

            _line = K.Text("", 13, "DimTextBrush", TextWrapping.NoWrap);
            _line.TextTrimming = TextTrimming.PrefixCharacterEllipsis;   // the end is what is being worked on
            _line.HorizontalAlignment = HorizontalAlignment.Right;
            _line.MinHeight = 18;
            AutomationProperties.SetLiveSetting(_line, AutomationLiveSetting.Polite);
            _number = K.Text("0", 30, wrap: TextWrapping.NoWrap);
            _number.HorizontalAlignment = HorizontalAlignment.Right;
            AutomationProperties.SetLiveSetting(_number, AutomationLiveSetting.Polite);
            _readout = new Border
            {
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _line, _number } },
                Background = K.P["TextFieldBrush"], BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1),
                CornerRadius = K.P.Corner("PanelCornerRadius"), Padding = new(14, 4), Margin = new(3),
            };

            _keys = new UniformGrid { Rows = 5, Columns = 4 };
            foreach (var (face, token, name) in Keypad) _keys.Children.Add(KeyFor(face, token, name == null ? face : W[name]));
            var prints = new UniformGrid { Columns = 2 };
            prints.Children.Add(Print("Btn_CalcPrintSum", () => Print(_engine.Display)));
            prints.Children.Add(Print("Btn_CalcPrintEq", () => Print(_engine.EquationText())));
            _prints = prints;
            _all = new Grid { Children = { _readout, _keys, _prints }, MaxWidth = 560 };
            Child = _all;
            Show();
        }

        private Kit K => _app.Kit;
        private Words W => _app.Kit.W;

        private Tap KeyFor(string face, string token, string name)
        {
            bool isOperator = token is "clear" or "div" or "mul" or "sub" or "add";
            string color = token == "eq" ? Accent : isOperator ? "PrimaryBrush" : "TextBrush";
            var tap = Face(token == "back" ? K.Icon("backspace", 21) : K.Text(face, 21, color, TextWrapping.NoWrap), name, () => Press(token));
            if (token == "eq") Outline(tap);
            else
            {
                tap.BorderBrush = K.P["InputBorderBrush"];
                tap.Colors(K.IsOutlined ? K.Ground("MenuBackgroundBrush") : K.P["SurfaceBrush"], new ImmutableSolidColorBrush(K.P.Color("PrimaryBrush"), 0.45));
            }
            return tap;
        }

        private Tap Print(string key, Action action)
        {
            var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { K.Icon("print", 16, Accent), K.Text(W[key], 15, Accent, TextWrapping.NoWrap) } };
            var tap = Face(face, W[key], action);
            Outline(tap);
            return tap;
        }

        private Tap Face(Control content, string name, Action action)
        {
            var tap = K.Button(content, name, action, 0);
            tap.Margin = new(3);
            tap.BorderThickness = new(1);
            tap.CornerRadius = K.P.Corner("PanelCornerRadius");
            tap.HorizontalAlignment = HorizontalAlignment.Stretch;
            tap.VerticalAlignment = VerticalAlignment.Stretch;
            tap.Focusable = false;   // the keys of a real keyboard stay with the calculator
            return tap;
        }

        private string Accent => K.IsOutlined ? "TextBrush" : "PrimaryBrush";

        private void Outline(Tap tap)
        {
            if (K.IsOutlined) { K.MakePrimary(tap); return; }
            tap.BorderBrush = K.P["PrimaryBrush"];
            tap.Colors(null, new ImmutableSolidColorBrush(K.P.Color("PrimaryBrush"), 0.45));
        }

        /// <summary>Takes a little more than half of the screen. Where that is not enough for five rows
        /// below a readout, as on a phone held sideways, the readout stands beside them.</summary>
        internal void Place(double height, double below)
        {
            bool isLow = height < 480;
            double key = isLow ? Math.Clamp((height * 0.66 - 12) / 5, 36, 48) : Math.Clamp((height * 0.55 - 136) / 5, 42, 58);
            _all.ColumnDefinitions = new(isLow ? "*,*" : "*");
            _all.RowDefinitions = new(isLow ? "*,Auto" : "Auto,Auto,Auto");
            _all.MaxWidth = isLow ? 760 : 560;
            _keys.Height = key * 5;
            _prints.Height = 46;
            Grid.SetColumn(_keys, isLow ? 1 : 0);
            Grid.SetRow(_keys, isLow ? 0 : 1);
            Grid.SetRowSpan(_keys, isLow ? 2 : 1);
            Grid.SetRow(_prints, isLow ? 1 : 2);
            Padding = new(6, 6, 6, 6 + below);
        }

        private void Press(string token)
        {
            _engine.Input(token);
            Show();
        }

        private void Show()
        {
            string number = _engine.Display, line = _engine.EquationText();
            _engine.ClearIfError();   // what is pressed next starts anew
            _number.Text = number;
            _line.Text = line == number ? "" : line;
        }

        private void Print(string text)
        {
            if (_pane.Current is not { } note) { _line.Text = W["St_CalcNoNote"]; return; }
            // Why such a note cannot be changed stands above it.
            if (!note.CanEdit || _pane.Editor is not { } editor || _engine.Display == "Error") return;
            editor.Insert(text);
            _line.Text = W["St_CalcPrinted"];
        }

        // ---- A real keyboard ----

        protected override void OnTextInput(TextInputEventArgs e)
        {
            base.OnTextInput(e);
            foreach (char typed in e.Text ?? "")
            {
                string? token = typed switch
                {
                    >= '0' and <= '9' => typed.ToString(),
                    '.' or ',' => "dot", '+' => "add", '-' => "sub", '*' or 'x' => "mul", '/' => "div", '%' => "pct", '=' => "eq", 'c' => "clear", 'n' => "neg",
                    _ => null,
                };
                if (token == null) continue;
                Press(token);
                e.Handled = true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.Key)
            {
                case Avalonia.Input.Key.Enter when e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift): Print(_engine.EquationText()); break;
                case Avalonia.Input.Key.Enter when e.KeyModifiers == KeyModifiers.Control: Print(_engine.Display); break;
                case Avalonia.Input.Key.Enter: Press("eq"); break;
                case Avalonia.Input.Key.Back: Press("back"); break;
                case Avalonia.Input.Key.Delete: Press("clear"); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
