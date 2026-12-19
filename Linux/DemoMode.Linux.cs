// What the sample notes of Shell/DemoMode.cs are built from, where the Windows half there makes a FlowDocument.
// The phone's test app uses it too.
using System.Globalization;
using Avalonia;
using Avalonia.Platform;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Screens;
using KillerNotes.Services;
using StoredNote = KillerNotes.Screens.OpenNote;   // the window has a method of that name

namespace KillerNotes.Shell;

/// <summary>A sample note while it is put together, where Windows has a FlowDocument.</summary>
internal sealed class SampleNote
{
    /// <summary>SyntaxTag on a note that opens with its code in color.</summary>
    internal object? Tag { get; init; }
    internal List<NoteNode> Blocks { get; } = [];
    internal NoteNode Note => NoteNode.Create(NodeKind.Section, [.. Blocks]).With("FontFamily", "Segoe UI").With("FontSize", "13");
}

public partial class MainWindow
{
    private const string TableLine = "#FF5A5A5A";
    private static readonly Dictionary<string, Attachment> SampleSketches = new(StringComparer.Ordinal);

    private static string SampleText(SampleNote sample) => Documents.NoteText.Of(sample.Note);

    private static long CreateSample(string title, SampleNote sample)
    {
        Attachment? Held(string hash) => SampleSketches.GetValueOrDefault(hash);
        var (content, text, held) = StoredNote.Pack(sample.Note, Held);
        long id = NoteStore.Create(title, content, text);
        if (held.Count == 0) return id;
        // The words in a sketch go after the note's own, so a search finds them (StoredNote.Labels).
        string labels = StoredNote.Labels(sample.Note, Held);
        NoteStore.SaveEditorState(id, title, content, labels.Length == 0 ? text : text + "\n" + labels, WikiLinks.Parse(text), held);
        return id;
    }

    private static NoteNode DemoP(string text, bool bold = false, string? color = null)
    {
        var run = NoteNode.Run(text);
        if (bold) run = run.With("FontWeight", "Bold");
        if (color != null) run = run.With("Foreground", color);
        return NoteNode.Paragraph(run);
    }

    private static NoteNode DemoH(string text, int level) => NoteNode.Paragraph(NoteNode.Run(text).With("FontWeight", "Bold")
        .With("FontSize", Headings.SizeFor(level, Headings.DefaultBase).ToString(CultureInfo.InvariantCulture)));

    private static NoteNode DemoMono(string text) => NoteNode.Paragraph(NoteNode.Run(text)).With("FontFamily", "Consolas");

    private static NoteNode DemoList(params string[] items) => SampleList("Disc", items);
    private static NoteNode DemoSteps(params string[] items) => SampleList("Decimal", items);
    private static NoteNode SampleList(string marker, string[] items) => NoteNode.Create(NodeKind.List,
        [.. items.Select(i => NoteNode.Create(NodeKind.ListItem, NoteNode.Paragraph(NoteNode.Run(i))))]).With("MarkerStyle", marker);

    private static NoteNode DemoRule() => NoteRule.Default.Create();

    private static NoteNode DemoTable(string[] header, params string[][] rows)
    {
        NoteNode Row(string[] cells, bool bold) => NoteNode.Create(NodeKind.TableRow, [.. cells.Select(text => NoteNode.Create(NodeKind.TableCell, DemoP(text, bold).With("TextAlignment", "Left"))
            .With("BorderThickness", "0,0,1,1").With("BorderBrush", TableLine).With("Padding", "6,3,6,3"))]);
        return NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, [Row(header, bold: true), .. rows.Select(r => Row(r, bold: false))]))
            .With("CellSpacing", "0").With("Margin", "0,6,0,6").With("BorderThickness", "1,1,0,0").With("BorderBrush", TableLine);
    }

    private static NoteNode SamplePicture(NotePicture picture, double maxWidth) => NoteNode.Image(picture)
        .With("MaxWidth", maxWidth.ToString(CultureInfo.InvariantCulture)).With("Stretch", "Uniform");

    private static NoteNode OnItsOwnLine(NoteNode picture) => NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, picture));

    /// <summary>Adds one of the app's own screenshots and its caption.</summary>
    private static void AddPhoto(SampleNote note, string fileName, string caption, double maxWidth = 520)
    {
        using var file = AssetLoader.Open(new Uri($"avares://{typeof(MainWindow).Assembly.GetName().Name}/Resources/Demo/{fileName}"));
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        note.Blocks.Add(OnItsOwnLine(SamplePicture(new NotePicture(bytes.ToArray(), "png"), maxWidth)));
        if (caption.Length > 0) note.Blocks.Add(DemoP(caption, color: "#7A8CA3"));
    }

    /// <summary>A sketch as its picture, with its strokes held for CreateSample, so it opens in the pad again.</summary>
    private static NoteNode SketchPara(List<SketchObject> objects)
    {
        var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize(objects));
        SampleSketches[sketch.Hash] = sketch;
        using var flat = SketchShapes.Flatten(objects, new PixelSize(800, 500));   // the sheet's size before sheets had sizes
        return OnItsOwnLine(SamplePicture(new NotePicture(SketchShapes.Png(flat), "png"), 560).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash)));
    }
}
