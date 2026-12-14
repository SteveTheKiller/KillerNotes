using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using KillerNotes.Documents;
using KillerNotes.Services;
using NotePicture = KillerNotes.Documents.NotePicture;

namespace KillerNotes.Screens
{
    /// <summary>The microphone and the speaker.</summary>
    internal interface ISound
    {
        /// <summary>Asks the person for the microphone, when the system wants that.</summary>
        Task<bool> MayRecord();

        /// <summary>Hands over what the microphone hears as it goes, from a thread of its own: 16-bit
        /// samples, one channel, WavEdit.SampleRate a second. False when there is no microphone to be had.</summary>
        bool Record(Action<byte[]> heard);

        bool IsRecording { get; }

        /// <summary>Lets the microphone go. Everything that was heard has been handed over after this.</summary>
        void StopRecording();

        /// <summary>Plays a WAV from a place in it. Null when that cannot be done.</summary>
        IPlaying? Play(byte[] wav, int fromMs);

        /// <summary>Turns a recording made on Windows into a WAV. Null when it cannot be read.</summary>
        byte[]? ToWav(byte[] flac);
    }

    internal interface IPlaying
    {
        int PositionMs { get; }
        bool IsDone { get; }
        void Stop();
    }

    /// <summary>What has been heard so far. It is filled from the recorder's thread and looked at from the
    /// screen's.</summary>
    internal sealed class Take
    {
        private const int Part = WavEdit.SampleRate * 2 / 20;   // one bar of the waveform is 50 ms
        private readonly Lock _lock = new();
        private readonly MemoryStream _pcm = new();
        private readonly List<float> _peaks = [];
        private float _loudest;
        private int _inPart;

        internal void Add(byte[] heard)
        {
            lock (_lock)
            {
                _pcm.Write(heard);
                for (int at = 0; at + 1 < heard.Length; at += 2)
                {
                    _loudest = Math.Max(_loudest, Math.Abs((int)(short)(heard[at] | heard[at + 1] << 8)) / 32768f);
                    if ((_inPart += 2) < Part) continue;
                    _peaks.Add(_loudest);
                    (_loudest, _inPart) = (0, 0);
                }
            }
        }

        internal int Ms { get { lock (_lock) return (int)(_pcm.Length * 1000 / (WavEdit.SampleRate * 2)); } }

        internal float[] Peaks { get { lock (_lock) return [.. _peaks]; } }

        /// <summary>Null when it is too short to have anything in it.</summary>
        internal byte[]? ToWav()
        {
            lock (_lock) return _pcm.Length < WavEdit.SampleRate * 2 / 10 ? null : WavEdit.FromPcm(_pcm.ToArray());
        }
    }

    /// <summary>Plays one recording at a time, on the pad or in the note.</summary>
    internal sealed class Player(Host host)
    {
        private DispatcherTimer? _tick;
        private IPlaying? _playing;
        private byte[]? _wav;
        private int _at;

        /// <summary>It started, stopped or is somewhere else now.</summary>
        internal event Action? Moved;

        internal bool IsPlaying => _playing != null;

        /// <summary>This recording is the one that plays or is paused.</summary>
        internal bool Holds(byte[]? wav) => wav != null && ReferenceEquals(wav, _wav);

        internal int At => _playing?.PositionMs ?? _at;

        internal bool Play(byte[] wav, int fromMs)
        {
            Halt();
            (_wav, _at) = (wav, fromMs);
            _playing = host.Sound?.Play(wav, fromMs);
            if (_playing != null)
            {
                _tick ??= new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => Tick());
                _tick.Start();
            }
            Moved?.Invoke();
            return _playing != null;
        }

        /// <summary>Keeps the place, so that it can go on from there.</summary>
        internal void Pause()
        {
            if (_playing == null) return;
            _at = _playing.PositionMs;
            Halt();
            Moved?.Invoke();
        }

        internal void Stop()
        {
            if (_wav == null) return;
            Halt();
            (_wav, _at) = (null, 0);
            Moved?.Invoke();
        }

        private void Halt()
        {
            _tick?.Stop();
            _playing?.Stop();
            _playing = null;
        }

        private void Tick()
        {
            if (_playing?.IsDone == true) Stop(); else Moved?.Invoke();
        }
    }

    internal static class Sounds
    {
        /// <summary>A stored recording as something that can be played and cut, or null.</summary>
        internal static async Task<byte[]?> Open(Host host, Attachment recording)
        {
            try
            {
                return AudioCodec.Sniff(recording.Payload) == AudioCodec.Format.Flac
                    ? await Task.Run(() => PcmWave.Normalize(host.Sound?.ToWav(recording.Payload)))
                    : AudioCodec.ToPcm(recording.Payload);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); return null; }
        }

        // ---- The picture of a recording in a note ----

        private const double High = 36, WaveWide = 140, WaveHigh = 24, Detail = 3;

        /// <summary>How much of the picture from its start is the arrow, in parts of its height.</summary>
        internal const double ArrowPart = 1.2;

        /// <summary>What stands for a recording in the note: an arrow, its waveform and its length. Programs
        /// that cannot play it show just this. The Windows app puts a player in its place.</summary>
        internal static NoteNode Picture(Kit k, byte[] wav, Attachment recording)
        {
            var length = new FormattedText(DurationText.Format(recording.DurationMs), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Kit.Sans), 13, k.P.Flat("MutedTextBrush"));
            double wide = Math.Ceiling(36 + WaveWide + 9 + length.Width + 11);
            using var picture = new RenderTargetBitmap(new PixelSize((int)(wide * Detail), (int)(High * Detail)), new Vector(96 * Detail, 96 * Detail));
            using (var draw = picture.CreateDrawingContext())
            {
                var ink = k.P.Flat("OutlineBtnBrush");
                double corner = k.P.Corner().TopLeft;
                draw.DrawRectangle(k.P.Flat("PaneBrush"), new Pen(ink), new Rect(0.5, 0.5, wide - 1, High - 1), corner, corner);
                draw.DrawGeometry(ink, new Pen(ink, 1.2, lineJoin: PenLineJoin.Round), StreamGeometry.Parse("M13,11 L24,18 L13,25 Z"));
                SoundView.Draw(draw, new(36, (High - WaveHigh) / 2, WaveWide, WaveHigh), WavEdit.Envelope(wav, 70), k, -1);
                draw.DrawText(length, new(36 + WaveWide + 9, (High - length.Height) / 2));
            }
            return NoteNode.Image(new NotePicture(SketchShapes.Png(picture), "png"))
                .With("Width", wide.ToString(CultureInfo.InvariantCulture)).With("Height", High.ToString(CultureInfo.InvariantCulture)).With("Stretch", "Uniform")
                .With("ToolTip", Attachments.Marker(recording.Kind, recording.Hash));
        }
    }

    /// <summary>The waveform on the pad. Touching it goes to that place in the recording.</summary>
    internal sealed class SoundView : Control
    {
        private readonly Kit _kit;

        internal SoundView(Kit kit)
        {
            _kit = kit;
            FlowDirection = FlowDirection.LeftToRight;
            Focusable = true;
            AutomationProperties.SetName(this, kit.W["KS_DictationSeek"]);
        }

        internal float[] Peaks { get; set { field = value; InvalidateVisual(); } } = [];

        /// <summary>Where the recording is, from 0 to 1, or less than 0 for nowhere.</summary>
        internal double Progress { get; set { field = value; InvalidateVisual(); } } = -1;

        /// <summary>Where it has been sliced, from 0 to 1, in order.</summary>
        internal List<double> Cuts { get; } = [];

        internal event Action<double>? Sought;

        /// <summary>The finger that moved along the waveform has been lifted.</summary>
        internal event Action? Let;

        /// <summary>The piece between two slices that the playhead is in.</summary>
        internal (double From, double To) Piece()
        {
            double at = Math.Max(0, Progress);
            return (Cuts.LastOrDefault(c => c <= at), Cuts.FirstOrDefault(c => c > at, 1));
        }

        internal bool Cut()
        {
            if (Progress is <= 0.001 or >= 0.999 || Cuts.Any(c => Math.Abs(c - Progress) < 0.002)) return false;
            Cuts.Add(Progress);
            Cuts.Sort();
            InvalidateVisual();
            return true;
        }

        private bool _held;

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            _held = true;
            e.Pointer.Capture(this);
            Go(e);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_held) Go(e);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_held) return;
            _held = false;
            Let?.Invoke();
        }

        private void Go(PointerEventArgs e)
        {
            e.Handled = true;
            if (Bounds.Width > 0) Sought?.Invoke(Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1));
        }

        public override void Render(DrawingContext context)
        {
            var all = new Rect(Bounds.Size);
            context.FillRectangle(Brushes.Transparent, all);   // the whole area takes the finger
            if (Cuts.Count > 0)
            {
                var (from, to) = Piece();
                context.FillRectangle(new ImmutableSolidColorBrush(_kit.P.Color("OutlineBtnBrush"), 0.18), new Rect(from * all.Width, 0, Math.Max(1, (to - from) * all.Width), all.Height));
            }
            Draw(context, all, Peaks, _kit, Progress, bar: 3, gap: 2);
            var slice = new Pen(_kit.P.Flat("TextBrush"), 1.5, new DashStyle([3, 3], 0));
            foreach (double cut in Cuts) context.DrawLine(slice, new(cut * all.Width, 0), new(cut * all.Width, all.Height));
            if (Progress >= 0) context.FillRectangle(_kit.P.Flat("TextBrush"), new Rect(Math.Clamp(Progress * all.Width - 1, 0, Math.Max(0, all.Width - 2)), 0, 2, all.Height));
        }

        /// <summary>The bars, each with a lighter middle, as in the Windows app. A number of columns that
        /// follows only from the width keeps a growing take from jumping about.</summary>
        internal static void Draw(DrawingContext context, Rect place, float[] peaks, Kit k, double progress, double bar = 2, double gap = 1)
        {
            var color = k.P.Color("OutlineBtnBrush");
            var light = Color.FromRgb((byte)(color.R + (255 - color.R) * 0.55), (byte)(color.G + (255 - color.G) * 0.55), (byte)(color.B + (255 - color.B) * 0.55));
            double middle = place.Center.Y;
            context.FillRectangle(new ImmutableSolidColorBrush(k.P.Color("MutedTextBrush"), 0.35), new Rect(place.X, Math.Floor(middle), place.Width, 1));
            if (peaks.Length == 0) return;
            int count = Math.Clamp((int)(place.Width / (bar + gap)), 1, peaks.Length);
            double step = place.Width / count;
            for (int i = 0; i < count; i++)
            {
                // The loudest of everything in the column, so that a short sound never falls through.
                int from = (int)((double)i * peaks.Length / count), to = Math.Clamp((int)Math.Ceiling((i + 1.0) * peaks.Length / count), from + 1, peaks.Length);
                double half = Math.Max(0.5, peaks[from..to].Max() * (place.Height / 2 - 1)), x = place.X + i * step, strength = progress < 0 || (double)i / count < progress ? 1 : 0.35;
                void Fill(Color with, double tall) => context.FillRectangle(new ImmutableSolidColorBrush(with, strength), new Rect(x, middle - tall, Math.Max(1, step - gap), tall * 2));
                Fill(color, half);
                if (half * 0.55 > 0.5) Fill(light, half * 0.55);
            }
        }
    }
}
