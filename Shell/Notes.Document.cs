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
            // While the list still has to catch up with another device, its title could be the old one.
            var meta = _listIsOld ? NoteStore.GetNote(id)
                    : _notes.FirstOrDefault(n => n.Id == id)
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

            using var documentLoad = BeginDocumentLoad();   // what this puts in the editor is never an undo step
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

                LoadIntoEditor(id, meta);   // Editor.Document.cs, or Linux/Editor.Linux.cs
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
            CollapseSelection();   // Editor.Document.cs - RestoreNotePosition only does it when a saved caret exists
            RestoreNotePosition(id);   // reopen where the note was left, not at the top (1.1.1)
            UpdatePreviewState();   // Preview.cs (md/html detection for this note)
            RestorePreviewMode();   // Preview.cs (the mode last picked, on a note that can preview)
            ReattachPayloads(id);   // Editor.Document.cs (sketch strokes and recordings)
            // Last, so the message is not overwritten by anything above it.
            if (NoteIsViewOnly) StatusText.Text = ViewOnlyReason;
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
            NoteStore.SetNotePosition(_currentId, CaretSymbol, Editor.VerticalOffset);
        }

        /// <summary>Invalidates in-flight scroll-restore retry chains. The id guard alone is not
        /// enough: switch A to B and back to A inside the retry window and the FIRST chain wakes
        /// up (id matches again), yanks the scroll, and runs concurrently with the second.</summary>
        private int _restoreToken;

        private void RestoreNotePosition(long id)
        {
            int token = ++_restoreToken;
            var (caret, scroll) = NoteStore.GetNotePosition(id);
            if (caret > 0) PutCaretAtSymbol(caret);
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

        /// <summary>Gives the open note's title its color, or the theme's when the note has none (NoteTitleTrim.cs, PaintTitle).</summary>
        private void ApplyTitleColor(Note meta)
        {
            TitleStroke.Owner = meta.StrokeOwner;
            TitleStroke.Ink = meta.TitleBrush;
            TitleStroke.Refresh();
            PaintTitle();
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
                foreach (var tab in _tabs.Tabs) tab.Notify();   // the open one's letters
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

        // Which stored note the one in the editor came from. In a notepad with sync a save replaces no other.
        private string? _openStamp;

        private bool SaveCurrentNoteCore(bool refreshList)
        {
            FlushPendingFontSize();
            _saveTimer.Stop();
            if (_currentId < 0 || !_dirty) return true;
            if (!NoteStore.IsOpen || NoteStore.IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            if (_loadFailed) return false;

            // NEVER serialize mid-drag (EditorGestureInFlight, Editor.Document.cs). Deferred, not
            // dropped: the release handler marks the note dirty again and the save lands
            // immediately after the drop.
            if (EditorGestureInFlight)
            {
                _saveTimer.Start();
                return false;
            }

            var attachments = new System.Collections.Generic.List<Attachment>();
            byte[] blob = EditorContentForSave(attachments, out string bodyText);   // Editor.Document.cs
            // Sketch text labels ride at the END of the stored plain text (Editor.Sketch.cs), so
            // a labeled diagram is searchable without its labels ever displacing the snippet.
            string sketchLabels = CollectSketchLabelText();
            string storedPlain = sketchLabels.Length == 0 ? bodyText : bodyText + "\n" + sketchLabels;
            // Read BEFORE the save and the row sync below, which are the two things that destroy
            // the old title. Wikilinks target titles, so a rename orphans every link that named
            // this note, and WikiRename.cs offers to rewrite them once the box is done with.
            string titleWas = NoteStore.GetNote(_currentId)?.Title ?? "";   // the store, not _notes: a search can leave the open note out of the list
            var before = NoteStore.ListMarkNow();
            bool listHolds = false;
            try
            {
                _openStamp = NoteStore.SaveEditorState(_currentId, TitleBox.Text ?? "", blob, storedPlain,
                    WikiLinks.Parse(bodyText), attachments, _dropLegacyRecordings, _openStamp);
                listHolds = ListStillHolds(before, titleWas);
            }
            catch (NoteChangedException)
            {
                SaveBeside(blob, storedPlain, WikiLinks.Parse(bodyText), attachments);   // NoteSyncing.cs
                titleWas = TitleBox.Text ?? "";   // it's another note, and nobody renamed one
            }
            // The note is on disk from here on. Mark it saved now, so a failure in the strip
            // refresh below can never report "Save failed" for a save that landed.
            _dirty = false;
            SetSaveState(SaveIndicator.Saved);   // SaveState.cs
            if (!CurrentIsMarkdown) OnRichDocumentSaved();
            RecordRename(_currentId, titleWas, TitleBox.Text ?? "");   // WikiRename.cs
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
            //
            // The same words as NoteStore.List would give the row, because after most autosaves nothing reads it again.
            string snippet = NoteStore.FirstLine(storedPlain);
            bool markdown = DetectMarkdownGlobally && PreviewDocument.IsMarkdown(storedPlain);
            foreach (var meta in new[] { _notes.FirstOrDefault(n => n.Id == _currentId),
                                         _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == _currentId) })
                if (meta != null)
                {
                    meta.Title = TitleBox.Text ?? "";
                    meta.Modified = DateTime.Now;
                    meta.Snippet = snippet;
                    meta.DetectedMarkdown = markdown;
                }

            if (refreshList && listHolds)
            {
                StatusText.Text = DefaultStatus();   // it can still say that the save before this one failed
                GroupsChanged?.Invoke();
            }
            else if (refreshList)
            {
                // Autosave updates the visible row but must never behave like a new
                // search/sort and throw the reader back to the top of the sidebar.
                RefreshList(preserveScroll: true);
            }
            else
            {
                // Repaint the rows in place so the sidebar text stays accurate.
                RepaintRows();
                GroupsChanged?.Invoke();
            }
            UpdatePreviewState(preserveScroll: true);   // Preview.cs (re-detect + refresh an open pane)
            return true;
        }

        /// <summary>Right after a save of the open note: whether the notes list is as it was read, but for this note's row, which
        /// can't have moved while the title is the same. Otherwise somebody wrote something else in between, or a search has to
        /// look at the new text. In a notepad with thousands of notes, reading it all again on every pause in typing holds up the
        /// typing.</summary>
        private bool ListStillHolds(NoteStore.ListMark before, string titleWas)
        {
            var now = NoteStore.ListMarkNow();
            if (now.WrittenElsewhere != before.WrittenElsewhere) return false;   // in the middle of the save
            if (_mentionsMark == before) _mentionsMark = now;   // Backlinks.cs
            if (_listMark != before || HasGlobalSearch || titleWas != (TitleBox.Text ?? "")) return false;
            _listMark = now;
            return true;
        }

        /// <summary>Whether the open note may be changed: not in the Trash, and its database not
        /// held read-only by another writer. Every custom editor mutation asks this first, because
        /// they edit the document directly and the RichTextBox's own read-only flag only stops
        /// typing and the built-in commands.</summary>
        private bool CanEditCurrentNote(bool explain = true)
        {
            if (_currentId < 0) return false;
            if (!_currentInTrash && !NoteIsViewOnly && !NoteStore.IsReadOnly) return true;
            if (explain)
                StatusText.Text = _currentInTrash ? Loc("Str_St_InTrash")
                    : NoteStore.IsReadOnly ? string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner) : ViewOnlyReason;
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
            if (_loadingNote || IsPaintingEditor || IsApplyingDirection || _currentId < 0 || _currentInTrash || NoteIsViewOnly || NoteStore.IsReadOnly) return;
            _dirty = true;
            SetSaveState(SaveIndicator.Unsaved);   // SaveState.cs
            _lastActionWasOrg = false;   // a text edit is now the most recent undoable thing (ActionUndo.cs)
            _saveTimer.Stop();
            _saveTimer.Start();
            QueueSyntaxHighlighting();
        }

        private void TitleBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            MarkDirty();
            if (!_loadingNote) RenameActiveTab(TitleBox.Text ?? "");   // NoteTabs.cs
        }

        /// <summary>The note's text or formatting changed, by typing or by a command.</summary>
        private void OnEditorEdited()
        {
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
