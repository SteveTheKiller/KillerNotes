using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The sketchpad under a finger, from the note and back into it.</summary>
    public sealed class SketchPadTests : WithDatabase
    {
        private const double Width = 360, Height = 720;

        private static NoteNode Line(params NoteNode[] inlines) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(inlines));

        private void Remember(long id, string theme = "Black", string language = "EnUS") =>
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language, ["BlackAccent"] = "Green" };

        private static SketchPage Pad(Phone phone) => (SketchPage)phone.App.Front!;
        private static SketchBoard Board(Phone phone) => Pad(phone).Board;

        private static void OpenPad(Phone phone)
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap("SketchPad - draw a sketch");
        }

        // A place on the sheet, in parts of it, as a place on the screen.
        private static Point On(Phone phone, double x, double y)
        {
            var board = Board(phone);
            return board.TranslatePoint(board.ToScreen(new(board.Sheet.Width * x, board.Sheet.Height * y)), phone.Window)!.Value;
        }

        private static void Draw(Phone phone, double x1, double y1, double x2, double y2) => phone.Swipe(On(phone, x1, y1), On(phone, x2, y2));
        private static void Touch(Phone phone, double x, double y) => phone.Tap(On(phone, x, y));

        private static Attachment SketchIn(long id) => NoteStore.GetAttachment(Assert.Single(Attachments.MarkersIn(NoteStore.LoadContent(id))))!;
        private static SketchKind[] Kinds(Phone phone) => [.. Board(phone).Objects.Select(o => o.Kind)];

        private static byte[] Photo(int width, int height)
        {
            using var picture = SketchShapes.Flatten([new SketchObject { Kind = SketchKind.Rect, Color = "#FF50AEE8", Fill = "#FF50AEE8", Width = 2, Pts = [0, 0, width, height] }], new(width, height));
            return SketchShapes.Png(picture);
        }

        private static NoteNode PictureIn(Phone phone) => phone.App.Note.Editor!.Note.Descendants().Single(n => n.Kind == NodeKind.Image);

        private static async Task TapPicture(Phone phone)
        {
            await Task.Delay(600);   // or it is the second half of a double tap
            var surface = phone.App.Note.Surface!;
            var editor = surface.Editor;
            for (int block = 0; block < editor.Blocks.Count; block++)
                for (int offset = 0; offset < Math.Max(1, editor.Blocks[block].Length); offset++)
                    if (editor.PictureAt(new(block, offset)) != null)
                    {
                        var (from, to) = (surface.CaretRect(new(block, offset)), surface.CaretRect(new(block, offset + 1)));
                        phone.Tap(surface.TranslatePoint(new((from.X + to.X) / 2, from.Center.Y), phone.Window)!.Value);
                        return;
                    }
        }

        [Fact]
        public async Task WhatIsDrawnIsInTheNoteAfterGoingBackAndCanBeDrawnOnAgain()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                OpenPad(phone);
                Draw(phone, 0.1, 0.1, 0.6, 0.3);
                phone.Tap("Rectangle");
                Draw(phone, 0.2, 0.4, 0.8, 0.7);
                Assert.Equal([SketchKind.Freehand, SketchKind.Rect], Kinds(phone));
                phone.Tap("Back");

                Assert.Null(phone.App.Front);
                Assert.True(phone.Shows("Printed to note"));
                Assert.True(phone.App.Note.SaveNow());
                var first = SketchIn(id);
                Assert.Equal(2, SketchData.Deserialize(first.Payload).Count);
                phone.Picture("30-note");

                await TapPicture(phone);
                phone.Picture("30-note-picture");
                phone.Tap("SketchPad");
                Assert.Equal([SketchKind.Freehand, SketchKind.Rect], Kinds(phone));
                phone.Tap("Ellipse");
                Draw(phone, 0.3, 0.75, 0.7, 0.95);
                phone.Tap("Print to note");

                Assert.True(phone.Shows("Sketch updated"));
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal(3, SketchData.Deserialize(SketchIn(id).Payload).Count);
                Assert.Equal("cables", phone.App.Note.Editor!.Blocks.Select(b => NoteInlines.Text(b.Node)).First().Replace("￼", ""));
                Assert.Empty(phone.Host.Problems);
            }, Width, Height);
        }

        [Theory]
        [InlineData(360, 720)]
        [InlineData(412, 915)]
        [InlineData(720, 360)]
        public async Task ANewSheetTakesAllTheRoomAndFollowsItUntilSomethingIsDrawn(double width, double height)
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                void IsFull()
                {
                    var board = Board(phone);
                    var (from, to) = (board.ToScreen(default), board.ToScreen(new(board.Sheet.Width, board.Sheet.Height)));
                    Assert.InRange(from.X, 0, 2);
                    Assert.InRange(from.Y, 0, 2);
                    Assert.InRange(board.Bounds.Width - to.X, 0, 2);
                    Assert.InRange(board.Bounds.Height - to.Y, 0, 2);
                }
                IsFull();
                phone.Picture($"35-{width}x{height}");
                (phone.Window.Width, phone.Window.Height) = (height, width);
                phone.Settle();
                IsFull();
                Draw(phone, 0.2, 0.2, 0.6, 0.6);
                var sheet = Board(phone).Sheet;
                (phone.Window.Width, phone.Window.Height) = (width, height);
                phone.Settle();
                Assert.Equal(sheet, Board(phone).Sheet);
            }, width, height);
        }

        [Fact]
        public async Task AnEmptyOrUnchangedPadLeavesTheNoteAlone()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                var note = phone.App.Note.Editor!.Note;
                OpenPad(phone);
                phone.Tap("Print to note");
                Assert.True(phone.Shows("Draw something first"));
                Assert.IsType<SketchPage>(phone.App.Front);
                phone.Tap("Back");
                Assert.Null(phone.App.Front);
                Assert.Same(note, phone.App.Note.Editor!.Note);
            }, Width, Height);
        }

        [Fact]
        public async Task SelectedTextStaysWhenADrawingGoesIntoTheNote()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.Editor!.SelectAll();
                OpenPad(phone);
                Draw(phone, 0.1, 0.1, 0.6, 0.3);
                phone.Tap("Back");
                Assert.StartsWith("cables", NoteInlines.Text(phone.App.Note.Editor!.Blocks[0].Node));
            }, Width, Height);
        }

        [Fact]
        public async Task EveryToolDoesItsWork()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                phone.Tap("Line - straight");
                Draw(phone, 0.1, 0.05, 0.9, 0.05);
                phone.Tap("Arrow - line with an arrowhead");
                Draw(phone, 0.1, 0.1, 0.9, 0.15);
                phone.Tap("Fill shapes");
                phone.Tap("Rectangle");
                Draw(phone, 0.1, 0.2, 0.4, 0.4);
                phone.Tap("Fill shapes");
                phone.Tap("Red, DD504B");
                phone.Tap("Ellipse");
                Draw(phone, 0.5, 0.2, 0.9, 0.4);
                phone.Tap("Polygon");
                Touch(phone, 0.2, 0.5);
                Touch(phone, 0.45, 0.7);
                Touch(phone, 0.1, 0.7);
                phone.Picture("31-polygon");
                Touch(phone, 0.2, 0.5);   // the first corner again
                Assert.Equal([SketchKind.Line, SketchKind.Arrow, SketchKind.Rect, SketchKind.Ellipse, SketchKind.Polygon], Kinds(phone));
                var all = Board(phone).Objects;
                Assert.NotNull(all[2].Fill);
                Assert.Null(all[3].Fill);
                Assert.Equal("#FFDD504B", all[3].Color);
                Assert.Equal(6, all[4].Pts.Count);

                phone.Tap("Paint bucket");
                Touch(phone, 0.7, 0.3);
                Assert.Equal(SketchKind.Image, Board(phone).Objects[0].Kind);   // under the lines

                phone.Tap("Text");
                Touch(phone, 0.5, 0.55);
                phone.Type("Text", "port 14\nup");
                phone.Picture("31-text");
                phone.Tap("OK");
                Assert.Equal("port 14\nup", Board(phone).Objects[^1].Text);
                phone.Picture("31-tools");

                int before = Board(phone).Objects.Count;
                phone.Tap("Eraser");
                Touch(phone, 0.3, 0.05);   // in the line, which breaks in two
                Assert.Equal(before + 1, Board(phone).Objects.Count);
                phone.Tap("Undo");
                Assert.Equal(before, Board(phone).Objects.Count);
                phone.Tap("Redo");
                Assert.Equal(before + 1, Board(phone).Objects.Count);

                phone.Tap("Custom color");
                phone.Picture("31-colors");
                phone.Type("Hex color", "#123456");
                phone.Tap("Replace");
                phone.Tap("White, FFFFFF");
                phone.Type("Hex color", "#000000");
                phone.Tap("OK");
                Assert.Equal(Avalonia.Media.Colors.Black, Board(phone).Ink);
                phone.Find("Blue, 123456");   // what was kept is on the pad at once
                phone.Picture("31-own-color");
                Assert.Equal(SketchTool.Pen, Board(phone).Tool);   // nobody picks a color for the eraser
                Touch(phone, 0.8, 0.8);
                Assert.Equal(4, Board(phone).Objects[^1].Pts.Count);   // a dot
            }, Width, Height);
        }

        [Fact]
        public async Task AnObjectIsMovedPulledBentAndDeleted()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                phone.Tap("Line - straight");
                Draw(phone, 0.2, 0.2, 0.8, 0.2);
                phone.Tap("Select / move");
                Touch(phone, 0.35, 0.2);
                var board = Board(phone);
                var (w, h) = (board.Sheet.Width, board.Sheet.Height);
                Assert.NotNull(board.Selected);
                Draw(phone, 0.35, 0.2, 0.35, 0.4);
                Assert.Equal(h * 0.4, board.Selected!.Pts[1], 2.0);
                phone.Tap("Undo");
                Assert.Equal(h * 0.2, board.Objects[0].Pts[1], 2.0);

                Touch(phone, 0.35, 0.2);
                Draw(phone, 0.5, 0.2, 0.5, 0.5);   // its middle
                Assert.Equal(6, board.Selected!.Pts.Count);
                Assert.Equal(h * 0.5, SketchShapes.Shaft(board.Selected)[12].Y, 2.0);
                phone.Picture("32-bent");
                phone.Tap("Straighten line");
                Assert.Equal(4, board.Selected!.Pts.Count);
                Draw(phone, 0.8, 0.2, 0.9, 0.6);   // its end
                Assert.Equal((w * 0.9, h * 0.6), (board.Selected!.Pts[2], board.Selected.Pts[3]), (a, b) => Math.Abs(a.Item1 - b.Item1) < 2 && Math.Abs(a.Item2 - b.Item2) < 2);

                phone.Tap("Duplicate");
                Assert.Equal(2, board.Objects.Count);
                phone.Tap("Delete");
                Assert.Single(board.Objects);
            }, Width, Height);
        }

        [Fact]
        public async Task TheTrashCanClearsTheSheetInOneTapAndUndoBringsItBack()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                Assert.False(phone.Find("Clear all").IsEffectivelyEnabled);
                Draw(phone, 0.2, 0.2, 0.6, 0.6);
                phone.Picture("36-trash");
                phone.Tap("Clear all");
                Assert.True(Board(phone).IsEmpty);
                Assert.False(phone.Find("Clear all").IsEffectivelyEnabled);
                phone.Tap("Undo");
                Assert.Single(Board(phone).Objects);
            }, Width, Height);
        }

        [Fact]
        public async Task PinchingOutGoesBackToTheWholeSheet()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                var board = Board(phone);
                var (left, right) = (On(phone, 0, 0.3), On(phone, 1, 0.3));   // fingers do not move with the sheet
                void Pinch(double from, double to)
                {
                    Point At(double part) => left + (right - left) * part;
                    var (one, two) = (phone.Window.TouchBegin(At(0.5 - from)), phone.Window.TouchBegin(At(0.5 + from)));
                    for (int i = 1; i <= 8; i++)
                    {
                        double part = from + (to - from) * i / 8;
                        phone.Window.TouchMove(one, At(0.5 - part));
                        phone.Window.TouchMove(two, At(0.5 + part));
                    }
                    phone.Window.TouchEnd(one, At(0.5 - to));
                    phone.Window.TouchEnd(two, At(0.5 + to));
                    phone.Settle();
                }
                var corner = board.ToScreen(default);
                Pinch(0.1, 0.4);
                Assert.True(board.IsZoomed);
                Pinch(0.4, 0.05);
                Assert.False(board.IsZoomed);
                Assert.Equal(corner.X, board.ToScreen(default).X, 2.0);
                Assert.Equal(corner.Y, board.ToScreen(default).Y, 2.0);
            }, Width, Height);
        }

        [Fact]
        public async Task TwoFingersZoomAndLeaveNoStroke()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                var board = Board(phone);
                var (a, b) = (On(phone, 0.4, 0.5), On(phone, 0.6, 0.5));
                var one = phone.Window.TouchBegin(a);
                phone.Window.TouchMove(one, a + new Vector(-12, 0));
                var two = phone.Window.TouchBegin(b);
                for (int i = 1; i <= 8; i++)
                {
                    phone.Window.TouchMove(one, a + new Vector(-12 - 8 * i, 0));
                    phone.Window.TouchMove(two, b + new Vector(8 * i, 0));
                }
                phone.Window.TouchEnd(one, a + new Vector(-76, 0));
                phone.Window.TouchEnd(two, b + new Vector(64, 0));
                phone.Settle();
                Assert.True(board.IsEmpty);
                Assert.True(board.IsZoomed);
                Assert.False(board.CanUndo);

                // It draws where the finger is, also while zoomed in.
                var at = On(phone, 0.5, 0.5);
                phone.Swipe(at, at + new Vector(40, 0));
                var stroke = Assert.Single(board.Objects);
                Assert.Equal(board.Sheet.Width * 0.5, stroke.Pts[0], 2.0);
                Assert.Equal(40 / board.Scale, stroke.Pts[^2] - stroke.Pts[0], 2.0);
            }, Width, Height);
        }

        [Fact]
        public async Task APhotoInTheNoteIsDrawnOnCroppedAndPutBack()
        {
            long id = Add("Rack", Line(NoteNode.Run("look ")));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.Note.Editor!.InsertInline(NoteNode.Image(new NotePicture(Photo(400, 300), "png")).With("Width", "200").With("Height", "150"));
                phone.Settle();
                await TapPicture(phone);
                phone.Tap("SketchPad");
                var board = Board(phone);
                Assert.Equal(new PixelSize(400, 300), board.Sheet);
                Draw(phone, 0.2, 0.2, 0.8, 0.8);
                phone.Tap("Eraser");
                Touch(phone, 0.5, 0.5);
                Assert.Equal(SketchKind.Image, board.Objects[0].Kind);   // the photo is what it is drawn on
                phone.Picture("33-photo");
                phone.Tap("Crop");
                Draw(phone, 0, 0, 0.5, 1);
                Assert.Equal(new PixelSize(200, 300), board.Sheet);
                phone.Tap("Back");

                var picture = PictureIn(phone);
                Assert.Null(picture["Height"]);
                Assert.Equal("200", picture["Width"]);
                using var now = new Bitmap(new MemoryStream(picture.Picture!.Bytes));
                Assert.Equal(new PixelSize(200, 300), now.PixelSize);
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal(AttachmentKind.Sketch, SketchIn(id).Kind);
                phone.Picture("33-note");
            }, Width, Height);
        }

        [Fact]
        public async Task LockingWhileDrawingKeepsTheDrawingAndTheWordsBeingTyped()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            NoteStore.SetPassword("test-password-1");
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.Type("Password", "test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                OpenPad(phone);
                Draw(phone, 0.1, 0.1, 0.6, 0.3);
                phone.Tap("Text");
                Touch(phone, 0.5, 0.55);
                phone.Type("Text", "port 14");
                phone.App.Lock();
                phone.Settle();
                Assert.IsType<UnlockPage>(phone.App.Front);
                Assert.False(NoteStore.IsOpen);
                phone.Type("Password", "test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.Equal(["Freehand", "port 14"], SketchData.Deserialize(SketchIn(id).Payload).Select(o => o.Text ?? o.Kind.ToString()));
            }, Width, Height);
        }

        [Fact]
        public async Task LeavingTheAppSavesTheDrawingAndThePadGoesOn()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                Draw(phone, 0.1, 0.1, 0.6, 0.3);
                phone.App.Left();
                Assert.Single(SketchData.Deserialize(SketchIn(id).Payload));
                phone.App.Returned();
                Draw(phone, 0.1, 0.5, 0.6, 0.6);
                phone.Tap("Back");
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal(2, SketchData.Deserialize(SketchIn(id).Payload).Count);   // one picture, not two
            }, Width, Height);
        }

        [Fact]
        public async Task APictureThatHasNotArrivedIsNotDrawnOn()
        {
            byte[] gray = new MissingPicture(new('a', 64), "png", 300, 200).Draw();
            long id = Add("Rack", Line(NoteNode.Image(new NotePicture(gray, "png"))));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                await TapPicture(phone);
                phone.App.Note.OpenSketchPad(default, PictureIn(phone));
                phone.Settle();
                Assert.Null(phone.App.Front);
                Assert.True(phone.Shows("This picture hasn't arrived"));

                NoteStore.Save(id, "Rack", NotePackage.Write(Line(NoteNode.Image(new NotePicture(Photo(300, 200), "png")))), "");
                phone.App.Note.Clear();   // it is open already, with the old text
                phone.App.Note.Open(id);
                phone.Settle();
                phone.App.Note.OpenSketchPad(default, PictureIn(phone));
                phone.Settle();
                Assert.IsType<SketchPage>(phone.App.Front);
            }, Width, Height);
        }

        [Fact]
        public async Task APadSaysWhyItDoesNotOpen()
        {
            long id = NoteStore.Create("plain", NoteRecord.FormatMarkdown);
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.Surface!.Focus();
                phone.Window.KeyPress(Key.F7, RawInputModifiers.None, PhysicalKey.F7, null);
                phone.Settle();
                Assert.True(phone.Shows("Markdown notes store text source"));
                phone.App.Note.Clear();
                phone.App.Note.OpenSketchPad();
                phone.Settle();
                Assert.True(phone.Shows("Open a note first"));
                Assert.Null(phone.App.Front);
            }, Width, Height);
        }

        [Theory]
        [InlineData("TrashPolka", "EnUS", 360, 720)]
        [InlineData("Light", "HeIL", 360, 720)]
        [InlineData("98SE", "De", 360, 720)]
        [InlineData("Bruised", "EnUS", 720, 360)]
        public async Task ThePadIsDrawnInOtherThemesAndSideways(string theme, string language, double width, double height)
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))), theme, language);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.OpenSketchPad();
                phone.Settle();
                var board = Board(phone);
                // The colors are cut pieces, and squares in 98SE as they were.
                Assert.Equal(theme == "98SE" ? 0 : 10, phone.Window.GetVisualDescendants().OfType<ColorPiece>().Count());
                Draw(phone, 0.1, 0.1, 0.5, 0.3);
                board.Tool = SketchTool.Arrow;
                Draw(phone, 0.2, 0.5, 0.8, 0.6);
                board.Tool = SketchTool.Select;
                phone.Settle();
                Touch(phone, 0.35, 0.525);
                Assert.NotNull(board.Selected);
                phone.Picture($"34-{theme}-pad");
                Assert.Empty(phone.Host.Problems);
            }, width, height);
        }
    }
}
