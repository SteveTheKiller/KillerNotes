// Opening the sketch pad on a picture of the note, and what it prints. On Windows: the fenced half of Shell/Editor.Sketch.cs
// and the double-click in ImageResize.cs.
using Avalonia;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Screens;
using KillerNotes.Services;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private void InitSketches() => Editor.PreviewMouseLeftButtonDown += (_, e) =>
    {
        if (e.ClickCount != 2 || Editor.Surface.PictureAt(e.GetPosition(Editor)) is not { } clicked) return;
        if (HeldBy(clicked.Picture)?.Kind == AttachmentKind.Recording) return;
        OpenSketchPadForEdit(clicked.Picture);
        e.Handled = true;
    };

    /// <summary>A placed sketch opens with everything that can be edited in it, any other picture as a sheet to draw on.
    /// Print then replaces that picture where it is.</summary>
    private void OpenSketchPadForEdit(NoteNode picture)
    {
        if (picture.Picture is not { } file) return;
        if (SketchIn(HeldBy(picture)) == null && NoteStore.IsOnTheWay(picture["ToolTip"], file.Bytes)) { StatusText.Text = Loc("Str_Sync_PictureWaits"); return; }
        Bitmap shown;
        try { shown = new Bitmap(new MemoryStream(file.Bytes)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { StatusText.Text = Loc("Str_St_OnlyImages"); return; }
        using (shown)
        {
            ShowSketchPad();
            _sketchSession = new SketchSession(_currentId);
            _sketchEditTarget = picture;
            if (SketchIn(HeldBy(picture)) is { } objects) _sketchPad!.LoadObjects(objects, shown.PixelSize.Width, shown.PixelSize.Height);
            else _sketchPad!.LoadImageAsBackdrop(shown);
        }
    }

    /// <summary>The objects of a held sketch, or null when there are none to edit. The picture is then what gets drawn
    /// on: an empty sheet would replace it.</summary>
    internal static List<SketchObject>? SketchIn(Attachment? held) =>
        held is { Kind: AttachmentKind.Sketch } sketch && SketchModel.Deserialize(sketch.Payload) is { Count: > 0 } objects ? objects : null;

    private void PutSketchInNote(IReadOnlyList<SketchObject> objects, int w, int h)
    {
        var sheet = new PixelSize(w, h);
        byte[] png;
        using (var flat = SketchShapes.Flatten(objects, sheet)) png = SketchShapes.Png(flat);
        var sketch = new Attachment(AttachmentKind.Sketch, SketchModel.Serialize(objects));
        Remember(sketch);
        var file = new NotePicture(png, "png");

        if (_sketchEditTarget is { } target && PlaceOf(target) is { } at)
        {
            var made = SketchShapes.InNote(file, sheet, sketch, Editor.Engine.PictureAt(at));
            if (!Editor.Engine.ReplacePicture(at, made)) return;
            _sketchEditTarget = made;
            StatusText.Text = Loc("Str_St_SketchUpdated");
            return;
        }
        Editor.Engine.MoveTo(Editor.Engine.Caret);   // what is selected stays in the note
        if (Editor.Engine.InsertInline(SketchShapes.InNote(file, sheet, sketch, old: null))) StatusText.Text = Loc("Str_St_CalcPrinted");
    }

    private bool ImageInDocument(NoteNode picture) => PlaceOf(picture) != null;

    /// <summary>Where a picture is in the open note by now, or null. One that was resized since is another node with the
    /// same file in it.</summary>
    private NotePosition? PlaceOf(NoteNode picture)
    {
        NotePosition? resized = null;
        var blocks = Editor.Engine.Blocks;
        for (int block = 0; block < blocks.Count; block++)
            for (int i = 0; i < Math.Max(1, blocks[block].Length); i++)
            {
                if (Editor.Engine.PictureAt(new(block, i)) is not { } here) continue;
                if (ReferenceEquals(here, picture)) return new(block, i);
                if (ReferenceEquals(here.Picture, picture.Picture)) resized ??= new(block, i);
            }
        return resized;
    }
}
