using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Windowing;

namespace KillerNotes.Controls.Dictation
{
    // The pad opens small and grows with its text, until it is as high as the screen. Once somebody gave it a size, that
    // one counts, also the next time.
    internal sealed partial class DictationWindow
    {
        private const string SizeSetting = "DictationSize";
        private const double WaveMost = 140;   // the waveform's row, with the space under it

        // Every height that was asked for here. A window can report one of them late.
        private readonly List<double> _asked = [];
        private double _startWidth;
        private Size? _ownSize;

        /// <summary>Call it before the pad is scaled: what is remembered is its size at 100%.</summary>
        private void TakeOwnSize()
        {
            var parts = (App.GetSetting(SizeSetting) ?? "").Split(',');
            if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)) return;
            (Width, Height) = (Math.Max(MinWidth, width), Math.Max(MinHeight, height));
            _ownSize = new Size(Width, Height);
            Loaded += (_, _) => ToScreen();
        }

        private void WatchSize()
        {
            // What opening does to the size is nobody's choice.
            Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(() => { _startWidth = ActualWidth; _asked.Add(ActualHeight); }), DispatcherPriority.ContextIdle);
            SizeChanged += (_, e) =>
            {
                if (_asked.Count == 0 || WindowState != WindowState.Normal || _closeFaded) return;
                if (_ownSize == null && Math.Abs(e.NewSize.Width - _startWidth) < 2 && _asked.Exists(h => Math.Abs(h - e.NewSize.Height) < 2)) return;
                double drawn = DialogScale.Drawn(this);
                _ownSize = new Size(e.NewSize.Width / drawn, e.NewSize.Height / drawn);
            };
            Closed += (_, _) =>
            {
                if (_ownSize is { } size) App.SetSetting(SizeSetting, string.Format(CultureInfo.InvariantCulture, "{0:0.#},{1:0.#}", size.Width, size.Height));
            };
        }

        /// <summary>Makes room for the text that is in the box now.</summary>
        private void Grow()
        {
            if (_ownSize != null || _asked.Count == 0 || WindowState != WindowState.Normal) return;
            double room = WorkAreaFit.Room(this)?.Height ?? SystemParameters.WorkArea.Height;
            if (ActualHeight >= room - 1) return;
            var text = new TextBlock { Text = _transcript.Text, TextWrapping = TextWrapping.Wrap, FontFamily = _transcript.FontFamily, FontSize = _transcript.FontSize };
            text.Measure(new Size(Math.Max(1, _transcript.ActualWidth - 28), double.PositiveInfinity));
            double more = text.DesiredSize.Height + 20 - _transcript.ActualHeight;
            if (more <= 0) return;
            // The waveform shares what a higher window gets, until it has its full height.
            Ask(Math.Min(room, ActualHeight + (more + Math.Max(0, WaveMost - _body.RowDefinitions[1].ActualHeight)) * DialogScale.Drawn(this)));
        }

        /// <summary>The text is gone, and the room for it too.</summary>
        private void Shrink()
        {
            if (_ownSize == null && _asked.Count > 1 && WindowState == WindowState.Normal) Ask(_asked[0]);
        }

        private void Ask(double height)
        {
            _asked.Add(height);
            Height = height;
            // It grows downward, so it is brought back onto its screen once it has its new height.
            Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded && !_closeFaded) ToScreen(); }), DispatcherPriority.Background);
        }

        private void ToScreen()
        {
#if NET48
            WorkAreaFit.Fit(this, keepMargin: false);
#else
            // The kit only brings back a window that is out of reach, not one that hangs over the edge.
            var screens = WorkAreaFit.Monitors(this);
            var on = screens.FirstOrDefault(s => s.Bounds.Contains(Position));
            if (on.Scale <= 0) return;
            int high = (int)Math.Ceiling(Height * on.Scale);
            if (Position.Y + high > on.Work.Bottom) Position = new(Position.X, Math.Max(on.Work.Y, on.Work.Bottom - high));
#endif
        }
    }
}
