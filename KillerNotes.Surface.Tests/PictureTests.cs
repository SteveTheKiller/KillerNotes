using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Touching the pictures in a note.</summary>
    public sealed class PictureTests
    {
        private static NoteNode Picture(string name, double width = 120, double height = 60) =>
            NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("Width", width.ToString()).With("Height", height.ToString()).With("ToolTip", name);

        private static NoteNode NoteOf(params NoteNode[] blocks) => NoteNode.Create(NodeKind.Section, blocks);

        private static void Tap(Stage stage, Point at) => stage.Window.TouchEnd(stage.Window.TouchBegin(at), at);

        // 3 by 2, written by Windows' own TIFF encoder: red, green, blue over yellow, cyan and (40, 80, 120).
        private static readonly byte[] Tiff = Convert.FromBase64String("SUkqABoAAAD/AAAA/wAAAP///wAA//8oUHgOAP4ABAABAAAAAAAAAAABBAABAAAAAwAAAAEBBAABAAAAAgAAAAIBAwADAAAAyAAAAAMBAwABAAAAAQAAAAYBAwABAAAAAgAAABEBBAABAAAACAAAABUBAwABAAAAAwAAABYBBAABAAAAAgAAABcBBAABAAAAEgAAABoBBQABAAAAzgAAABsBBQABAAAA1gAAABwBAwABAAAAAQAAACgBAwABAAAAAgAAAAAAAAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA");

        [Fact]
        public Task ATiffPictureIsDrawn() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Image(new NotePicture(Tiff, "tiff")).With("Width", "90").With("Height", "60").With("Stretch", "Fill"))), stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            var caret = stage.Surface.CaretRect(new(0, 0));
            var corner = stage.InWindow(caret.TopLeft);   // the picture starts the line, so its top is the caret's
            using var frame = stage.Draw()!.Lock();
            (byte B, byte G, byte R) At(double x, double y)
            {
                int i = (int)(corner.Y + y) * frame.RowBytes + (int)(corner.X + x) * 4;
                byte first = Marshal.ReadByte(frame.Address, i), green = Marshal.ReadByte(frame.Address, i + 1), third = Marshal.ReadByte(frame.Address, i + 2);
                return frame.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? (third, green, first) : (first, green, third);
            }
            // Near the corners, clear of the blend between the stretched pixels.
            Assert.Equal((0, 0, 255), At(4, 4));       // red, top left
            Assert.Equal((255, 0, 0), At(86, 4));      // blue, top right
            Assert.Equal((0, 255, 255), At(4, 56));    // yellow, bottom left
        });

        [Fact]
        public Task AFingerOnEitherHalfOfAPictureMeansThatPicture() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("ab"), Picture("one"), Picture("two"), NoteNode.Run("cd"))), stage =>
        {
            var touched = new List<(string?, NotePosition)>();
            stage.Surface.PictureTapped = (at, picture, _) => { touched.Add((picture["ToolTip"], at)); return true; };
            double middle = stage.Surface.CaretRect(new(0, 2)).Center.Y, left = stage.Surface.CaretRect(new(0, 2)).X;

            Tap(stage, stage.InWindow(new(left + 10, middle)));
            Tap(stage, stage.InWindow(new(left + 110, middle)));
            Tap(stage, stage.InWindow(new(left + 230, middle)));

            Assert.Equal([("one", new(0, 2)), ("one", new(0, 2)), ("two", new(0, 3))], touched);
        });

        [Fact]
        public Task AFingerBesideAPictureMeansTheText() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("ab"), Picture("one"), NoteNode.Run("cd"))), stage =>
        {
            int touched = 0;
            stage.Surface.PictureTapped = (_, _, _) => { touched++; return true; };
            var after = stage.Surface.CaretRect(new(0, 3));
            Tap(stage, stage.At(0, 1));
            Tap(stage, stage.InWindow(new(after.X + 200, after.Center.Y)));
            Tap(stage, stage.InWindow(new(after.X - 60, after.Bottom + 80)));
            Assert.Equal(0, touched);
        });

        [Fact]
        public Task APictureOnALineOfItsOwnIsTouchedToo() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("ab")), NoteNode.Create(NodeKind.BlockUIContainer, Picture("one"))), stage =>
        {
            (NotePosition At, Rect Rect)? touched = null;
            stage.Surface.PictureTapped = (at, _, rect) => { touched = (at, rect); return true; };
            var start = stage.Surface.CaretRect(new(1, 0));
            Tap(stage, stage.InWindow(new(start.X + 100, start.Center.Y)));
            Assert.Equal(new NotePosition(1, 0), touched?.At);
            Assert.Equal((120.0, 60.0), (touched!.Value.Rect.Width, touched.Value.Rect.Height));
        });

        [Fact]
        public Task WhenNobodyTakesTheTapTheCaretGoesThere() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("ab"), Picture("one"))), stage =>
        {
            stage.Surface.PictureTapped = (_, _, _) => false;
            var start = stage.Surface.CaretRect(new(0, 2));
            Tap(stage, stage.InWindow(new(start.X + 100, start.Center.Y)));
            Assert.Equal(new NotePosition(0, 3), stage.Editor.Caret);
        });

        [Fact]
        public Task APictureIsNoWiderThanTheNoteSaysItMayBe() => Stage.Run(
            NoteOf(NoteNode.Paragraph(Picture("one", 700, 350).With("MaxWidth", "640"))), stage =>
        {
            var (before, after) = (stage.Surface.CaretRect(new(0, 0)), stage.Surface.CaretRect(new(0, 1)));
            Assert.Equal(640, after.X - before.X, 1);
            Assert.InRange(before.Height, 319, 340);
        }, 1200);
    }
}
