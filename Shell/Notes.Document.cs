using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Open/save a note, reading position, and dirty tracking.
    public partial class MainWindow
    {
        // ---- Open / save ----

        private void OpenNote(long id)
        {
            if (_currentId >= 0 && id != _currentId && !SaveCurrentNote(refreshList: false)) return;
            // A trashed note opens too, read-only (Trash.cs): reading what you threw away is
            // the whole point of a trash, and restore is one right-click away.
            var meta = _notes.FirstOrDefault(n => n.Id == id)
                    ?? _trashNotes.FirstOrDefault(n => n.Id == id);
            // Replacement or Undo can remove the open note from the current search results.
            // Reload it by identity so a later edit cannot save the outgoing document again.
            // A tab reaches its note the same way when the search has filtered it out of the list.
            if (meta == null && (id == _currentId || _tabs.Contains(id))) meta = NoteStore.GetNote(id);
            if (meta == null) return;

            CancelPendingFontSize();
            _fontSizeDragging = false;

            // Record the note being left BEFORE _currentId moves on. Every navigation in the app
            // funnels through here, which is the whole reason back/forward can be complete
            // without each call site opting in (NoteHistory.cs).
            if (_currentId >= 0 && _currentId != id) RecordNav(_currentId);

            SaveNotePosition();   // remember where the outgoing note was left (1.1.1)

            using var documentLoad = new NoteDocumentLoad(Editor);
            _loadingNote = true;
            try
            {
                _loadFailed = false;
                _loadError = "";
                _currentId = id;
                // Remembered for the next launch (OpenStartupNote). Demo sessions must
                // never touch real settings.
                if (NoteStore.DemoDbFile == null)
                    App.SetSetting("LastNote", $"{NoteStore.ActiveDbFile}|{id}");
                TitleBox.Text = meta.Title;

                DeselectImage();          // ImageResize.cs (handles must not outlive the document swap)
                StopEmbeddedPlayback();   // Editor.Dictation.cs (same reason - and audio from the note
                                          // you just navigated away from must not keep playing)
                Editor.Document.Blocks.Clear();
                var blob = NoteStore.LoadContent(id);
                // Content type decides how the blob is read (1.3.0). It comes off the row metadata
                // rather than a second query, and must be set before the load so a markdown blob is
                // never handed to the XamlPackage deserializer.
                _currentFormat = meta.Format;
                SetTrashReadOnly(meta.IsDeleted);   // Trash.cs - before ApplyFormatMode, which reads it
                if (CurrentIsMarkdown)
                {
                    LoadMarkdownIntoEditor(blob);   // Markdown.cs
                }
                else if (blob != null)
                {
                    var range = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd);
                    using var ms = new MemoryStream(blob);
                    try
                    {
                        range.Load(ms, DataFormats.XamlPackage);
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
                NormalizeThemeColors(Editor.Document);   // Editor.cs (default text follows the live theme)
                NormalizeContentFont(Editor.Document);   // Fonts.cs (baked save-time font must not defeat the ContentFont slot)
                ApplyImageQuality(Editor.Document);      // ImageResize.cs (Fant scaling on loaded images)
                ApplyFloatCursors(Editor.Document);      // Editor.Float.cs (grab hand on already-floated objects)
                EnsureEditableTail();   // Editor.cs (rule/table as last block traps the caret)
                ApplyFormatMode();      // Markdown.cs (hide the format bar over a plain-text note)
                LoadSyntaxHighlightState(meta.SyntaxHighlight);   // SyntaxHighlighting.cs (per-note flag, off by default)
                ApplyWordWrap(_wordWrap);   // Editor.cs (re-assert the word-wrap page width after the load)
                ApplyNoteTextDirection();   // NoteTextDirection.cs (each line reads its own way)
            }
            catch (Exception ex)
            {
                // Stopped part way, the editor holds some of the note and not the rest: keep that from being saved over it.
                _loadFailed = true;
                _loadError = ex.Message;
                throw;
            }
            finally { _loadingNote = false; }
            _dirty = false;
            SetSaveState(SaveIndicator.Saved, meta.Modified);   // SaveState.cs
            ApplySpellCheck(meta.SpellCheck);   // Editor.cs (per-note flag, off by default)
            RefreshFindAfterNoteLoad();   // one search over the final document, never its load notifications
            ApplyTitleColor(meta);
            RefreshBacklinks();   // Backlinks.cs - "linked from" is per note, so it reloads with one
            ShowEditor(true);
            OnNoteOpenedInEditor(meta);   // NoteTabs.cs - its tab, or its tab comes forward
            RefreshOutline();     // Headings.cs - the outline is per note too
            // The TextSelection object SURVIVES Blocks.Clear() + range.Load and renormalizes its
            // pointers into the NEW note's content - so switching notes could carry a ghost
            // selection that highlighted arbitrary text in the note being opened (seen as opaque
            // blocks over the words, 2026-08-08). Collapse it before restoring the position;
            // RestoreNotePosition only collapses it when a saved caret exists.
            Editor.Selection.Select(Editor.Document.ContentStart, Editor.Document.ContentStart);
            RestoreNotePosition(id);   // reopen where the note was left, not at the top (1.1.1)
            UpdatePreviewState();   // Preview.cs (md/html detection for this note)
            RestorePreviewMode();   // Preview.cs (the mode last picked, on a note that can preview)
            LinkSketchPayloads(id);   // SketchPad: re-attach sketch strokes to their images (Editor.cs)
            if (!CurrentIsMarkdown && !_loadFailed) ReviveRecordings(id);   // Editor.RecordingStore.cs
            // Last, so the message is not overwritten by anything above it.
            if (_currentInTrash) StatusText.Text = Loc("Str_St_InTrash");
            if (_loadFailed) StatusText.Text = string.Format(Loc("Str_St_NoteLoadFailed"), _loadError);
        }

        // ---- Remembered reading position (1.1.1, #8 follow-up) ----
        // The caret offset and scroll are saved when a note is left (note switch, alt-tab)
        // and restored on open, so a long running note reopens at the spot you were working
        // instead of the top. Position-only changes never touch the modified stamp.

        private void SaveNotePosition()
        {
            if (_currentId < 0 || !NoteStore.IsOpen) return;
            int caret = Editor.Document.ContentStart.GetOffsetToPosition(Editor.CaretPosition);
            NoteStore.SetNotePosition(_currentId, caret, Editor.VerticalOffset);
        }

        /// <summary>Invalidates in-flight scroll-restore retry chains. The id guard alone is not
        /// enough: switch A to B and back to A inside the retry window and the FIRST chain wakes
        /// up (id matches again), yanks the scroll, and runs concurrently with the second.</summary>
        private int _restoreToken;

        private void RestoreNotePosition(long id)
        {
            int token = ++_restoreToken;
            var (caret, scroll) = NoteStore.GetNotePosition(id);
            if (caret > 0 &&
                Editor.Document.ContentStart.GetPositionAtOffset(caret) is TextPointer p)
                Editor.CaretPosition = p;
            if (scroll > 0)
            {
                // Deferred AND retried. The freshly loaded document has no layout yet, so an
                // immediate scroll clamps to 0 - and a LARGE document keeps formatting in the
                // background, so its scrollable extent GROWS for a while after Loaded fires. The
                // old single deferred scroll was clamped to however much had formatted by that
                // moment, which on a 6000-line note was roughly the first quarter - reported as
                // "position memory stops working on big notes" (#16, MrPapaya-JRR). Retry on a
                // short timer until the target offset is reachable, the extent stops growing, or
                // the user switches notes; small notes still land on the first try.
                double lastExtent = -1; int tries = 0;
                void TryScroll()
                {
                    if (_currentId != id || token != _restoreToken) return;   // switched away or superseded: stop
                    Editor.ScrollToVerticalOffset(scroll);
                    bool reached = Editor.VerticalOffset >= scroll - 1;
                    bool growing = Editor.ExtentHeight > lastExtent + 1;
                    lastExtent = Editor.ExtentHeight;
                    if (reached || (!growing && tries >= 5) || ++tries >= 100) return;
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    t.Tick += (_, _) => { t.Stop(); TryScroll(); };
                    t.Start();
                }
                Dispatcher.BeginInvoke(new Action(TryScroll), DispatcherPriority.Loaded);
            }
        }

        /// <summary>Colors the open note's title box (concrete brush) or restores the
        /// theme-reactive default when the note has no title color.</summary>
        private void ApplyTitleColor(Note meta)
        {
            if (!SystemParameters.HighContrast && meta.TitleBrush is Brush b) TitleBox.Foreground = b;
            else TitleBox.SetResourceReference(ForegroundProperty, "TextBrush");
        }

        private void OnSystemContrastChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName != nameof(SystemParameters.HighContrast)) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RefreshList(preserveScroll: true);
                var current = _notes.FirstOrDefault(n => n.Id == _currentId)
                    ?? _trashNotes.FirstOrDefault(n => n.Id == _currentId);
                if (current != null) ApplyTitleColor(current);
            }));
        }

        /// <summary>Persists the open note (title, XamlPackage blob, plain text for search).</summary>
        private bool SaveCurrentNote(bool refreshList = true)
        {
            try { return SaveCurrentNoteCore(refreshList); }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException || ex is IOException ||
                ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                _dirty = true;
                SetSaveState(SaveIndicator.Failed);   // SaveState.cs
                _statusTimer.Stop();
                StatusText.Text = string.Format(Loc("Str_St_SaveFailed"), ex.Message);
                return false;
            }
        }

        private bool SaveCurrentNoteCore(bool refreshList)
        {
            FlushPendingFontSize();
            _saveTimer.Stop();
            if (_currentId < 0 || !_dirty) return true;
            if (!NoteStore.IsOpen || NoteStore.IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            if (_loadFailed) return false;

            // NEVER serialize mid-drag. A float drag re-parents the Floater between paragraphs on
            // every mouse move (ReanchorFloater) and appends anchor paragraphs as it goes
            // (GrowAnchorsTo); walking the whole TextContainer with TextRange.Save while that is in
            // flight asks the RichTextBox's TSF text store for offsets that no longer map to a
            // node, and WPF answers with Environment.FailFast - a hard kill with exit code 0, no
            // exception and no Windows error report, which is exactly why the app "just closes"
            // with nothing to catch (see the FailFast note in GrowAnchorsTo).
            //
            // It only bites when the pointer pauses mid-gesture: continuous movement keeps
            // restarting the 2 second timer, so a drag that stops moving for two seconds while the
            // button is still down is the case that fires. Deferred, not dropped - the release
            // handler marks the note dirty again and the save lands immediately after the drop.
            if (_dragFloater != null || _armedObject != null || _dragDial != null)
            {
                _saveTimer.Start();
                return false;
            }

            byte[] blob;
            string bodyText;
            var attachments = new System.Collections.Generic.List<Attachment>();
            if (CurrentIsMarkdown)
            {
                // Markdown notes store their source text, not a XamlPackage. The blob and the
                // search projection are the same bytes (Markdown.cs).
                blob = MarkdownBlobFromEditor(out bodyText);
            }
            else
            {
                // Marks sketches and stores recording chips as marked pictures, so both survive
                // the note format (Editor.RecordingStore.cs, Services/Attachments.cs).
                blob = SerializeRichDocument(attachments);
                bodyText = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;

                // Syntax colors are a transient view over the user's real formatting and must not
                // be stored. They used to be stripped off the LIVE document before this serialize
                // and repainted after, which meant a full clear and re-tokenize of the whole note
                // inside every 2 second autosave - the thing that made a long highlighted script
                // crawl while being edited. The editor now keeps its paint and its incremental
                // cache, and the colors come out of the stored bytes instead (SyntaxStrip.cs).
                if (_syntaxHighlight) blob = SyntaxStrip.Remove(blob, SyntaxPalette());
            }
            // Sketch text labels ride at the END of the stored plain text (Editor.Sketch.cs), so
            // a labeled diagram is searchable without its labels ever displacing the snippet.
            string sketchLabels = CollectSketchLabelText();
            string storedPlain = sketchLabels.Length == 0 ? bodyText : bodyText + "\n" + sketchLabels;
            // Read BEFORE the save and the row sync below, which are the two things that destroy
            // the old title. Wikilinks target titles, so a rename orphans every link that named
            // this note, and WikiRename.cs offers to rewrite them once the box is done with.
            string titleWas = NoteStore.GetNote(_currentId)?.Title ?? "";   // the store, not _notes: a search can leave the open note out of the list
            NoteStore.SaveEditorState(_currentId, TitleBox.Text, blob, storedPlain,
                WikiLinks.Parse(bodyText), attachments, _dropLegacyRecordings);
            // The note is on disk from here on. Mark it saved now, so a failure in the strip
            // refresh below can never report "Save failed" for a save that landed.
            _dirty = false;
            SetSaveState(SaveIndicator.Saved);   // SaveState.cs
            if (!CurrentIsMarkdown) OnRichDocumentSaved();
            RecordRename(_currentId, titleWas, TitleBox.Text);   // WikiRename.cs
            // Wikilinks are re-derived from the text every save, so an edge appears the moment a
            // link is typed and disappears the moment it is deleted. Parsed from bodyText, NOT
            // storedPlain: the sketch labels appended to the stored copy are diagram captions, and
            // a "[[...]]" typed into a drawing is not a link between notes.
            try { RefreshBacklinks(); }   // Backlinks.cs - a rename or a new inbound link changes the strip
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException || ex is InvalidOperationException)
            {
                // A stale strip is cosmetic; the next save or note switch rebuilds it. Skipping the
                // row sync below over it would leave the sidebar showing the old title.
            }
            // No repaint here any more. The document was never unpainted, so there is nothing to
            // restore and the incremental cache is still warm.

            // ALWAYS sync the in-memory row too: OpenNote reads titles from this list, so
            // a stale row resurrected the old title on the next visit and the following
            // save wrote it back over the real one (the "title never saved" bug).
            //
            // BOTH lists: ReconcileSidebar keeps the EXISTING row object when its display
            // data is unchanged, so _sidebarItems can hold an OLDER instance than _notes.
            // A refreshList:false save (note switch, alt-tab) repaints via Items.Refresh -
            // updating only the _notes instance redrew the stale displayed row, and since
            // that save cleared _dirty, the 2s timer's full refresh never ran either, so
            // a new title/snippet never appeared in the sidebar.
            string plain = storedPlain.TrimStart();   // matches the DB's substr snippet, labels included
            int nl = plain.IndexOfAny(['\r', '\n']);
            if (nl >= 0) plain = plain[..nl];
            string snippet = plain.Length > 120 ? plain[..120] : plain;
            foreach (var meta in new[] { _notes.FirstOrDefault(n => n.Id == _currentId),
                                         _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == _currentId) })
                if (meta != null)
                {
                    meta.Title = TitleBox.Text;
                    meta.Modified = DateTime.Now;
                    meta.Snippet = snippet;
                    meta.DetectedMarkdown = DetectMarkdownGlobally && PreviewDocument.IsMarkdown(bodyText);
                }

            if (refreshList)
            {
                // Autosave updates the visible row but must never behave like a new
                // search/sort and throw the reader back to the top of the sidebar.
                RefreshList(preserveScroll: true);
            }
            else
            {
                // Repaint the rows in place so the sidebar text stays accurate.
                _syncingSelection = true;
                NotesList.Items.Refresh();
                _syncingSelection = false;
                GroupsChanged?.Invoke();
            }
            UpdatePreviewState(preserveScroll: true);   // Preview.cs (re-detect + refresh an open pane)
            return true;
        }

        /// <summary>Whether the open note may be changed: not in the Trash, and its database not
        /// held read-only by another writer. Every custom editor mutation asks this first, because
        /// they edit the document directly and the RichTextBox's own read-only flag only stops
        /// typing and the built-in commands.</summary>
        private bool CanEditCurrentNote(bool explain = true)
        {
            if (_currentId < 0) return false;
            if (!_currentInTrash && !NoteStore.IsReadOnly) return true;
            if (explain)
                StatusText.Text = _currentInTrash ? Loc("Str_St_InTrash") : string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner);
            return false;
        }

        /// <summary>True, after saying why, when the notepad is held read-only by another writer.
        /// The store ignores every write then, so a command that carried on would confirm a change
        /// that never happened.</summary>
        private bool RefuseReadOnly()
        {
            if (!NoteStore.IsReadOnly) return false;
            FlashStatus(string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner));
            return true;
        }

        private void MarkDirty()
        {
            // A trashed note or a read-only database: nothing done on screen may reach the save,
            // and a dirty flag that can never save would also block switching notes.
            if (_loadingNote || _applyingSyntax || _applyingDirection || _currentId < 0 || _currentInTrash || NoteStore.IsReadOnly) return;
            _dirty = true;
            SetSaveState(SaveIndicator.Unsaved);   // SaveState.cs
            _lastActionWasOrg = false;   // a text edit is now the most recent undoable thing (ActionUndo.cs)
            _saveTimer.Stop();
            _saveTimer.Start();
            QueueSyntaxHighlighting();
        }

        private void TitleBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            MarkDirty();
            if (!_loadingNote) RenameActiveTab(TitleBox.Text);   // NoteTabs.cs
        }
        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_swappingChips) return;   // a save or load trading chips for markers (Editor.RecordingStore.cs)
            MarkDirty();
            QueueOutlineRefresh();   // Headings.cs (debounced; no-op while the pane is closed)
            // Only marks the find bar's flattened copy of the note stale - it does not re-walk
            // anything unless the bar is open and a match is actually being asked for
            // (FindBar.cs).
            InvalidateFindCache();
            QueuePreviewRefresh();
        }

        // Clicking the note title jumps the view back to the top of the note (Dantex's
        // suggestion, Opera-style). Preview only scrolls the editor viewport - the click
        // still lands in the TextBox for title editing, and the editor caret stays put.
        private void TitleBox_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
            => Editor.ScrollToHome();

    }
}
