// The player of a recording in a note. On Windows it is built of WPF elements in Shell/Editor.Dictation.cs, and this
// has the same parts in the same places.
using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Screens;
using KillerNotes.Surface;

namespace KillerNotes.Services;

/// <summary>The recording a chip stands for.</summary>
internal sealed record RecordingRef(string Hash, int DurationMs);

/// <summary>An arrow, the waveform, the length and a volume knob, which the note draws in place of the recording's
/// picture.</summary>
internal sealed class RecordingChip : IDrawnPicture
{
    private const double High = 38, Gap = 2, WaveAt = 32, WaveWide = 140, WaveHigh = 22, LengthAt = WaveAt + WaveWide + 8;

    private readonly float[] _peaks;
    private readonly double _lengthWide;

    internal RecordingChip(RecordingRef recording, byte[]? payload)
    {
        Recording = recording;
        byte[]? wav = AudioCodec.ToPcm(payload);
        _peaks = wav == null ? [] : WavEdit.Envelope(wav, 70);
        _lengthWide = Text(DurationText.Format(recording.DurationMs), "Consolas", 11, null).Width;
        Size = new(Math.Ceiling(LengthAt + _lengthWide + 2 + 8 + 18 + 6 + 8 + 1), High + 2 * Gap);
    }

    internal RecordingRef Recording { get; }

    /// <summary>With the empty space above and below it.</summary>
    public Size Size { get; }

    /// <summary>Where it plays, from 0 to 1, or null when it is not the one that is open.</summary>
    internal double? Progress { get; set; }
    internal int PositionMs { get; set; }
    internal bool IsRunning { get; set; }

    internal enum Part { Body, Play, Volume }

    /// <summary>Only the arrow plays. The knob has room around it, so that a press beside it does not miss.</summary>
    internal Part At(Point point) =>
        point.X < WaveAt - 4 ? Part.Play : point.X > LengthAt + _lengthWide + 2 ? Part.Volume : Part.Body;

    public void Draw(Avalonia.Media.DrawingContext context)
    {
        IBrush accent = Brush("OutlineBtnBrush"), muted = Brush("MutedTextBrush");
        double corner = Found("ControlCornerRadius") is CornerRadius radius ? radius.TopLeft : 0, middle = Gap + High / 2;
        context.DrawRectangle(Brush("PaneBrush"), new Avalonia.Media.Pen(accent), new Rect(0.5, Gap + 0.5, Size.Width - 1, High - 1), corner, corner);

        var glyph = Text(char.ConvertFromUtf32(IsRunning ? 0xE769 : 0xE768), "Segoe MDL2 Assets", 13, accent);
        context.DrawText(glyph, new(11, middle - glyph.Height / 2));

        // The whole wave, the part that has played over it, and a second color in the middle of each bar.
        var wave = new Rect(WaveAt, middle - WaveHigh / 2, WaveWide, WaveHigh);
        Bars(context, wave, muted, 1);
        if (Progress is > 0 and var played)
            using (context.PushClip(wave.WithWidth(WaveWide * Math.Min(1, played)))) Bars(context, wave, Brush("OutlineFillBrush"), 1);
        Bars(context, wave, Brush("PrimaryBrush"), 0.55);

        var length = Text(DurationText.Format(Progress == null ? Recording.DurationMs : PositionMs), "Consolas", 11, muted);
        context.DrawText(length, new(LengthAt, middle - length.Height / 2));

        var knob = new Point(Size.Width - 24, middle);
        context.DrawEllipse(null, new Avalonia.Media.Pen(muted), knob, 8.5, 8.5);
        using (context.PushTransform(Matrix.CreateRotation((DictationPlayer.Volume * 2 - 1) * 135 * Math.PI / 180) * Matrix.CreateTranslation(knob.X, knob.Y)))
            context.FillRectangle(accent, new Rect(-1, -6, 2, 5));
    }

    private void Bars(Avalonia.Media.DrawingContext context, Rect wave, IBrush brush, double scale)
    {
        // The line in the middle, so that a silent recording still looks like one.
        context.FillRectangle(brush, new Rect(wave.X, wave.Center.Y - 0.5, wave.Width, 1));
        int room = (int)(wave.Width / 3), step = Math.Max(1, (int)Math.Ceiling(_peaks.Length / (double)room));
        for (int i = 0, bar = 0; i < _peaks.Length && bar < room; i += step, bar++)
        {
            double half = Math.Max(0.5, _peaks[i] * (wave.Height / 2 - 1) * scale);
            context.FillRectangle(brush, new Rect(wave.X + bar * 3, wave.Center.Y - half, 2, half * 2));
        }
    }

    /// <summary>The recording as a picture in a note. Programs and exports that cannot play it show just this.</summary>
    internal static NoteNode Picture(Attachment recording)
    {
        const double Detail = 2;
        var chip = new RecordingChip(new(recording.Hash, recording.DurationMs), recording.Payload);
        using var picture = new RenderTargetBitmap(new PixelSize((int)(chip.Size.Width * Detail), (int)(chip.Size.Height * Detail)), new Vector(96 * Detail, 96 * Detail));
        using (var draw = picture.CreateDrawingContext()) chip.Draw(draw);
        string Number(double v) => v.ToString(CultureInfo.InvariantCulture);
        return NoteNode.Image(new NotePicture(SketchShapes.Png(picture), "png"))
            .With("Width", Number(chip.Size.Width)).With("Height", Number(chip.Size.Height)).With("Stretch", "Uniform")
            .With("ToolTip", Attachments.Marker(recording.Kind, recording.Hash));
    }

    private static Avalonia.Media.FormattedText Text(string text, string font, double size, IBrush? brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Avalonia.Media.Typeface(new FontFamily(font)), size, brush);

    private static object? Found(string key) => WpfExtensions.TryFindResource(Application.Current!, key);
    private static IBrush Brush(string key) => Found(key) as IBrush ?? Brushes.Gray;
}
