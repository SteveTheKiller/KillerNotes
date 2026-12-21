// Notes read from files and written to them. On Windows this is the FlowDocument half of ImportExport.cs.
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Screens;
using KillerNotes.Services;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    internal static long CreateNoteFromDocument(string title, NoteNode note)
    {
        note = note.With("FontFamily", "Segoe UI").With("FontSize", "13");
        return NoteStore.Create(title, NotePackage.Write(note), DocumentText(note));
    }

    private static readonly string[] ImgExts = PictureFile.Extensions;

    private static long ImportText(string path)
    {
        NoteNode[] lines = [.. File.ReadAllLines(path).Select(line => NoteNode.Paragraph(NoteNode.Run(line)))];
        return CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), NoteNode.Create(NodeKind.Section, lines.Length > 0 ? lines : [NoteNode.Paragraph()]));
    }

    internal static long ImportRtf(string path) =>
        CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), NoteRtf.Read(File.ReadAllBytes(path)));

    internal static long ImportImage(string path) =>
        CreateNoteFromDocument(Path.GetFileNameWithoutExtension(path), NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(
            NoteNode.Create(NodeKind.InlineUIContainer, PictureFile.ToNode(File.ReadAllBytes(path), Path.GetExtension(path))))));

    /// <summary>A saved note as the .html and .rtf exports render it: markdown comes formatted, not as its source.</summary>
    internal static NoteNode LoadExportDocument(long id) =>
        NoteStore.GetFormat(id) == Note.FormatMarkdown ? RenderedMarkdown(MarkdownBlob.Decode(NoteStore.LoadContent(id))) : LoadNoteDocument(id);

    private static NoteNode LoadNoteDocument(long id) => NoteStore.LoadContent(id) switch
    {
        null => NoteContent.Empty,
        var blob when PackageParts.IsPackage(blob) => NotePackage.Read(blob),
        var source => MarkdownNote.ToNote(MarkdownBlob.Decode(source)),   // a markdown note of the first versions
    };

    private static NoteNode RenderedMarkdown(string source) => MarkdownView.ToNote(source, toKeep: true);

    private NoteNode OpenExportDocument(bool rendered) =>
        rendered && CurrentIsMarkdown ? RenderedMarkdown(MarkdownNote.TextOf(Editor.Engine.Note)) : Editor.Engine.Note;

    private static string DocumentText(NoteNode note) => Documents.NoteText.Of(note);   // NoteText alone is the window's own method

    private void WriteRtf(NoteNode note, Stream file) => NoteRtf.Write(RecordingsAsText(note), file, PictureFile.ToPng);

    private Attachment? RecordingPayload(string hash) => HeldAttachment(hash);

    /// <summary>Recordings as Windows exports them: their word and length, not the picture of the chip. The length comes
    /// from the editor first, which holds a recording made since the last save.</summary>
    private NoteNode RecordingsAsText(NoteNode note) => RecordingText.Of(note,
        hash => HeldAttachment(hash)?.DurationMs,
        Application.Current?.TryFindResource("Str_Dict_Chip") as string ?? "Recording");

    private string DocumentToHtml(NoteNode note, string title) =>
        NoteHtmlFile.Page(NoteHtmlFile.Of(RecordingsAsText(note), colors: true), title,
            BrushHex("PaneBrush", "#1c1c1c"), BrushHex("TextBrush", "#e0e0e0"), BrushHex("PrimaryBrush", "#B982E3"), BrushHex("CardBorderBrush", "#3a3a3a"));
}
