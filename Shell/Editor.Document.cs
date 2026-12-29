using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // What opening and saving a note (Notes.Document.cs) ask of the editor, answered by the RichTextBox.
    // Linux/Editor.Linux.cs answers the same for the Linux app, whose editor is Surface.
    public partial class MainWindow
    {
        private NoteDocumentLoad BeginDocumentLoad() => new(Editor);

        /// <summary>Puts the stored note in the editor, ready to edit. A blob that cannot be read leaves the
        /// editor empty with _loadFailed set, which blocks the save path.</summary>
        private void LoadIntoEditor(long id, Note meta)
        {
            PictureUndo.Attach();
            DeselectImage();          // ImageResize.cs (handles must not outlive the document swap)
            StopEmbeddedPlayback();   // Editor.Dictation.cs (same reason - and audio from the note
                                      // you just navigated away from must not keep playing)
            Editor.Document.Blocks.Clear();
            _pictures.Clear();
            var blob = NoteStore.LoadContent(id);
            _openStamp = NoteStore.StampOf(meta.Title, meta.Format, blob);
            // Content type decides how the blob is read (1.3.0). It comes off the row metadata
            // rather than a second query, and must be set before the load so a markdown blob is
            // never handed to the XamlPackage deserializer.
            _currentFormat = meta.Format;
            SetTrashReadOnly(meta.IsDeleted);   // Trash.cs - before ApplyFormatMode, which reads it
            if (CurrentIsMarkdown)
            {
                LoadMarkdownIntoEditor(blob);   // Markdown.cs
            }
            else if (blob != null) LoadRich(blob);
            NormalizeThemeColors(Editor.Document);   // Editor.cs (default text follows the live theme)
            NormalizeContentFont(Editor.Document);   // Fonts.cs (baked save-time font must not defeat the ContentFont slot)
            ShiftedText.Normalize(Editor.Document);  // 2.0.0's subscript, drawn and later saved as 2.0.1 stores it
            ApplyImageQuality(Editor.Document);      // ImageResize.cs (Fant scaling on loaded images)
            ApplyFloatCursors(Editor.Document);      // Editor.Float.cs (grab hand on already-floated objects)
            EnsureEditableTail();   // Editor.cs (rule/table as last block traps the caret)
            ApplyFormatMode();      // Markdown.cs (hide the format bar over a plain-text note)
            LoadSyntaxHighlightState(meta.SyntaxHighlight);   // SyntaxHighlighting.cs (per-note flag, off by default)
            ApplyWordWrap(_wordWrap);   // Editor.cs (re-assert the word-wrap page width after the load)
        }

        // The files of the open note's pictures by name, so a save stores them as they came in
        // (Engine/PictureBytes.cs). Kept until another note opens, because undo can bring a picture back.
        private readonly Dictionary<string, byte[]> _pictures = new(StringComparer.Ordinal);

        private void LoadRich(byte[] blob)
        {
            try
            {
                RichPackage.Load(Editor.Document, blob, _pictures);
            }
            catch (Exception ex)
            {
                // A blob the XamlPackage deserializer rejects must NEVER reach the dispatcher
                // unhandled. OpenStartupNote runs this before the window is usable, so the
                // throw killed the process on every launch with no way back in - the only
                // recoveries were editing the registry or deleting the database. Seen with a
                // markdown blob (format 1, raw UTF-8) written by 1.3.0 and read by 1.2.1,
                // which predates the format column and so reads every blob as a XamlPackage.
                // The note is left unloaded and _loadFailed blocks the save path.
                Editor.Document.Blocks.Clear();
                _loadFailed = true;
                _loadError = ex.Message;
            }
        }

        /// <summary>The TextSelection object SURVIVES Blocks.Clear() + range.Load and renormalizes its
        /// pointers into the NEW note's content - so switching notes could carry a ghost selection that
        /// highlighted arbitrary text in the note being opened (seen as opaque blocks over the words,
        /// 2026-08-08). Collapse it before restoring the position.</summary>
        private void CollapseSelection() =>
            Editor.Selection.Select(Editor.Document.ContentStart, Editor.Document.ContentStart);

        private void ReattachPayloads(long id)
        {
            LinkSketchPayloads(id);   // SketchPad: re-attach sketch strokes to their images (Editor.cs)
            if (!CurrentIsMarkdown && !_loadFailed) ReviveRecordings(id);   // Editor.RecordingStore.cs
        }

        /// <summary>The caret as a count of WPF text symbols from the start of the note. It is stored with the
        /// note, so the Linux app counts the same way (Engine/Documents/NoteSymbols.cs).</summary>
        private int CaretSymbol => Editor.Document.ContentStart.GetOffsetToPosition(Editor.CaretPosition);

        private void PutCaretAtSymbol(int symbol)
        {
            if (Editor.Document.ContentStart.GetPositionAtOffset(symbol) is TextPointer p) Editor.CaretPosition = p;
        }

        /// <summary>A drag that must not be serialized. A float drag re-parents the Floater between paragraphs on
        /// every mouse move (ReanchorFloater) and appends anchor paragraphs as it goes (GrowAnchorsTo);
        /// walking the whole TextContainer with TextRange.Save while that is in flight asks the
        /// RichTextBox's TSF text store for offsets that no longer map to a node, and WPF answers with
        /// Environment.FailFast - a hard kill with exit code 0, no exception and no Windows error report,
        /// which is exactly why the app "just closes" with nothing to catch (see the FailFast note in
        /// GrowAnchorsTo).
        ///
        /// It only bites when the pointer pauses mid-gesture: continuous movement keeps restarting the
        /// 2 second timer, so a drag that stops moving for two seconds while the button is still down is
        /// the case that fires.</summary>
        private bool EditorGestureInFlight => _dragFloater != null || _armedObject != null || _dragDial != null;

        /// <summary>The note as it is stored, its text, and the sketches and recordings it holds.</summary>
        private byte[] EditorContentForSave(List<Attachment> attachments, out string bodyText)
        {
            // Markdown notes store their source text, not a XamlPackage. The blob and the
            // search projection are the same bytes (Markdown.cs).
            if (CurrentIsMarkdown) return MarkdownBlobFromEditor(out bodyText);

            // Marks sketches and stores recording chips as marked pictures, so both survive
            // the note format (Editor.RecordingStore.cs, Services/Attachments.cs).
            byte[] blob = SerializeRichDocument(attachments);
            bodyText = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;

            // Syntax colors are a transient view over the user's real formatting and must not
            // be stored. They used to be stripped off the LIVE document before this serialize
            // and repainted after, which meant a full clear and re-tokenize of the whole note
            // inside every 2 second autosave - the thing that made a long highlighted script
            // crawl while being edited. The editor now keeps its paint and its incremental
            // cache, and the colors come out of the stored bytes instead (SyntaxStrip.cs).
            return _syntaxHighlight ? SyntaxStrip.Remove(blob, SyntaxPalette()) : blob;
        }

        /// <summary>Syntax colors are being painted, which is no edit.</summary>
        private bool IsPaintingEditor => _applyingSyntax;

        /// <summary>A note this editor can show and not keep whole. The RichTextBox keeps everything; the
        /// Linux app's has no way to take over the sketches and recordings of versions before 1.6.0.</summary>
        private static bool NoteIsViewOnly => false;
        private static string ViewOnlyReason => "";

        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_swappingChips) return;   // a save or load trading chips for markers (Editor.RecordingStore.cs)
            if (e.UndoAction is UndoAction.Undo or UndoAction.Redo)
            {
                RestoreUndonePictures();
                RecheckSyntaxColors();    // SyntaxHighlighting.cs
            }
            OnEditorEdited();             // Notes.Document.cs
        }

        /// <summary>Undo and redo bring pictures back without their bitmaps (Services/PictureUndo.cs). When one
        /// can't be brought back, the stored note goes into the history before a save replaces it.</summary>
        private void RestoreUndonePictures()
        {
            if (PictureUndo.Restore(Containers(Editor.Document).Select(c => c.Child)) == 0) return;
            try
            {
                NoteStore.Snapshot(_currentId, force: true);
                FlashStatus(Loc("Str_St_PictureNotRestored"));
            }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
            {
                _statusTimer.Stop();
                StatusText.Text = string.Format(Loc("Str_St_SaveFailed"), ex.Message);
            }
        }
    }
}
