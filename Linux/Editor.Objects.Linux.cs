// Pictures, pasting, dropping files and the editor's card. On Windows: Editor.Insert.cs, Editor.Clipboard.cs,
// ImageResize.cs, Editor.TableEdit.cs and the card's half of Editor.Float.cs.
using System.Globalization;
using System.Text;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Surface;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private readonly ContextMenu EditorCard = NoteCards.Menu();   // EditorCard.cs fills it as it opens

    private void InitObjects()
    {
        Editor.ContextMenu = EditorCard;
        Editor.PreviewMouseRightButtonDown += (_, e) =>
        {
            _ctxObject = Editor.Surface.PictureAt(e.GetPosition(Editor))?.At;
            _editorContextFromMouse = true;
        };
        Editor.ContextMenuOpening += (_, _) =>
        {
            // What was right-clicked belongs to this opening only, never to a later one by the keyboard.
            if (!_editorContextFromMouse) _ctxObject = null;
            _editorContextFromMouse = false;
            bool onObject = _ctxObject != null, hasText = Editor.Selection.Text.Any(c => !char.IsWhiteSpace(c));
            UpdateTableMenu(onObject);
            FillEditorCard(onObject, hasText, CtxRecording() != null);
        };
        Editor.Pasting = PasteObjects;
        (Editor.Surface.TextOnly, Editor.Surface.Holding, Editor.Surface.TakeIn) = (() => CurrentIsMarkdown, HeldAttachment, Remember);
        Editor.Surface.CopyFailed = () => FlashStatus(Loc("Str_St_ClipBusy"));
        Editor.Surface.CopyFormats = CopyFormats;
        Editor.Surface.GoingOut = note => CurrentIsMarkdown ? note : RecordingsAsText(note);   // ImportExport.Linux.cs
        Editor.Surface.Copied = SayWhatCopyLacks;
        Editor.AllowDrop = true;
        Editor.PreviewDragOver += (_, e) =>
        {
            if (NoteSurface.IsOwnDrag(e.DataTransfer)) return;   // text dragged in the notes; the note it is over says
            if (!_noteDragOut && !e.DataTransfer.Contains(DataFormat.File) && !e.DataTransfer.Contains(DataFormat.Bitmap) && !e.DataTransfer.Contains(DataFormat.Text)) return;
            // Text only goes into a note that can take it; files can still become notes of their own.
            bool textOnly = !e.DataTransfer.Contains(DataFormat.File) && !e.DataTransfer.Contains(DataFormat.Bitmap);
            e.DragEffects = _noteDragOut || (textOnly && !CanEditCurrentNote(explain: false)) ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        };
        Editor.PreviewDrop += (_, e) => { if (HandleEditorDrop(e)) e.Handled = true; };
    }

    // ---- The picture the card is about ----

    private NotePosition? _ctxObject;
    private bool _editorContextFromMouse;

    private bool PictureClicked => CtxPicture is { } picture && HeldBy(picture)?.Kind != AttachmentKind.Recording;
    private NoteNode? CtxPicture => _ctxObject is { } at ? Editor.Engine.PictureAt(at) : null;

    /// <summary>The sketch or recording that a picture stands for, or null for a plain picture.</summary>
    private Attachment? HeldBy(NoteNode picture) =>
        Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) ? HeldAttachment(hash) : null;

    private async void EditorCopyMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (PictureClicked && CtxPicture?.Picture is { } picture && Clipboard is { } clipboard)
        {
            try { await clipboard.SetBitmapAsync(new Bitmap(new MemoryStream(picture.Bytes))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { FlashStatus(Loc("Str_St_ClipBusy")); }
            return;
        }
        await Editor.Surface.Copy();
    }

    // ---- Putting pictures in ----

    // A markdown note stores text, so a picture would be gone at the next save.
    private bool InsertPicture(byte[] bytes, string extension) =>
        CanEditCurrentNote() && !RejectsObject() && Editor.Engine.InsertInline(PictureFile.ToNode(bytes, extension));

    private bool InsertPictureFile(string path)
    {
        try { return InsertPicture(File.ReadAllBytes(path), Path.GetExtension(path)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }   // not a picture, or not readable
    }

    private void InsertImageBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentId < 0) { StatusText.Text = Loc("Str_St_CalcNoNote"); return; }
        var dialog = new Controls.FileDialog(Controls.FileDialogMode.Open)
        {
            Title = Loc("Str_TT_Image"), Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp", CheckFileExists = true, ShowPreview = true,
        };
        if (dialog.ShowDialog(this) != true || !CanEditCurrentNote() || RejectsObject()) return;
        if (!InsertPictureFile(dialog.FileName)) StatusText.Text = Loc("Str_St_OnlyImages");
        Editor.Focus();
    }

    // ---- Dropping files ----

    /// <summary>Puts dropped pictures where they were let go. Documents become notes of their own. Also the drop
    /// on the window with no note open (Notes.EmptyState.cs). True when the drop was taken.</summary>
    private bool HandleEditorDrop(DragEventArgs e)
    {
        if (_noteDragOut) return true;   // a note dragged out of this window and let go in it
        if (_currentId < 0 || NoteSurface.IsOwnDrag(e.DataTransfer)) return false;
        if (Editor.IsEffectivelyVisible) Editor.Engine.MoveTo(Editor.PositionAt(e.GetPosition(Editor)));

        string[] files = [.. (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>()];
        if (files.Length > 0)
        {
            if (files.Where(IsDocImport).ToArray() is { Length: > 0 } documents) { ImportFiles(documents); return true; }
            if (RejectsObject()) return true;
            bool any = false;
            foreach (string file in files.Where(f => PictureFile.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))) any |= InsertPictureFile(file);
            if (!any) StatusText.Text = Loc("Str_St_OnlyImages");
            return true;
        }
        if (e.DataTransfer.Contains(DataFormat.Text))
        {
            // Text from another app, kept as formatted as a paste of it would be.
            var data = e.DataTransfer;
            _ = DropText(Offer.Of(data), data.TryGetText());
            return true;
        }
        if (e.DataTransfer.TryGetBitmap() is not { } dropped) return false;
        using (dropped) InsertPicture(PictureFile.Png(dropped), "png");
        return true;
    }

    private async Task DropText(Offer offer, string? text)
    {
        if (!CanEditCurrentNote()) return;
        if (!await PasteObjects(offer) && text is { Length: > 0 } && CanEditCurrentNote()) Editor.Engine.Insert(text);
        Editor.Focus();
    }

    /// <summary>What the clipboard or a drop holds, in the forms a paste reads.</summary>
    private sealed record Offer(Func<Task<string?>> Text, Func<Task<byte[]?>> Html, Func<Task<byte[]?>> Rtf, Func<Task<Bitmap?>> Picture)
    {
        internal static Offer Of(IClipboard clipboard) => new(clipboard.TryGetTextAsync, () => clipboard.TryGetValueAsync(HtmlFormat),
            () => clipboard.TryGetValueAsync(RtfFormat), clipboard.TryGetBitmapAsync);

        internal static Offer Of(IDataTransfer data) => new(() => Task.FromResult(data.TryGetText()), () => Task.FromResult(data.TryGetValue(HtmlFormat)),
            () => Task.FromResult(data.TryGetValue(RtfFormat)), () => Task.FromResult(data.TryGetBitmap()));
    }

    // ---- Copying ----

    private static readonly DataFormat<byte[]> RtfFormat = DataFormat.CreateBytesPlatformFormat("text/rtf");

    /// <summary>A copy from a rich note goes out with its formatting, tables and pictures too, as HTML and RTF, as Windows
    /// copies it. Each is written only when another app asks for it. A Markdown note's copy stays its text. What a
    /// recording says is in its place already (GoingOut).</summary>
    private void CopyFormats(DataTransferItem item, NoteNode note)
    {
        if (CurrentIsMarkdown) return;
        item.Set(HtmlFormat, () => Encoding.UTF8.GetBytes("<meta charset=\"utf-8\">" + NoteHtmlFile.Of(note, colors: false)));
        item.Set(RtfFormat, () =>
        {
            using var file = new MemoryStream();
            NoteRtf.Write(note, file, PictureFile.ToPng, part: true);
            return file.ToArray();
        });
    }

    // ---- Pasting ----

    private const int LargestHtml = 2_000_000;
    private static readonly DataFormat<byte[]> HtmlFormat = DataFormat.CreateBytesPlatformFormat("text/html");

    /// <summary>Pastes what is more than plain text: rows and cells, formatted text and pictures. False leaves the
    /// text to the surface.</summary>
    private Task<bool> PasteObjects(IClipboard clipboard) => PasteObjects(Offer.Of(clipboard));

    /// <summary>The same for text dropped from another app, where it was let go.</summary>
    private async Task<bool> PasteObjects(Offer clipboard)
    {
        long note = _currentId;
        if (note < 0 || !CanEditCurrentNote()) return true;
        if (CurrentIsMarkdown) return false;
        string? text = await clipboard.Text(), html = Html(await clipboard.Html());
        Bitmap? picture = string.IsNullOrEmpty(text) && html == null ? await clipboard.Picture() : null;
        if (note != _currentId || !CanEditCurrentNote()) return true;   // another note opened while the clipboard was read

        if (picture != null)
        {
            using (picture) InsertPicture(PictureFile.Png(picture), "png");
            return true;
        }
        bool inCell = CellAt(Editor.Selection.Start) != null;
        var grid = inCell ? WebPaste.CellGrid(html, text is { Length: <= LargestHtml } ? text : null)
            : html != null ? WebPaste.Grid(html, tableOnly: true) : null;
        if (grid != null) return Editor.Engine.PasteGrid(grid, TableLineColor, NewTableLook, TableShade);
        // A whole page's formatting is worth keeping. A bare run of text takes the look of the line it goes into.
        NoteNode pasted;
        if (html != null && MarkdownDetection.HasHtml(html)) pasted = WebPaste.ToNote(html);   // the same cleanup as Windows
        // Word processors that offer no HTML, such as AbiWord, still offer RTF, as WordPad does on Windows.
        else if (html == null && await clipboard.Rtf() is { Length: > 5 and <= LargestHtml } rtf)
        {
            if (note != _currentId || !CanEditCurrentNote()) return true;
            try { pasted = NoteRtf.Read(rtf); }
            catch (InvalidDataException) { return false; }
        }
        else return false;
        if (WebPaste.IsPlain(pasted)) return false;
        Editor.Engine.Paste(pasted);
        return true;
    }

    // Firefox writes UTF-16 and Chromium UTF-8, and either may put a null at the end.
    private static string? Html(byte[]? data)
    {
        if (data is not { Length: > 0 and <= LargestHtml * 2 }) return null;
        string html = data is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(data, 2, data.Length - 2)
            : data.Length > 1 && data[1] == 0 ? Encoding.Unicode.GetString(data) : Encoding.UTF8.GetString(data);
        html = CfHtmlFragment(html.TrimEnd('\0'));   // Links.cs
        return html.Length is 0 or > LargestHtml ? null : html;
    }
}
