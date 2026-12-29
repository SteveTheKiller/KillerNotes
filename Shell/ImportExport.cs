using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // The file boundary. KillerNotes itself is a database - the notepad - but it can
    // pull ordinary files in as notes and push notes back out as ordinary files.
    //   Import: Ctrl+O, or drop files on the sidebar / empty editor space.
    //           .txt/.log/.md become text notes; .html/.htm notes carry the source
    //           (the preview renders it); .rtf loads with formatting; images become
    //           image notes; .knote/.kndb route to the share import paths (Sharing.cs).
    //   Export: F8 or right-click > "Export note as..." - .txt, .rtf, or .html.
    public partial class MainWindow
    {
        private static readonly string[] TextExts = [".txt", ".log", ".md", ".markdown"];
        private static readonly string[] HtmlExts = [".html", ".htm"];

        /// <summary>Set around the sidebar drag-OUT so dropping a note back onto the
        /// list, the editor, or the empty state does not re-import its own temp
        /// .knote as a duplicate.</summary>
        private bool _noteDragOut;

        // ---- Import ----

        /// <summary>Doc types ImportFiles handles beyond images (images stay inline-droppable).</summary>
        private static bool IsDocImport(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return TextExts.Contains(ext) || HtmlExts.Contains(ext) || ext == ".rtf" ||
                   ext == ".knote" || ext == ".kndb";
        }

        private void OpenFilesDialog()   // Ctrl+O
        {
            if (!NoteStore.IsOpen) return;
            var dlg = new Controls.FileDialog(Controls.FileDialogMode.Open)
            {
                Multiselect = true,
                Filter = Loc("Str_Filter_Open"),
            };
            if (dlg.ShowDialog(this) != true) return;
            ImportFiles(dlg.FileNames);
        }

        /// <summary>Each file becomes its own note (titled by filename); .knote/.kndb go
        /// through the share paths. Unknown extensions are read as text if possible.</summary>
        private void ImportFiles(string[] paths)
        {
            if (!NoteStore.IsOpen) return;
            if (!SaveCurrentNote(refreshList: false)) return;

            int made = 0;
            long lastId = -1;
            foreach (string path in paths)
            {
                try
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext == ".kndb") { AddSharedDatabase(path); continue; }   // Sharing.cs
                    if (ext == ".knote") { ImportSharedNote(path); continue; }   // Sharing.cs

                    // Markdown and text take the folder import's rules (Sharing.cs, 1.6.0): front
                    // matter, Markdown as written, and a file already in opens its note.
                    long id = ext == ".rtf" ? ImportRtf(path)
                            : ImgExts.Contains(ext) ? ImportImage(path)
                            : ext is ".md" or ".markdown" or ".txt" ? ImportTextFile(path)
                            : ImportText(path);
                    if (id >= 0) { made++; lastId = id; }
                }
                catch (Exception ex)
                {
                    StatusText.Text = string.Format(Loc("Str_St_ImportFailedFile"),
                        Path.GetFileName(path), ex.Message);
                }
            }
            if (made == 0) return;

            SearchBox.Text = "";   // a filtered list would hide the imports
            RefreshList();
            OpenNote(lastId);
            _syncingSelection = true;
            NotesList.SelectedItem = _notes.FirstOrDefault(x => x.Id == lastId);
            _syncingSelection = false;
            StatusText.Text = made == 1
                ? Loc("Str_St_Imported1")
                : string.Format(Loc("Str_St_ImportedN"), made);
        }

#if NET48   // Linux/ImportExport.Linux.cs has the Linux app's
        /// <summary>Serializes a built document into a brand-new note. The editor's font
        /// is stamped on the root so code-built notes (imports, demo data) do not bake
        /// the FlowDocument default serif into the blob.</summary>
        internal static long CreateNoteFromDocument(string title, FlowDocument doc)
        {
            doc.FontFamily = new FontFamily("Segoe UI");
            doc.FontSize = 13;
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            using var ms = new MemoryStream();
            range.Save(ms, DataFormats.XamlPackage);
            return NoteStore.Create(title, ms.ToArray(), range.Text);
        }

        // .txt/.log/.md and .html/.htm (html imports as SOURCE text - the preview pane
        // renders it, same as the markdown story: source in the editor, preview to view).
        private static long ImportText(string path)
        {
            var doc = new FlowDocument();
            foreach (string line in File.ReadAllLines(path))
                doc.Blocks.Add(new Paragraph(new Run(line)));
            if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
            return CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), doc);
        }

        internal static long ImportRtf(string path)
        {
            var doc = new FlowDocument();
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            using (var fs = File.OpenRead(path))
                range.Load(fs, DataFormats.Rtf);
            return CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), doc);
        }

        // PNG re-encode like InsertImageAtCaret: a decoded, frozen BitmapImage is the
        // only shape the XamlPackage serializer reliably persists.
        internal static long ImportImage(string path)
        {
            var raw = new BitmapImage();
            raw.BeginInit();
            raw.CacheOption = BitmapCacheOption.OnLoad;
            raw.UriSource = new Uri(path);
            raw.EndInit();
            raw.Freeze();

            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(raw));
            using var ms = new MemoryStream();
            enc.Save(ms);

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption  = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(ms.ToArray());
            bmp.EndInit();
            bmp.Freeze();

            var doc = new FlowDocument();
            var para = new Paragraph();
            para.Inlines.Add(new InlineUIContainer(new Image
            {
                Source   = bmp,
                MaxWidth = 640,
                Stretch  = Stretch.Uniform,
            }));
            doc.Blocks.Add(para);
            return CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), doc);
        }
#endif

        // ---- Drop targets (sidebar list; the empty state and editor route here too) ----

        private void NotesList_DragOver(object sender, DragEventArgs e)
        {
            AutoScrollNotesDuringDrag(e);        // Sidebar.cs: reach groups above or below the view
            if (HandleNoteDragOver(e)) return;   // Groups.cs: our own note = reorder (#4)
            if (HandleGroupDragOver(e)) return;  // Groups.cs: dragging a group = reorder / re-nest (1.1.0)
            if (!_noteDragOut && NoteStore.IsOpen &&
                e.Data.GetData(DataFormats.FileDrop) is string[] files &&
                files.Any(f => IsDocImport(f) || ImgExts.Contains(Path.GetExtension(f).ToLowerInvariant())))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        private void NotesList_Drop(object sender, DragEventArgs e)
        {
            if (HandleNoteDrop(e)) return;       // Groups.cs: reorder / move to group (#4)
            if (HandleGroupDrop(e)) return;      // Groups.cs: reorder / re-nest a group (1.1.0)
            if (_noteDragOut) return;   // our own drag-out landing back on the list
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            {
                ImportFiles(files);
                e.Handled = true;
            }
        }

        // ---- Export ----

        private void ExportNoteAs_Click(object sender, RoutedEventArgs e)
        {
            var n = ((sender as MenuItem)?.DataContext as Note) ?? SidebarSelectedNote();
            if (n != null) ExportNoteAs(n);
        }

        private void ExportOpenNote()   // F8
        {
            var n = _notes.FirstOrDefault(x => x.Id == _currentId);
            if (n != null) ExportNoteAs(n);
        }

        private bool _isExporting;   // a note whose recordings are being transcribed first

        private async void ExportNoteAs(Note n)
        {
            if (_isExporting) { StatusText.Text = Loc("Str_St_JobBusy"); return; }
            bool saved = SaveCurrentNote(refreshList: false);
            if (!saved && n.Id != _currentId) return;
            if (!saved && (_loadFailed || EditorGestureInFlight)) return;

            var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
            {
                FileName = SafeFileName(n.Title) + ".txt",
                Filter = Loc("Str_Filter_Save"),
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext != ".knote" && (saved ? NoteStore.GetFormat(n.Id) : _currentFormat) != Note.FormatMarkdown
                    && RecordingText.In(StoredForm(saved, n.Id), RecordingPayload) is { Count: > 0 } recordings)
                {
                    string? notepad = NoteStore.DatabaseId;
                    _isExporting = true;
                    if (await RecordingsAsSound(recordings, ext) is not { } asSound || NoteStore.DatabaseId != notepad) return;
                    // The note could be edited, or left, while they were transcribed.
                    if (_currentId == n.Id) saved = SaveCurrentNote(refreshList: false);
                    else if (!saved) return;
                    if (AsNodes(StoredForm(saved, n.Id)) is { } note)
                    {
                        bool leftOut = WriteWithRecordings(note, dlg.FileName, n.Title, asSound, RecordingText.Knowing(recordings, RecordingPayload));
                        StatusText.Text = string.Format(Loc(leftOut ? "Str_St_ExportedToImgSkip" : "Str_St_ExportedTo"), dlg.FileName);
                        return;
                    }
                }
                // .rtf and .html are rendered formats: a markdown note goes out converted from its
                // source, the same as the MCP export, never as its per-line source view.
                bool rendered = ext is ".rtf" or ".html";
                var doc = !saved ? OpenExportDocument(rendered) : rendered ? LoadExportDocument(n.Id) : LoadNoteDocument(n.Id);
                bool imagesSkipped = false;
                switch (ext)
                {
                    // Every format writes through AtomicFile: a failure partway (a full disk, a
                    // locked file) leaves whatever was already at that name untouched.
                    case ".rtf":
                        AtomicFile.Write(dlg.FileName, staged =>
                        {
                            using var fs = File.Create(staged);
#if NET48
                            WriteRtf(saved ? n.Id : null, doc, fs);
#else
                            WriteRtf(doc, fs);
#endif
                        });
                        break;
                    case ".html":
                        string html = DocumentToHtml(doc, n.Title);
                        AtomicFile.Write(dlg.FileName, staged => File.WriteAllText(staged, html, Encoding.UTF8));
                        break;
                    case ".md":
                        // Markdown notes: the editor is a per-line paragraph view of the source, so
                        // just dump its plain text - the walker would double-space that shape.
                        // Rich-text notes: run the FlowDocument through the markdown walker, which
                        // extracts inline images to a sibling <name>.assets/ folder.
                        if (saved ? NoteStore.GetFormat(n.Id) == Note.FormatMarkdown : CurrentIsMarkdown)
                        {
                            string source = DocumentText(doc);
                            AtomicFile.Write(dlg.FileName, staged => File.WriteAllText(staged, source, Encoding.UTF8));
                        }
                        else
                        {
                            imagesSkipped = MarkdownExport.Write(doc, dlg.FileName, RecordingPayload);
                        }
                        break;
                    case ".knote":
                        if (!saved) return;
                        // Full-fidelity shared-note format. No password prompt on this path
                        // (Sharing.cs > ShareNote_Click is the encrypted flow); the Save As
                        // path writes an unencrypted .knote the same way drag-out does, so a
                        // techs's fastest way to make a copy of a note as a file matches
                        // what they already get by dragging one out of the list.
                        NoteStore.ExportNote(n.Id, dlg.FileName, password: null);
                        break;
                    default:
                        string text = DocumentText(doc);
                        AtomicFile.Write(dlg.FileName, staged => File.WriteAllText(staged, text, Encoding.UTF8));
                        break;
                }
                StatusText.Text = imagesSkipped
                    ? string.Format(Loc("Str_St_ExportedToImgSkip"), dlg.FileName)
                    : string.Format(Loc("Str_St_ExportedTo"), dlg.FileName);
            }
            catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_ExportFailed"), ex.Message); }
            finally { _isExporting = false; }
        }

        /// <summary>A stored note as a tree, or null for one that our reader does not take but WPF opens.</summary>
        private static NoteNode? AsNodes(byte[]? package)
        {
            try { return package == null ? null : NotePackage.Read(package); }
            catch (InvalidDataException) { return null; }
        }

#if NET48
        /// <summary>A rich note as it is stored, or the open one with edits that could not be saved.</summary>
        private byte[]? StoredForm(bool saved, long id) => saved ? NoteStore.LoadContent(id) : SerializeRichDocument([]);

        private static FlowDocument RenderedMarkdown(string source) => MarkdownConvert.ToDocument(source, 14, tables: true);

        /// <summary>The open note with edits that could not be saved.</summary>
        private FlowDocument OpenExportDocument(bool rendered) =>
            rendered && CurrentIsMarkdown ? RenderedMarkdown(DocumentText(Editor.Document).Replace("\r\n", "\n")) : Editor.Document;

        private static string DocumentText(FlowDocument document) => new TextRange(document.ContentStart, document.ContentEnd).Text;

        /// <summary>A note as RTF. A rich one goes out as it is stored, because a loaded one has the theme's colors on its
        /// table lines, and those are nearly white in a dark theme. <paramref name="savedId"/> is null for the open note
        /// with edits that could not be saved.</summary>
        private void WriteRtf(long? savedId, FlowDocument document, Stream file)
        {
            byte[]? stored = savedId is { } id ? NoteStore.GetFormat(id) == Note.FormatMarkdown ? null : NoteStore.LoadContent(id)
                : CurrentIsMarkdown ? null : SerializeRichDocument([]);
            if (stored != null)
                try { WriteRtf(stored, file, RecordingPayload); return; }
                catch (InvalidDataException) { file.SetLength(0); }   // WPF opens some notes our reader does not
            WriteRtf(document, file);
        }

        internal static void WriteRtf(FlowDocument document, Stream file)
        {
            // Outside an editor a document has WPF's own font and size, and justified lines.
            if (document.Parent == null)
            {
                if (document.ReadLocalValue(FlowDocument.FontFamilyProperty) == DependencyProperty.UnsetValue) document.FontFamily = new FontFamily("Segoe UI");
                if (document.ReadLocalValue(FlowDocument.FontSizeProperty) == DependencyProperty.UnsetValue) document.FontSize = 13;
                if (document.ReadLocalValue(FlowDocument.TextAlignmentProperty) == DependencyProperty.UnsetValue) document.TextAlignment = TextAlignment.Left;
            }
            WriteRtf(SavePackage(document.ContentStart, document.ContentEnd), file, NoteStore.GetAttachment);
        }

        /// <summary>A note's package as RTF, by the writer the Linux app uses. A recording leaves what it says.</summary>
        internal static void WriteRtf(byte[] package, Stream file, Func<string, Attachment?> stored, bool part = false) =>
            NoteRtf.Write(WordsOf(stored).InPlaceOf(NotePackage.Read(package)), file, RtfPng, part);

        // RTF knows PNG and JPEG. Every other picture goes out as PNG, and one that WPF can't read is left out.
        private static byte[]? RtfPng(byte[] picture)
        {
            try
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(new MemoryStream(picture), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                using var file = new MemoryStream();
                png.Save(file);
                return file.ToArray();
            }
            catch { return null; }
        }

        /// <summary>A saved note as the .html and .rtf exports render it. A markdown note is
        /// converted from its source, as the MCP export does, rather than loaded as the
        /// per-line source view (which a legacy raw markdown blob cannot even load as).</summary>
        internal static FlowDocument LoadExportDocument(long id)
        {
            if (NoteStore.GetFormat(id) != Note.FormatMarkdown) return LoadNoteDocument(id);
            return RenderedMarkdown(MarkdownBlob.Decode(NoteStore.LoadContent(id) ?? []));
        }

        private static FlowDocument LoadNoteDocument(long id)
        {
            var doc = new FlowDocument();
            var blob = NoteStore.LoadContent(id);
            if (blob != null)
            {
                var range = new TextRange(doc.ContentStart, doc.ContentEnd);
                using var ms = new MemoryStream(blob);
                range.Load(ms, DataFormats.XamlPackage);
            }
            // Same normalization as the editor load: neutral baked colors drop away so
            // exports carry only DELIBERATE colors (the HTML shell styles the rest).
            NormalizeThemeColors(doc);
            return doc;
        }

        // ---- FlowDocument -> HTML ----
        // Deliberately small: paragraphs (the FontSize-2 bottom-border rule becomes <hr>),
        // lists, tables, bold/italic/underline/strike, monospace, text color/highlight,
        // and inline images (base64 PNG). Enough for notes, not a Word clone. The page is
        // styled from the live theme so the export looks like the app (and the theme text
        // color the XamlPackage bakes into runs stays readable).

        // Theme colors come from the live resources (Preview.cs BrushHex); the rendering
        // itself lives in Services/HtmlExport.cs.
        private string DocumentToHtml(FlowDocument doc, string title) =>
            HtmlExport.FromDocument(doc, title,
                BrushHex("PaneBrush", "#1c1c1c"),
                BrushHex("TextBrush", "#e0e0e0"),
                BrushHex("PrimaryBrush", "#B982E3"),
                BrushHex("CardBorderBrush", "#3a3a3a"));
#endif
    }
}
