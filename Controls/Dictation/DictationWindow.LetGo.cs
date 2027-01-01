using System.Windows;
using KillerNotes.Services;

namespace KillerNotes.Controls.Dictation
{
    // What in the window is in no note yet, and the question before it is thrown away.
    internal sealed partial class DictationWindow
    {
        // The recording was made here and is in no note, and neither is all of its text.
        private bool _isTakeLoose;

        // The box has words of this recording that are in no note, or of an earlier one.
        private bool _isTextLoose, _isOldTextLoose;

        /// <summary>The box has all that was said in the recording, so printing it keeps the recording's content.</summary>
        private bool _isAllHeard;

        // It may be thrown away. Closing asks once, and the fade closes a second time.
        private bool _letGo;

        private bool IsRecordingHere => _tick.IsEnabled && DictationRecorder.IsRecording;

        // The note has the recording, but not what was cut or pasted here since.
        private bool IsCut => _wav != null && _editHash != null && !ReferenceEquals(_wav, _embeddedWav);

        /// <summary>A recording would be lost with this window.</summary>
        internal bool HasLooseTake => !_letGo && (_isTakeLoose || IsRecordingHere);

        private void TakeIsNew()
        {
            _isOldTextLoose |= _isTextLoose;
            _isTakeLoose = _isTextLoose = _isAllHeard = _letGo = false;
        }

        private void TakeIsInNote() => _isTakeLoose = _isTextLoose = false;

        private void TextIsInNote()
        {
            _isTextLoose = _isOldTextLoose = false;
            if (_isAllHeard) _isTakeLoose = false;
        }

        /// <summary>Asks before something that is in no note is thrown away. False when it is kept.</summary>
        /// <param name="textStays">Only the recording would be lost. The box keeps its text.</param>
        /// <param name="over">The window to ask over when this one is put away behind a lock.</param>
        internal bool MayLetGo(bool textStays = false, Window? over = null)
        {
            bool take = _isTakeLoose || IsRecordingHere;
            bool text = !textStays && (_isTextLoose || _isOldTextLoose) && !string.IsNullOrWhiteSpace(_transcript.Text);
            if (_letGo || (!take && !text && !IsCut)) return true;

            if (over == null && WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            string what = take || IsCut
                ? L("Str_Dict_Chip", "Recording") + " " + Format(IsRecordingHere ? DictationRecorder.ElapsedMs : _durationMs)
                : L("Str_Dict_Title", "Dictation");
            string where = !text ? L("Str_Dict_LoseTake", "This recording isn't in a note yet.")
                : take ? L("Str_Dict_LoseBoth", "This recording and its text aren't in a note yet.")
                : L("Str_Dict_LoseText", "This text isn't in a note yet.");
            // The recording in the note stays as it is, so nothing here may sound as if that went.
            if (IsCut) where = what + (text ? "\n" + where : "");
            var ask = new ConfirmDialog(
                IsCut ? L("Str_Save_Unsaved", "Unsaved changes") : string.Format(L("Str_Dlg_DeleteNoteHead", "Delete \"{0}\"?"), what),
                where + "\n" + L("Str_Dlg_DeleteForeverBody", "There is no undo for this."),
                IsCut && !textStays ? L("Str_Sys_Close", "Close") : L("Str_Btn_Delete", "Delete"),
                L("Str_Dict_Keep", "Keep it")) { Owner = over ?? this };
            ask.DefaultToCancel();
            ask.ShowDialog();
            if (ask.Confirmed && !textStays) _letGo = true;
            return ask.Confirmed;
        }

        internal void LetGo() => _letGo = true;

        /// <summary>The app stays open after all, so what was given up is asked about again.</summary>
        internal void LetGoCalledOff() => _letGo = false;

        /// <summary>The session ends and nobody can be asked, so the recording goes into its note.</summary>
        internal void KeepForSessionEnd()
        {
            if (_letGo) return;
            KeepUnfinished();
            if (IsRecordingHere) ToggleRecord(transcribe: false);
            if (_isTakeLoose) Embed(_takeNoteId);
            _letGo = true;
        }
    }
}
