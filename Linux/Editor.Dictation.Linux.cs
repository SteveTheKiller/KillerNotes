// Playing the recordings in the note. On Windows: the fenced parts of Shell/Editor.Dictation.cs, and the volume knob in
// Shell/Editor.Float.cs.
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Surface;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    // One for each picture of a recording. It is the same one for as long as the picture is the same object.
    private readonly ConditionalWeakTable<NoteNode, RecordingChip> _chips = [];
    private RecordingChip? _recChip;        // the one that is open in the player
    private NoteNode? _recEditChip;         // the one that was opened in the pad, so that its next save replaces that one
    private DispatcherTimer? _recTimer;
    private (double Y, double Volume)? _dialFrom;
    private string? _chipTip;

    private void InitDictation()
    {
        if (double.TryParse(App.GetSetting("DictationVolume"), NumberStyles.Float, CultureInfo.InvariantCulture, out double volume)) DictationPlayer.Volume = volume;
        Editor.Surface.DrawPicture = DrawRecording;
        Editor.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var at = e.GetPosition(Editor);
            if (ChipAt(at) is not var (chip, part) || part == RecordingChip.Part.Body) return;
            e.Handled = true;
            if (part == RecordingChip.Part.Play) { ToggleEmbeddedRecording(chip); return; }
            _dialFrom = (at.Y, DictationPlayer.Volume);
            Editor.CaptureMouse();
        };
        Editor.PreviewMouseMove += (_, e) =>
        {
            var at = e.GetPosition(Editor);
            if (_dialFrom is not var (y, from)) { HoverChip(at); return; }
            // 80 pixels are the whole way round, as on Windows.
            DictationPlayer.Volume = from + (y - at.Y) / 80;
            Editor.Surface.InvalidateVisual();
            e.Handled = true;
        };
        Editor.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_dialFrom == null) return;
            EndDial();
            e.Handled = true;
        };
        Editor.PointerCaptureLost += (_, _) => EndDial();
    }

    private void EndDial()
    {
        if (_dialFrom == null) return;
        _dialFrom = null;
        Editor.ReleaseMouseCapture();
        App.SetSetting("DictationVolume", DictationPlayer.Volume.ToString("0.00", CultureInfo.InvariantCulture));
    }

    private IDrawnPicture? DrawRecording(NoteNode picture) => ChipOf(picture);

    private RecordingChip? ChipOf(NoteNode picture)
    {
        if (_chips.TryGetValue(picture, out var known)) return known;
        if (!Attachments.TryParseMarker(picture["ToolTip"], out var kind, out string hash) || kind != AttachmentKind.Recording) return null;
        var held = HeldAttachment(hash);
        var chip = new RecordingChip(new(hash, held?.DurationMs ?? 0), held?.Payload);
        _chips.Add(picture, chip);
        return chip;
    }

    private (RecordingChip Chip, RecordingChip.Part Part)? ChipAt(Point point)
    {
        if (Editor.Surface.PictureAt(point) is not { } hit || ChipOf(hit.Picture) is not { } chip) return null;
        return (chip, chip.At((point - hit.Rect.Position) * (chip.Size.Width / hit.Rect.Width)));
    }

    /// <summary>The pointer and the tooltip over a chip, which the editor otherwise has for its text.</summary>
    private void HoverChip(Point point)
    {
        var over = ChipAt(point);
        string? tip = over is not var (_, part) ? null : Loc(part == RecordingChip.Part.Volume ? "Str_Dict_Volume" : "Str_Dict_ChipTip");
        if (over is var (_, on)) Editor.Cursor = on switch
        {
            RecordingChip.Part.Play => Cursors.Hand, RecordingChip.Part.Volume => Cursors.SizeNS, _ => Cursors.Arrow,
        };
        else if (_chipTip != null) Editor.Cursor = null;
        if (tip == _chipTip) return;
        _chipTip = tip;
        Avalonia.Controls.ToolTip.SetTip(Editor, tip);
    }

    // ---- Which recording is meant ----

    /// <summary>Where the recording is that the card was opened on, or that the caret is beside. Null when there is
    /// none.</summary>
    private NotePosition? CtxRecordingPlace()
    {
        if (_ctxObject is { } clicked) return Holds(clicked) ? clicked : null;
        var caret = Editor.Engine.Caret;
        if (Holds(caret)) return caret;
        return caret.Offset > 0 && new NotePosition(caret.Block, caret.Offset - 1) is var before && Holds(before) ? before : null;

        bool Holds(NotePosition at) => Editor.Engine.PictureAt(at) is { } picture && ChipOf(picture) != null;
    }

    private NoteNode? CtxRecordingChip() => CtxRecordingPlace() is { } at ? Editor.Engine.PictureAt(at) : null;
    private RecordingRef? CtxRecording() => CtxRecordingChip() is { } picture ? ChipOf(picture)?.Recording : null;

    /// <summary>The recording opened in the pad when it is still in the note, or else the first with that audio.</summary>
    private NotePosition? PlaceOfRecording(string hash)
    {
        if (_recEditChip is { } open && ChipOf(open)?.Recording.Hash == hash && PlaceOf(open) is { } there) return there;
        var blocks = Editor.Engine.Blocks;
        for (int block = 0; block < blocks.Count; block++)
            for (int i = 0; i < Math.Max(1, blocks[block].Length); i++)
                if (Editor.Engine.PictureAt(new(block, i)) is { } here && ChipOf(here)?.Recording.Hash == hash) return new(block, i);
        return null;
    }

    private void RecPlayPause_Click(object? sender, RoutedEventArgs e)
    {
        if (CtxRecordingChip() is { } picture && ChipOf(picture) is { } chip) ToggleEmbeddedRecording(chip);
    }

    // ---- Playing. One recording at a time in the whole app ----

    private void ToggleEmbeddedRecording(RecordingChip chip)
    {
        if (ReferenceEquals(chip, _recChip) && DictationPlayer.IsOpenFor(this))
        {
            if (DictationPlayer.IsPaused) { DictationPlayer.Resume(); _recTimer?.Start(); }
            else { DictationPlayer.Pause(); _recTimer?.Stop(); }
            chip.IsRunning = !DictationPlayer.IsPaused;
            Editor.Surface.InvalidateVisual();
            return;
        }
        StopEmbeddedPlayback();
        if (AudioCodec.ToPcm(HeldAttachment(chip.Recording.Hash)?.Payload) is not { } wav) { StatusText.Text = Loc("Str_Dict_Missing"); return; }
        if (!DictationPlayer.Play(wav, 0, this)) { StatusText.Text = DictationPlayer.LastError ?? Loc("Str_Dict_Missing"); return; }
        _recChip = chip;
        (chip.IsRunning, chip.Progress, chip.PositionMs) = (true, 0, 0);
        _recTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _recTimer.Tick += (_, _) =>
        {
            // The pad took the player over, or the recording is at its end.
            if (!DictationPlayer.IsOpenFor(this) || DictationPlayer.IsFinished) { StopEmbeddedPlayback(); return; }
            chip.PositionMs = DictationPlayer.PositionMs;
            chip.Progress = chip.PositionMs / (double)Math.Max(1, DictationPlayer.DurationMs);
            Editor.Surface.InvalidateVisual();
        };
        _recTimer.Start();
        Editor.Surface.InvalidateVisual();
    }

    private void StopEmbeddedPlayback()
    {
        _recTimer?.Stop();
        _recTimer = null;
        DictationPlayer.StopFor(this);
        if (_recChip is not { } chip) return;
        (chip.IsRunning, chip.Progress) = (false, null);
        _recChip = null;
        Editor.Surface.InvalidateVisual();
    }
}
