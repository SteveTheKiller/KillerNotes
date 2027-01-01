using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using KillerFamily.Accessibility;

// Dictation (F8). A modeless companion window, opened from the sidebar rail, that records the
// microphone and transcribes it offline. Two ways into the note: the transcript as text at the
// caret, or the recording itself as an inline chip you can double-click to play back.
//
// The window is deliberately modeless and singleton, exactly like the SketchPad: you dictate a
// paragraph, print it, keep the pad open, and carry on.
namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private DictationWindow? _dictation;

        /// <summary>The database the pad was opened in or last loaded a recording from
        /// (NoteStore.DatabaseId). A lock holds the pad for this one (LockNow.cs).</summary>
        private string? _dictationOwner;

#if NET48   // Linux\Editor.Dictation.Linux.cs draws and plays the chip there
        /// <summary>Chip waveform size. Named because the geometry, the track, the progress copy and
        /// its clip all have to agree, and a mismatch shows up as a progress bar that never reaches
        /// the end of the wave.</summary>
        private const double ChipWaveW = 140, ChipWaveH = 22;

        // ---- transport state (one recording plays at a time, app-wide) ----
        // The audio itself is owned by DictationPlayer; what lives here is only which chip is
        // showing it.
        private System.Windows.Threading.DispatcherTimer? _recTimer;
        private Border? _recChip;
        private string? _recHash;
        private string _recTotalText = "";

        /// <summary>
        /// The chip's waveform, baked into a frozen Geometry of mirrored bars around a center line.
        /// Geometry rather than a custom element because the chip lives in the note's FlowDocument
        /// and has to survive XamlWriter, which refuses non-public types.
        /// </summary>
        private static Geometry WaveformGeometry(float[] peaks, double w, double h, double scale = 1.0)
        {
            var group = new GeometryGroup();
            double mid = h / 2;
            // The center line, so a silent or empty recording still reads as audio rather than as
            // a chip that failed to draw.
            group.Children.Add(new RectangleGeometry(new Rect(0, mid - 0.5, w, 1)));

            if (peaks.Length > 0)
            {
                const double bar = 2, gap = 1;
                int capacity = Math.Max(1, (int)(w / (bar + gap)));
                int stride = Math.Max(1, (int)Math.Ceiling(peaks.Length / (double)capacity));
                int drawn = 0;
                for (int i = 0; i < peaks.Length && drawn < capacity; i += stride, drawn++)
                {
                    // A half-pixel floor: a silent bucket still leaves a mark, so a pause in the
                    // middle of a take does not look like the recording stopped.
                    double half = Math.Max(0.5, peaks[i] * (mid - 1) * scale);
                    double x = drawn * (bar + gap);
                    group.Children.Add(new RectangleGeometry(new Rect(x, mid - half, bar, half * 2)));
                }
            }
            group.Freeze();
            return group;
        }
#endif

        // The RAIL ICON toggles: clicking it with the pad open closes the pad
        // (2026-08-08). F8 keeps bring-to-front semantics.
        private void DictationRail_Click(object sender, RoutedEventArgs e)
        {
            if (_dictation != null) { _dictation.Close(); return; }
            OpenDictation();
        }

        /// <summary>
        /// Reopens the speech-model chooser from the rail's right-click menu. The pad offers it once
        /// and then stops asking, which is right for a prompt but left no way to change model, add a
        /// more accurate one later, or recover from picking the wrong one.
        /// </summary>
        private void SpeechModel_Click(object sender, RoutedEventArgs e)
        {
            // The chooser downloads the speech engine with the model when it is not here yet.
            new WhisperModelDialog(this).ShowDialog();
        }

#if NET48
        /// <summary>Called from the window ctor. See BuildRecordingChip for why the chip's click has
        /// to be caught on the editor rather than on the chip itself.</summary>
        private void InitDictation()
        {
            Editor.PreviewMouseLeftButtonDown += Editor_RecordingPress;
        }

        private void Editor_RecordingPress(object sender, MouseButtonEventArgs e)
        {
            // Walk up from whatever was hit: the click lands on the play glyph, the waveform Path
            // or the duration text far more often than on the chip Border itself.
            DependencyObject? d = e.OriginalSource as DependencyObject;
            while (d != null)
            {
                if (d is Border b && RecordingRef.Of(b) is { } rec)
                {
                    // ONLY the play glyph plays. The chip used to be one big button, which left
                    // nowhere to take hold of it once floated - the rest of it is the grab handle
                    // now (Editor.Float.cs).
                    if (!ReferenceEquals(e.OriginalSource, ChipParts(b).glyph)) return;
                    ToggleEmbeddedRecording(rec.Hash, b);
                    e.Handled = true;
                    // Collapse the block selection the editor would otherwise paint across the
                    // chip - the same deferred trick the image handler uses.
                    Dispatcher.BeginInvoke(new Action(() =>
                        Editor.Selection.Select(Editor.Selection.Start, Editor.Selection.Start)),
                        System.Windows.Threading.DispatcherPriority.Input);
                    return;
                }
                // VisualTreeHelper ONLY on a Visual. The chip sits in a FlowDocument, so a few steps
                // up the walk leaves the visual tree and hits Paragraph / InlineUIContainer, which
                // are ContentElements - VisualTreeHelper.GetParent throws "is not a Visual or
                // Visual3D" on those. LogicalTreeHelper crosses that boundary safely.
                d = d is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
                // No point walking past the editor itself.
                if (ReferenceEquals(d, Editor)) return;
            }
        }
#endif

        private void OpenDictation()
        {
            if (_currentId < 0) { StatusText.Text = Loc("Str_St_CalcNoNote"); return; }
            if (_dictation == null)
            {
                // Refused text throws, so the pad says why and doesn't take it as kept.
                void Print(string text) { if (!PrintDictationToNote(text)) throw new InvalidOperationException(StatusText.Text); }
                var pad = new DictationWindow(this, Print, EmbedRecordingInNote, Recognize, keepWords: KeepWordsOfRecording, openNote: () => _currentId);
                _dictation = pad;
                _dictationOwner = NoteStore.DatabaseId;
                pad.Closed += (_, _) =>
                {
                    _heldTools.Forget(pad);          // LockNow.cs - a held pad closes with the app
                    if (_dictation != pad) return;
                    _dictation = null;
                    _dictationOwner = null;
                    DictationRailBtn.Tag = null;
                    _heldTools.ReturnFor(ToolOwner);   // a held pad waiting for this slot
                };
                pad.Show();
                DictationRailBtn.Tag = "on";   // light the rail toggle while the pad is open (family pattern)
            }
            else
            {
                if (_dictation.WindowState == WindowState.Minimized) _dictation.WindowState = WindowState.Normal;
                _dictation.Activate();
            }
        }

        /// <summary>The pad can outlive a switch of notepads, and what it holds is the old one's
        /// content, which a click must not carry into another file, perhaps an unprotected one.</summary>
        private bool PadBelongsHere()
        {
            if (_dictationOwner == null || _dictationOwner == NoteStore.DatabaseId) return true;
            StatusText.Text = Loc("Str_Dict_WrongNotepad");
            return false;
        }

        /// <summary>What the pad heard in a recording of a note, kept for the exports that can't carry sound. The one the
        /// editor holds gets it too, because it may not be saved yet.</summary>
        private void KeepWordsOfRecording(EmbeddedRecording of, string words)
        {
            if (of.Database != NoteStore.DatabaseId || RecordingPayload(of.Hash) is not { } recording) return;
            try { NoteStore.KeepTranscript(recording, words); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) { StatusText.Text = ex.Message; }
        }

        /// <summary>"Print to note": drop the transcript in at the caret as ordinary text, so it is
        /// immediately editable and carries the note's own formatting rather than arriving as a
        /// special object. False when the note doesn't take it, and the status line says why.</summary>
        private bool PrintDictationToNote(string text)
        {
            if (!PadBelongsHere() || !CanEditCurrentNote()) return false;
#if NET48
            var caret = Editor.CaretPosition ?? Editor.Document.ContentEnd;
            // Leave the caret after what was just inserted, so a second print appends rather than
            // stacking backwards on top of itself.
            if (text.IndexOf('\n') < 0)
            {
                caret.InsertTextInRun(text);
                Editor.CaretPosition = caret.GetPositionAtOffset(text.Length) ?? Editor.Document.ContentEnd;
            }
            else   // paragraphs of the note, which a line end inside a run is not
            {
                var here = new TextRange(caret, caret) { Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n") };
                Editor.CaretPosition = here.End;
            }
            MarkDirty();
#else
            Editor.Engine.MoveTo(Editor.Engine.Caret);   // what is selected stays in the note, as there
            Editor.Engine.Insert(text);
#endif
            Editor.Focus();
            return true;
        }

        /// <summary>
        /// "Embed recording": drop a chip at the caret that plays it. The audio is NOT inlined into
        /// the note's XamlPackage - a minute of speech is far larger than the note itself, and
        /// inlining would make every load and save of that note carry it. It is stored once by
        /// content hash when the note is saved (Editor.RecordingStore.cs); the chip names it.
        /// </summary>
        private EmbeddedRecording? EmbedRecordingInNote(byte[] wav, int durationMs, string? replaceHash, long editNoteId, string? editDatabase)
        {
            if (wav.Length == 0) { StatusText.Text = Loc("Str_Dict_EmbedFailed"); return null; }
            var recording = new Attachment(AttachmentKind.Recording, AudioCodec.ForStorage(wav), durationMs);

            // Editing an existing recording replaces it where it sits rather than leaving the
            // original behind next to a second copy. The earlier take stays in the note's history.
            if (replaceHash != null)
            {
                if (editNoteId < 0 || editDatabase == null || !string.Equals(editDatabase, NoteStore.DatabaseId, StringComparison.Ordinal))
                    throw new InvalidOperationException(Loc("Str_Dict_Missing"));

                if (_currentId == editNoteId)
                {
                    // The chip would change on screen and not in the note; the pad shows the reason.
                    if (!CanEditCurrentNote()) throw new InvalidOperationException(StatusText.Text);
                    // The chip that was opened for editing, when it is still in the note: with two
                    // copies of one recording, the first match by hash may be the other one.
#if NET48
                    var target = (_recEditChip != null && RecordingRef.Of(_recEditChip)?.Hash == replaceHash &&
                                  DescendantElements(Editor.Document).Contains(_recEditChip) ? _recEditChip : null)
                                 ?? FindChip(replaceHash) ?? throw new InvalidOperationException(Loc("Str_Dict_Missing"));
#else
                    var target = PlaceOfRecording(replaceHash) ?? throw new InvalidOperationException(Loc("Str_Dict_Missing"));
#endif
                    // Keep the stored note, earlier take included, as a version before it changes,
                    // as the closed-note path does: otherwise the next save could leave nothing
                    // pointing at the earlier take and it would be cleaned away.
                    if (!NoteStore.IsReadOnly) NoteStore.Snapshot(editNoteId, force: true);
                    StopEmbeddedPlayback();          // the old audio may still be loaded
                    Remember(recording);
#if NET48
                    target.Tag = new RecordingRef(recording.Hash, durationMs).ToTag();
                    target.Child = BuildChipBody(recording.Hash, durationMs);
                    MarkDirty();
#else
                    var chip = RecordingChip.Picture(recording);
                    if (!Editor.Engine.ReplacePicture(target, chip)) throw new InvalidOperationException(Loc("Str_Dict_Missing"));
                    _recEditChip = chip;
#endif
                    StatusText.Text = Loc("Str_Dict_Replaced");
                }
                // The pad outlived a note switch: rewrite the stored note it came from.
                else if (!NoteStore.ReplaceRecordingMarker(editNoteId, replaceHash, recording))
                    throw new InvalidOperationException(Loc("Str_Dict_Missing"));
                return new EmbeddedRecording(recording.Hash, editNoteId, editDatabase);
            }

            if (!PadBelongsHere()) return null;
            // The pad closes with a take that was made in another note than the open one.
            if (editNoteId >= 0 && editNoteId != _currentId)
            {
                if (!SaveCurrentNote(refreshList: false)) return null;
                if (!_notes.Any(n => n.Id == editNoteId)) SearchBox.Text = "";   // the search is hiding it, as in FollowWikiLink
                OpenNote(editNoteId);
                if (_currentId != editNoteId) return null;
                SelectNoteInList(editNoteId);
            }
            if (!CanEditCurrentNote()) return null;
            // Markdown notes store text, so the chip would be lost at the next save (Markdown.cs).
            // Transcribing to text is unaffected.
            if (RejectsObject()) return null;

            Remember(recording);
#if NET48
            var caret = Editor.CaretPosition ?? Editor.Document.ContentEnd;
            new InlineUIContainer(BuildRecordingChip(recording.Hash, durationMs), caret);
            MarkDirty();
#else
            Editor.Engine.MoveTo(Editor.Engine.Caret);
            if (!Editor.Engine.InsertInline(RecordingChip.Picture(recording))) return null;
#endif
            Editor.Focus();
            return new EmbeddedRecording(recording.Hash, _currentId, NoteStore.DatabaseId);
        }

#if NET48
        /// <summary>The inline playback chip. Click the play glyph to play, drag the rest of it to
        /// place it; the recording's hash rides in Tag while the note is open, and as a marker when
        /// it is stored (Editor.RecordingStore.cs).</summary>
        private Border BuildRecordingChip(string hash, int durationMs)
        {
            var chip = new Border
            {
                Child = BuildChipBody(hash, durationMs),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 2, 0, 2),
                BorderThickness = new Thickness(1),
                // No Hand cursor on the chip as a whole - only the play glyph carries one, because
                // only the play glyph is a button. Floating swaps this for SizeAll.
                Tag = new RecordingRef(hash, durationMs).ToTag(),
                ToolTip = Loc("Str_Dict_ChipTip"),
            };
            chip.SetResourceReference(Border.BorderBrushProperty, "OutlineBtnBrush");
            chip.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            if (Application.Current?.TryFindResource("ControlCornerRadius") is CornerRadius cr)
                chip.CornerRadius = cr;

            // NO mouse handler here. The chip lives in an InlineUIContainer inside an EDITABLE
            // RichTextBox, and the editor claims mouse input to its embedded elements to drive the
            // caret and selection - a handler attached to the chip simply never fires, which is why
            // the play glyph did nothing. Clicks are caught on the editor instead
            // (Editor_RecordingPress), the same route the placed images use.
            return chip;
        }

        /// <summary>The chip's contents, separate from its frame so that re-editing a recording can
        /// refresh the waveform and duration in place without replacing the chip itself - which
        /// would lose where the user had positioned it.</summary>
        private Grid BuildChipBody(string hash, int durationMs)
        {
            var label = new TextBlock
            {
                Text = "  " + Loc("Str_Dict_Chip") + "  " +
                       DurationText.Format(durationMs),
                VerticalAlignment = VerticalAlignment.Center,
            };
            // Length readout, right of the waveform. The initializer's text is replaced here: the
            // "Recording" word is redundant now that the waveform shows what the chip is.
            label.Text = DurationText.Format(durationMs);
            label.FontFamily = new FontFamily("Consolas");
            label.FontSize = 11;
            label.Margin = new Thickness(8, 0, 2, 0);
            label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // play
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // waveform
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // duration
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // volume dial

            // Play glyph rather than a framed button: the chip IS the frame, and a button inside a
            // button reads as two controls. MDL2 E768 = Play.
            var play = new Glyph
            {
                Text = char.ConvertFromUtf32(0xE768),
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0),
                Cursor = Cursors.Hand,
            };
            play.SetResourceReference(TextBlock.ForegroundProperty, "OutlineBtnBrush");
            Grid.SetColumn(play, 0);
            layout.Children.Add(play);

            // A Path, NOT the WaveformView the pad uses. Saving a note serializes the FlowDocument
            // to a XamlPackage, and XamlWriter can only serialize PUBLIC types - an internal custom
            // element in the document throws "Cannot serialize a non-public type" the moment the
            // note is saved or swapped. Path/Geometry are public framework types, so the chip
            // survives the round trip. Same envelope either way, just baked into geometry.
            byte[]? chipWav = AudioCodec.ToPcm(RecordingPayload(hash)?.Payload);
            Geometry env = WaveformGeometry(chipWav == null ? []
                                                            : DictationRecorder.EnvelopeOf(chipWav, 70),
                                            ChipWaveW, ChipWaveH);

            // Two copies of the same envelope stacked: a dim TRACK underneath and an accent PROGRESS
            // copy on top, clipped to however much has played. That is what turns the chip from a
            // button into a transport - you can see where you are in the take without a scrubber bar
            // taking up room the chip does not have.
            var track = new System.Windows.Shapes.Path
            {
                Width = ChipWaveW, Height = ChipWaveH,
                VerticalAlignment = VerticalAlignment.Center,
                Data = env,
            };
            track.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "MutedTextBrush");

            var played = new System.Windows.Shapes.Path
            {
                Width = ChipWaveW, Height = ChipWaveH,
                VerticalAlignment = VerticalAlignment.Center,
                Data = env,
                // Zero-width at rest. NOT frozen - the clip Rect is what animates during playback.
                Clip = new RectangleGeometry(new Rect(0, 0, 0, ChipWaveH)),
            };
            played.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "OutlineFillBrush");

            // A second, SHORTER copy of the envelope drawn over the first in a different theme
            // color, so the loud middle of each bar reads differently from its tips. Two Paths
            // rather than a gradient brush because both keep their SetResourceReference and so
            // still follow a theme change - a baked gradient would freeze the chip on whatever
            // palette was active when the note was written.
            var core = new System.Windows.Shapes.Path
            {
                Width = ChipWaveW, Height = ChipWaveH,
                VerticalAlignment = VerticalAlignment.Center,
                Data = WaveformGeometry(chipWav == null ? []
                                                        : DictationRecorder.EnvelopeOf(chipWav, 70),
                                        ChipWaveW, ChipWaveH, CoreScale),
                IsHitTestVisible = false,
            };
            core.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "PrimaryBrush");

            var waveCell = new Grid { VerticalAlignment = VerticalAlignment.Center };
            waveCell.Children.Add(track);
            waveCell.Children.Add(played);
            waveCell.Children.Add(core);
            Grid.SetColumn(waveCell, 1);
            layout.Children.Add(waveCell);

            Grid.SetColumn(label, 2);
            layout.Children.Add(label);

            var dial = BuildVolumeDial();
            Grid.SetColumn(dial, 3);
            layout.Children.Add(dial);

            return layout;
        }

        /// <summary>How much of each bar gets the second color. 0.55 leaves a clear band of the
        /// accent at the tips, which is what makes the two tones legible at 22px tall.</summary>
        private const double CoreScale = 0.55;

        // ---- getting a recording back out of the note ----
        //
        // The audio lives in the database, so a chip is a marker and not a file. These two are the
        // only ways out. Deliberately NOT the Windows share sheet: DataTransferManager is WinRT, and
        // reaching ShowShareUIForWindow from a desktop app means taking on the Windows SDK contracts
        // package - a new dependency for something "copy as file" already covers, since it pastes
        // straight into Outlook, Teams or Explorer.

        /// <summary>The recording the context menu was opened on, or null.</summary>
        private RecordingRef? CtxRecording()
        {
            if (RecordingRef.Of(_ctxObject as UIElement) is { } rec) return rec;
            DependencyObject? parent = Editor.CaretPosition?.Parent;
            while (parent != null)
            {
                if (parent is InlineUIContainer iuc && RecordingRef.Of(iuc.Child) is { } atCaret) return atCaret;
                parent = parent is FrameworkContentElement content ? content.Parent : LogicalTreeHelper.GetParent(parent);
            }
            return null;
        }

        // ---- keyboard transport (U009) ----
        // The chip's play glyph and volume knob answer only to the mouse: the editor owns keyboard
        // focus, so nothing inside a note can take it. With the caret beside a recording, the
        // note's context menu (Apps key or Shift+F10) offers the same controls.

        private void RecPlayPause_Click(object sender, RoutedEventArgs e)
        {
            if (CtxRecording() is not { } rec || FindChip(rec.Hash) is not { } chip) return;
            ToggleEmbeddedRecording(rec.Hash, chip);
        }
#endif

        private void RecVolumeUp_Click(object sender, RoutedEventArgs e) => StepVolume(+0.1);
        private void RecVolumeDown_Click(object sender, RoutedEventArgs e) => StepVolume(-0.1);

        /// <summary>Changes playback volume by a tenth, turns every knob to match, remembers it,
        /// and says the new level on the status line.</summary>
        private void StepVolume(double delta)
        {
            DictationPlayer.Volume = Math.Max(0, Math.Min(1, DictationPlayer.Volume + delta));
#if NET48
            foreach (var el in DescendantElements(Editor.Document))
                if (RecordingRef.Of(el) != null && ((Border)el).Child is Grid g && g.Children.Count > 3 && g.Children[3] is Border dial)
                    UpdateDial(dial);
#else
            Editor.Surface.InvalidateVisual();
#endif
            // A playback preference, not note content: no MarkDirty, same as dragging the knob.
            App.SetSetting("DictationVolume", DictationPlayer.Volume.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            StatusText.Text = string.Format(Loc("Str_Dict_VolumeAt"), (int)Math.Round(DictationPlayer.Volume * 100));
        }

        /// <summary>The stored bytes of the recording the context menu is about, or null with the
        /// status line explaining why.</summary>
        private (RecordingRef Rec, byte[] Data)? CtxRecordingData()
        {
            if (CtxRecording() is not { } rec) return null;
            if (RecordingPayload(rec.Hash)?.Payload is not { } data) { StatusText.Text = Loc("Str_Dict_Missing"); return null; }
            return (rec, data);
        }

        /// <summary>Converts stored audio to whatever format the chosen filename asks for, or
        /// returns it unchanged when it already matches. Null means the conversion was not possible,
        /// which is better than writing a file whose contents contradict its extension.</summary>
        private static byte[]? ConvertFor(string path, byte[] stored)
        {
            string want = System.IO.Path.GetExtension(path).ToLowerInvariant();
            string have = AudioCodec.ExtensionFor(stored);
            if (want == have || want.Length == 0) return stored;

            // Everything routes through PCM rather than converting format to format directly, so
            // there is one decode path and one encode path per codec instead of a matrix of them.
            byte[]? pcm = AudioCodec.ToPcm(stored);
            if (pcm == null) return null;

            return want switch
            {
                ".wav" => pcm,
                ".flac" => FlacCodec.FromWav(pcm),
                ".mp3" => LameCodec.FromWav(pcm),
                _ => null,
            };
        }

#if NET48
        /// <summary>Finds the chip for a recording by walking the document, for when a remembered
        /// reference has gone stale.</summary>
        private Border? FindChip(string hash)
        {
            foreach (var el in DescendantElements(Editor.Document))
                if (RecordingRef.Of(el) is { } rec && rec.Hash == hash) return (Border)el;
            return null;
        }

        /// <summary>Every UIElement embedded in a document, inline or floated.</summary>
        private static System.Collections.Generic.IEnumerable<UIElement> DescendantElements(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is InlineUIContainer iuc && iuc.Child != null) yield return iuc.Child;
                else if (child is BlockUIContainer buc && buc.Child != null) yield return buc.Child;
                else if (child is DependencyObject d)
                    foreach (var nested in DescendantElements(d)) yield return nested;
            }
        }
#endif

        /// <summary>Reopens an embedded recording in the pad. The audio is decoded back to PCM on
        /// the way in, so the pad's slicing works on it exactly as it does on a fresh take. No
        /// editing state is kept here - the pad owns it and hands it back on Embed.</summary>
        private void RecEdit_Click(object sender, RoutedEventArgs e)
        {
            if (CtxRecordingData() is not var (rec, data)) return;
            byte[]? wav = AudioCodec.ToPcm(data);
            if (wav == null) { StatusText.Text = Loc("Str_Dict_Missing"); return; }

            var editChip = CtxRecordingChip();
            OpenDictation();
            if (_dictation?.LoadForEdit(wav, rec.Hash, _currentId, NoteStore.DatabaseId) == true)
            {
                _recEditChip = editChip;
                _dictationOwner = NoteStore.DatabaseId;
            }
        }

#if NET48
        /// <summary>The chip last opened for editing, so its re-embed replaces that chip and not
        /// another copy of the same recording. Only a hint: checked against the document on use.</summary>
        private Border? _recEditChip;

        /// <summary>The chip the context menu is about (under the pointer, or at the caret).</summary>
        private Border? CtxRecordingChip()
        {
            if (RecordingRef.Of(_ctxObject) != null) return (Border)_ctxObject!;
            DependencyObject? parent = Editor.CaretPosition?.Parent;
            while (parent != null)
            {
                if (parent is InlineUIContainer iuc && RecordingRef.Of(iuc.Child) != null) return (Border)iuc.Child;
                parent = parent is FrameworkContentElement content ? content.Parent : LogicalTreeHelper.GetParent(parent);
            }
            return null;
        }
#endif

        /// <summary>The note's title plus a short slice of the recording's hash, so two takes in
        /// one note never share a filename.</summary>
        private string RecordingFileName(RecordingRef rec, byte[] data) =>
            Sanitize(TitleBox.Text ?? "") + "-" + rec.Hash.Substring(0, 8) + AudioCodec.ExtensionFor(data);

        private static string Sanitize(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "recording";
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
            return s.Trim().Length == 0 ? "recording" : s.Trim();
        }

        private void RecSaveAs_Click(object sender, RoutedEventArgs e)
        {
            // RAW, not decoded: exporting should hand over the stored FLAC rather than a WAV
            // inflated back out of it.
            if (CtxRecordingData() is not var (rec, data)) return;

            // Offer every format this build can actually produce, with whatever the recording is
            // already stored as listed first so the default costs no conversion. FLAC only appears
            // once libFLAC is present - offering a format that would silently save a WAV under a
            // .flac name would be worse than not offering it.
            string stored = AudioCodec.ExtensionFor(data);
            var formats = new System.Collections.Generic.List<string>();
            if (stored == ".flac") formats.Add("FLAC audio|*.flac");
            formats.Add("WAV audio|*.wav");
            if (stored != ".flac" && FlacCodec.Available) formats.Add("FLAC audio|*.flac");
            // MP3 is offered for sending to someone else - lossy, but it plays anywhere.
            if (LameCodec.Available) formats.Add("MP3 audio|*.mp3");

            var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
            {
                Title = Loc("Str_Dict_SaveAs"),
                FileName = RecordingFileName(rec, data),
                DefaultExt = stored,
                Filter = string.Join("|", formats),
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                byte[]? outp = ConvertFor(dlg.FileName, data);
                if (outp == null)
                {
                    StatusText.Text = LameCodec.LastError ?? FlacCodec.LastError ?? Loc("Str_Dict_Missing");
                    return;
                }
                System.IO.File.WriteAllBytes(dlg.FileName, outp);
                StatusText.Text = Loc("Str_Dict_Saved");
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        /// <summary>Puts the recording on the clipboard as a FILE, not as bytes - that is what makes
        /// it pasteable into an email, a chat window or a folder.</summary>
        private void RecCopyFile_Click(object sender, RoutedEventArgs e)
        {
            if (CtxRecordingData() is not var (rec, data)) return;

            try
            {
                // Its own folder under TEMP so the file keeps a meaningful name without colliding
                // with another note's recording of the same number.
                string dir = System.IO.Path.Combine(NoteDragData.DefaultTempRoot, "share");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, RecordingFileName(rec, data));
                System.IO.File.WriteAllBytes(path, data);

                var files = new System.Collections.Specialized.StringCollection { path };
                Clipboard.SetFileDropList(files);
                StatusText.Text = Loc("Str_Dict_Copied");
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

#if NET48
        /// <summary>Volume sweep, in degrees either side of straight up. 270 degrees of travel is
        /// the physical-knob convention and leaves a visible dead zone at the bottom, so the
        /// pointer never sits ambiguously between minimum and maximum.</summary>
        private const double DialSweep = 135;

        /// <summary>
        /// The chip's volume knob: an outlined circle with a pointer, rotated to match the level.
        /// Built from Border/Grid/Rectangle/RotateTransform because it lives in the note's
        /// FlowDocument, and XamlWriter refuses non-public types on save - so a real custom knob
        /// control is not an option here.
        /// </summary>
        private Border BuildVolumeDial()
        {
            var pointer = new System.Windows.Shapes.Rectangle
            {
                Width = 2,
                Height = 5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0),
            };
            pointer.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "OutlineBtnBrush");

            // The whole face rotates, not the pointer alone: rotating a top-aligned child about the
            // FACE's center is what makes the pointer sweep the rim instead of spinning in place.
            var face = new Grid
            {
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(VolumeToAngle(DictationPlayer.Volume)),
            };
            face.Children.Add(pointer);

            var dial = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = face,
            };
            dial.SetResourceReference(Border.BorderBrushProperty, "MutedTextBrush");

            // The knob gets a TRANSPARENT GRAB PAD around it, and this is the part that matters: the
            // knob is 18px inside a chip that is draggable everywhere else, so a press a few pixels
            // wide of it started moving the whole recording instead of turning it down. The pad is
            // what carries DialTag, so the whole 34x30 area answers to the volume gesture.
            // Transparent, not null - a null Background is not hit-testable.
            var grab = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(8, 6, 6, 6),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.SizeNS,
                Tag = DialTag,                 // how the editor's press handler recognizes it
                ToolTip = Loc("Str_Dict_Volume"),
                Child = dial,
            };
            return grab;
        }

        /// <summary>Marks the knob. A string, where the chip's Tag is an int - that difference is
        /// what keeps FloatableAt from mistaking the knob for the chip.</summary>
        internal const string DialTag = "vol";

        private static double VolumeToAngle(double v) => (v * 2 - 1) * DialSweep;

        /// <summary>Repaints a knob to match the current volume.</summary>
        internal static void UpdateDial(Border grab)
        {
            // The tagged element is the grab pad, so the face is one level further down than it
            // looks. Falls back to treating the argument as the knob itself for safety.
            var face = (grab.Child as Border)?.Child as Grid ?? grab.Child as Grid;
            if (face?.RenderTransform is RotateTransform rt)
                rt.Angle = VolumeToAngle(DictationPlayer.Volume);
        }

        /// <summary>The chip's moving parts, found by position rather than by name. A chip that came
        /// back from a saved note has been through XamlWriter/XamlReader and carries no namescope, so
        /// FindName would return null on exactly the chips that matter most.</summary>
        private static (TextBlock? glyph, System.Windows.Shapes.Path? played, TextBlock? label) ChipParts(Border chip)
        {
            if (chip.Child is not Grid g) return (null, null, null);
            var glyph = g.Children.Count > 0 ? g.Children[0] as TextBlock : null;
            var played = g.Children.Count > 1 && g.Children[1] is Grid cell && cell.Children.Count > 1
                ? cell.Children[1] as System.Windows.Shapes.Path
                : null;
            var label = g.Children.Count > 2 ? g.Children[2] as TextBlock : null;
            return (glyph, played, label);
        }

        /// <summary>Click on a chip: start it, or pause/resume the one already running. Clicking a
        /// DIFFERENT chip stops the current one first - two recordings talking over each other is
        /// never what was meant.</summary>
        private void ToggleEmbeddedRecording(string hash, Border chip)
        {
            if (DictationPlayer.IsOpenFor(this) && _recHash == hash && ReferenceEquals(_recChip, chip))
            {
                // MDL2 E768 Play / E769 Pause.
                var (glyph, _, _) = ChipParts(chip);
                if (DictationPlayer.IsPaused)
                {
                    DictationPlayer.Resume();
                    _recTimer?.Start();
                    glyph?.Text = char.ConvertFromUtf32(0xE769);
                }
                else
                {
                    DictationPlayer.Pause();
                    _recTimer?.Stop();
                    glyph?.Text = char.ConvertFromUtf32(0xE768);
                }
                return;
            }

            StopEmbeddedPlayback();
            PlayEmbeddedRecording(hash, chip);
        }

        /// <summary>Plays an embedded recording, with the chip acting as the transport: the waveform
        /// fills as it plays and the duration counts up. See DictationPlayer for why playback is
        /// winmm rather than MediaPlayer or SoundPlayer.</summary>
        private void PlayEmbeddedRecording(string hash, Border chip)
        {
            byte[]? wav = AudioCodec.ToPcm(RecordingPayload(hash)?.Payload);
            if (wav == null) { StatusText.Text = Loc("Str_Dict_Missing"); return; }

            var (glyph, played, label) = ChipParts(chip);

            if (!DictationPlayer.Play(wav, 0, this))
            {
                StatusText.Text = DictationPlayer.LastError ?? Loc("Str_Dict_Missing");
                return;
            }

            _recChip = chip;
            _recHash = hash;
            _recTotalText = label?.Text ?? "";
            glyph?.Text = char.ConvertFromUtf32(0xE769);   // Pause

            // 50ms: fast enough that the progress fill reads as moving rather than stepping, cheap
            // enough to be irrelevant next to the audio itself.
            _recTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50),
            };
            _recTimer.Tick += (_, _) =>
            {
                // The pad took the player over, or a new take closed it: the chip goes back to rest.
                if (!DictationPlayer.IsOpenFor(this) || DictationPlayer.IsFinished) { StopEmbeddedPlayback(); return; }
                int total = DictationPlayer.DurationMs;
                if (total <= 0) return;
                double frac = Math.Min(1, DictationPlayer.PositionMs / (double)total);
                if (played?.Clip is RectangleGeometry rg)
                    rg.Rect = new Rect(0, 0, ChipWaveW * frac, ChipWaveH);
                label?.Text = DurationText.Format(DictationPlayer.PositionMs);
            };
            _recTimer.Start();
        }

        /// <summary>Stops playback and puts the chip back to its resting state.</summary>
        private void StopEmbeddedPlayback()
        {
            _recTimer?.Stop();
            _recTimer = null;
            DictationPlayer.StopFor(this);

            if (_recChip != null)
            {
                var (glyph, played, label) = ChipParts(_recChip);
                glyph?.Text = char.ConvertFromUtf32(0xE768);   // Play
                if (played?.Clip is RectangleGeometry rg) rg.Rect = new Rect(0, 0, 0, ChipWaveH);
                if (label != null && _recTotalText.Length > 0) label.Text = _recTotalText;
                _recChip = null;
            }
            _recHash = null;
        }
#endif
    }
}
