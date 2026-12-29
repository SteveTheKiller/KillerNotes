// ═══════════════════════════════════════════════════════════
//  MARKDOWN NOTES  -  the second content type, and converting between them
// ═══════════════════════════════════════════════════════════
//
// A note is rich text (notes.format 0, content is a XamlPackage) or markdown (format 1, content
// is UTF-8 markdown text). Rich text is the default and every existing note is one.
//
// The editor control is the SAME RichTextBox for both. A markdown note is loaded as one
// Paragraph per line with no formatting, so everything already built on the FlowDocument keeps
// working untouched: FindBar's adorner walk, GlobalReplace, dictation, caret and scroll
// persistence, word wrap. Swapping in a TextBox for markdown notes would have forked all of it.
//
// Markdown tools write source characters rather than document formatting or embedded objects.
// Unsupported media objects remain blocked because their contents cannot survive a text save.
//
// Paragraph margins are zeroed for markdown. The rich-text default puts space between
// paragraphs, and since every line of markdown source is its own paragraph, that default
// double-spaces the file on screen and misrepresents what is in it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        // Content type of the note currently open in the editor. Set by OpenNote from the row
        // metadata, so it is never a second read of the database.
        private int _currentFormat;

        private bool CurrentIsMarkdown => _currentFormat == Note.FormatMarkdown;
        private bool UsesMarkdownTools => CurrentIsMarkdown || _docKind == DocKind.Markdown;

#if NET48   // Linux/Editor.Linux.cs loads and saves a markdown note itself
        // ---- Load / save ----

        /// <summary>Fills the editor from a markdown blob: one Paragraph per line, no
        /// formatting. A null or empty blob yields a single empty paragraph, not an empty
        /// document, so the caret has somewhere to land.</summary>
        private void LoadMarkdownIntoEditor(byte[]? blob)
        {
            MarkdownBlob.Fill(Editor.Document, MarkdownBlob.Decode(blob));
        }

        /// <summary>The open markdown note's body as it should be stored. The plain-text
        /// projection is the source itself, which is the point of the format: what is on disk is
        /// what the user typed. The blob wraps that source in a XamlPackage so builds older than
        /// this one can still open the note (MarkdownBlob.cs).</summary>
        private byte[] MarkdownBlobFromEditor(out string plain)
        {
            plain = MarkdownBlob.TextOf(Editor.Document);
            return MarkdownBlob.Encode(plain);
        }
#endif

        // ---- Mode gating ----

        /// <summary>Keep the same bar while adapting its tools to the note's source format.</summary>
        private void ApplyFormatMode()
        {
            if (FormatBar == null) return;
            FormatBar.Visibility = _currentInTrash ? Visibility.Collapsed : Visibility.Visible;
            UpdateFormatBarDensity(0);
            UpdatePreviewPickerVisibility();
            ClearTitleOfFormatBar();
        }

        /// <summary>True when the open note is markdown and therefore cannot hold the object the
        /// caller is about to insert. Says so in the status line, because a command that does
        /// nothing and explains nothing reads as a bug.
        ///
        /// Called from the four insertion points rather than from their click handlers, so the
        /// keyboard shortcut, the rail button, paste and drag-drop are all covered at once:
        /// InsertImageAtCaret, InsertTable, PrintSketchToNote, EmbedRecordingInNote.
        ///
        /// PrintDictationToNote is NOT guarded. It inserts plain text, which is exactly what a
        /// markdown note stores, so transcription keeps working; only embedding the audio does
        /// not. Killculator's print is text for the same reason and stays available.</summary>
        private bool RejectsObject()
        {
            if (!CurrentIsMarkdown) return false;
            StatusText.Text = Loc("Str_St_MarkdownNoObjects");
            return true;
        }

        // ---- Convert ----

        /// <summary>Creates a new markdown note. Without this the format is unreachable from a
        /// clean database: converting only works on a note that already exists.</summary>
        private void NewMarkdownNote_Click(object sender, RoutedEventArgs e)
            => CreateNewNote(focusTitle: true, format: Note.FormatMarkdown);

        private void ConvertFormat_Click(object sender, RoutedEventArgs e)
        {
            if (SingleCardNote() is not Note note) return;
            if (NoteStore.IsReadOnly)
            {
                StatusText.Text = string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner);
                return;
            }

            // Flush first. Converting from a stale blob would throw away whatever is on screen
            // but not yet saved, which for the open note is the most recent thing the user did.
            if (note.Id == _currentId && !SaveCurrentNote(refreshList: false)) return;

            if (note.IsMarkdown) ConvertToRich(note);
            else ConvertToMarkdown(note);
        }

        private void ConvertToMarkdown(Note note)
        {
            byte[]? blob = NoteStore.LoadContent(note.Id);
#if NET48
            var doc = new FlowDocument();
            if (blob != null)
            {
                using var ms = new MemoryStream(blob);
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.XamlPackage);
            }
            var losses = MarkdownConvert.Losses(doc);
#else
            var doc = blob is { Length: > 0 } ? Documents.NotePackage.Read(blob) : NoteContent.Empty;
            var losses = NoteMarkdown.Losses(doc);
#endif

            // Name what will not survive BEFORE anything is rewritten. An empty list still gets
            // a confirmation, because the conversion is not undoable through the editor's stack.
            string body = losses.Count == 0
                ? Loc("Str_Dlg_ToMarkdownBody")
                : Loc("Str_Dlg_ToMarkdownBody") + "\n\n" +
                  string.Join("\n", losses.Select(k => "- " + Loc(k)));

            var confirm = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_ToMarkdownHead"), note.Title),
                body,
                Loc("Str_Btn_Convert")) { Owner = GroupDialogOwner };
            if (!AskAbout([note.Id], confirm)) return;   // NoteSyncing.cs

            // Capture the original bytes BEFORE the rewrite so Ctrl+Z can put them back exactly.
            // A re-serialized document would not be byte-identical to what was stored.
            byte[] beforeBlob = blob ?? [];
#if NET48
            string beforePlain = new TextRange(doc.ContentStart, doc.ContentEnd).Text;

            string md = AsMarkdown(doc, blob);
#else
            string beforePlain = Documents.NoteText.Of(doc);
            string md = NoteMarkdown.Converted(doc, DetectMarkdownGlobally);
#endif
            NoteStore.SetFormat(note.Id, Note.FormatMarkdown, MarkdownBlob.Encode(md), md);
            PushConvertUndo(note, Note.FormatRich, beforeBlob, beforePlain);
            FinishConvert(note, Note.FormatMarkdown);
        }

        private void ConvertToRich(Note note)
        {
            byte[]? blob = NoteStore.LoadContent(note.Id);
            string md = MarkdownBlob.Decode(blob);

            // Markdown to rich loses nothing, so there is nothing to warn about. It is still
            // confirmed, because it rewrites the stored bytes and the editor cannot undo it.
            var confirm = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_ToRichHead"), note.Title),
                Loc("Str_Dlg_ToRichBody"),
                Loc("Str_Btn_Convert")) { Owner = GroupDialogOwner };
            if (!AskAbout([note.Id], confirm)) return;

            byte[] beforeBlob = blob ?? [];

#if NET48
            var doc = RichDocumentFromMarkdown(md, Editor.FontSize);
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            using var ms = new MemoryStream();
            range.Save(ms, DataFormats.XamlPackage);
            NoteStore.SetFormat(note.Id, Note.FormatRich, ms.ToArray(), range.Text);
#else
            var doc = KillerNotes.Screens.MarkdownView.ToNote(md, toKeep: true);
            NoteStore.SetFormat(note.Id, Note.FormatRich, Documents.NotePackage.Write(doc), Documents.NoteText.Of(doc));
#endif
            PushConvertUndo(note, Note.FormatMarkdown, beforeBlob, md);
            FinishConvert(note, Note.FormatRich);
        }

#if NET48
        /// <summary>The rich document a markdown note converts to. Pipe tables become real tables:
        /// the rich editor has them, and flattening them to loose paragraphs lost the structure.</summary>
        internal static FlowDocument RichDocumentFromMarkdown(string markdown, double fontSize)
            => MarkdownConvert.ToDocument(markdown, fontSize, tables: true);

        /// <summary>A rich note as a conversion stores it. One that holds markdown already keeps its text, by the code
        /// the other apps use (NoteMarkdown.Converted).</summary>
        private static string AsMarkdown(FlowDocument document, byte[]? stored)
        {
            string source = new TextRange(document.ContentStart, document.ContentEnd).Text;
            if (!DetectMarkdownGlobally || !MarkdownDetection.IsMarkdown(source)) return MarkdownConvert.FromDocument(document);
            try { if (stored != null) return NoteMarkdown.Converted(Documents.NotePackage.Read(stored), detects: true); }
            catch (InvalidDataException) { }   // WPF opens some notes our reader does not
            return MarkdownBlob.TextOf(document);
        }
#endif

        /// <summary>Registers the conversion as ONE app-level undo step (ActionUndo.cs), the same
        /// way a cross-note replace does. The original blob is restored verbatim rather than
        /// converted back: a round trip through the other format is lossy, so re-converting would
        /// hand back something subtly different from what the user had.</summary>
        private void PushConvertUndo(Note note, int beforeFormat, byte[] beforeBlob, string beforePlain)
        {
            long id = note.Id;
            PushUndo(() =>
            {
                if (NoteStore.IsReadOnly) return;
                NoteStore.SetFormat(id, beforeFormat, beforeBlob, beforePlain);
                var row = _notes.FirstOrDefault(n => n.Id == id)
                          ?? _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == id)
                          ?? NoteStore.GetNote(id);   // a search can leave the open note out of the list
                if (row != null) FinishConvert(row, beforeFormat);
                else
                {
                    RefreshList(preserveScroll: true);
                    GroupsChanged?.Invoke();
                }
            });
        }

        /// <summary>Shared tail: update both sidebar lists in place and reopen the note so the
        /// editor is showing the converted content rather than the pre-conversion document.</summary>
        private void FinishConvert(Note note, int format)
        {
            // BOTH lists, for the reason SaveCurrentNote spells out: ReconcileSidebar can leave
            // _sidebarItems holding an older instance than _notes.
            foreach (var meta in new[] { _notes.FirstOrDefault(n => n.Id == note.Id),
                                         _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == note.Id) })
                if (meta != null) { meta.Format = format; meta.Modified = DateTime.Now; }

            if (note.Id == _currentId)
            {
                _dirty = false;   // the store already holds the converted bytes
                OpenNote(note.Id);
            }
            RefreshList(preserveScroll: true);
            StatusText.Text = Loc(format == Note.FormatMarkdown
                ? "Str_St_ConvertedToMarkdown"
                : "Str_St_ConvertedToRich");
            GroupsChanged?.Invoke();
        }
    }
}
