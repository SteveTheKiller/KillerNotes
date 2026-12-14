using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace KillerNotes.Surface
{
    /// <summary>
    /// Line numbers: one for each line of the note however often it wraps, each line of a list, each picture
    /// and each whole table. Like everything else here, only those on the screen are ever laid out.
    /// </summary>
    internal sealed partial class NoteSurface
    {
        private static readonly FontFamily Digits = new("Consolas, monospace");
        private const double NumberGap = 8;

        private readonly Dictionary<int, TextLayout> _numbers = [];
        private int[] _linesBefore = [0];   // how many lines with a number come before each element
        private double _numberWidth;        // what they take from the room for the text

        /// <summary>The color of the line numbers, or null for none.</summary>
        internal IBrush? LineNumbers
        {
            get => _lineNumbers;
            set
            {
                if (ReferenceEquals(value, _lineNumbers)) return;
                _lineNumbers = value;
                LayOutAgain();
            }
        }

        private IBrush? _lineNumbers;

        // They are on the side where the app starts its lines.
        private bool NumbersAtRight => FlowDirection == FlowDirection.RightToLeft;
        internal double Left => Page.Left + (NumbersAtRight ? 0 : _numberWidth);
        internal double Right => Page.Right + (NumbersAtRight ? _numberWidth : 0);

        private TextLayout Number(int number)
        {
            if (_numbers.TryGetValue(number, out var known)) return known;
            if (_numbers.Count > 500) _numbers.Clear();
            return _numbers[number] = new TextLayout(number.ToString(CultureInfo.InvariantCulture), new Typeface(Digits), Math.Round(FontSize * 0.75), _lineNumbers);
        }

        /// <summary>Counts the lines. True when the text has to be laid out again, because the numbers need
        /// more room or less than they did.</summary>
        private bool CountLines()
        {
            var nodes = _shown.Children;
            if (_linesBefore.Length != nodes.Count + 1) _linesBefore = new int[nodes.Count + 1];
            for (int i = 0; i < nodes.Count; i++) _linesBefore[i + 1] = _linesBefore[i] + BlockLayout.LinesIn(nodes[i]);
            double was = _numberWidth;
            // Room for two digits from the start, so that the tenth line moves nothing.
            int digits = Math.Max(2, _linesBefore[^1].ToString(CultureInfo.InvariantCulture).Length);
            // The empty edge of the page is there already, and the numbers may use most of it.
            _numberWidth = _lineNumbers == null ? 0 : Math.Ceiling(Math.Max(0, Number(8).WidthIncludingTrailingWhitespace * digits + NumberGap - Math.Max(0, (NumbersAtRight ? Page.Right : Page.Left) - 4)));
            return was != _numberWidth;
        }

        /// <summary>The numbers that show, with the height their lines stand on.</summary>
        internal IEnumerable<(int Number, double Baseline)> NumbersOnScreen()
        {
            if (_lineNumbers == null || _blocks.Count == 0) yield break;
            for (int i = ElementAt(_offset); i < _blocks.Count && _tops[i] - _offset <= _viewport.Height; i++)
                for (int line = 0; line < _blocks[i].Lines.Count; line++)
                {
                    double baseline = _tops[i] - _offset + _blocks[i].Lines[line];
                    if (baseline > 0 && baseline < _viewport.Height + FontSize) yield return (_linesBefore[i] + line + 1, baseline);
                }
        }

        private void DrawNumbers(DrawingContext context)
        {
            double edge = NumbersAtRight ? _viewport.Width - Right + NumberGap : Left - NumberGap;
            foreach (var (number, baseline) in NumbersOnScreen())
            {
                var text = Number(number);
                text.Draw(context, new(NumbersAtRight ? edge : edge - text.WidthIncludingTrailingWhitespace, baseline - text.Baseline));
            }
        }
    }
}
