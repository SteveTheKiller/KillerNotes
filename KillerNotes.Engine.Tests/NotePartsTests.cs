using System.Text;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>A note's text without its pictures, drawings and recordings, and the note made of them again.</summary>
    public sealed class NotePartsTests
    {
        private static readonly byte[] Photo = Jpeg(400, 300, 1), Shot = Png(1200, 700, 2), Icon = Png(16, 16, 3);
        private static readonly string Strokes = new('a', 64), Sound = new('b', 64);

        private static byte[] Png(int width, int height, byte content) =>
            [0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, (byte)(width >> 8), (byte)width, 0, 0, (byte)(height >> 8), (byte)height, 8, 6, 0, 0, 0, content];

        private static byte[] Jpeg(int width, int height, byte content) =>
            [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 1, 0xFF, 0xC0, 0, 17, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, content];

        private static NoteNode Picture(byte[] file, string kind = "png", string? marker = null)
        {
            var image = NoteNode.Image(new NotePicture(file, kind)).With("MaxWidth", "560");
            return NoteNode.Create(NodeKind.InlineUIContainer, marker == null ? image : image.With("ToolTip", marker));
        }

        private static byte[] Note(params NoteNode[] inlines) => NotePackage.Write(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph([NoteNode.Run("before \u00e9"), .. inlines, NoteNode.Run("after")])));
        private static List<NotePicture> Pictures(byte[] note) =>
            [.. NotePackage.Read(note).Descendants().Where(n => n.Picture != null).Select(n => n.Picture ?? throw new InvalidOperationException("No picture."))];
        private static string Form(byte[] note) => NoteForm.HashOf(note, isMarkdown: false);
        private static Func<string, byte[]?> From(params byte[][] files) => hash => files.FirstOrDefault(f => Attachments.HashOf(f) == hash);
        private static byte[]? Nothing(string hash) => null;

        [Fact]
        public void ANoteComesBackWithEveryFileAsItWas()
        {
            byte[] note = Note(Picture(Photo, "jpeg"), Picture(Shot), Picture(Icon, marker: "kn-sk:" + Strokes), Picture(Icon, "gif", "kn-rec:" + Sound), Picture(Photo, "jpeg"));
            var parts = NoteParts.TakeOut(note);

            string text = Encoding.UTF8.GetString(parts.Text);
            Assert.Contains("before \u00e9", text);
            Assert.DoesNotContain("Image1", text);
            Assert.Equal([(Attachments.HashOf(Photo), null), (Attachments.HashOf(Shot), null), (Attachments.HashOf(Icon), null), (Strokes, AttachmentKind.Sketch), (Sound, AttachmentKind.Recording)],
                parts.Files.Select(f => (f.Hash, f.Payload)));
            Assert.Equal([Photo, Shot, Icon, null, null], parts.Files.Select(f => f.Bytes));   // strokes and sound are not in the note

            byte[] back = NoteParts.PutBack(parts.Text, From(Photo, Shot, Icon));
            Assert.Equal(Packages.Text(note), Packages.Text(back));
            Assert.Equal(Pictures(note).Select(p => (p.Extension, Attachments.HashOf(p.Bytes))), Pictures(back).Select(p => (p.Extension, Attachments.HashOf(p.Bytes))));
        }

        [Fact]
        public void AMissingPictureIsNeverTakenForOne()
        {
            byte[] note = Note(Picture(Photo, "jpeg"), Picture(Icon), Picture(Shot, marker: "kn-sk:" + Strokes));
            var parts = NoteParts.TakeOut(note);
            byte[] gray = NoteParts.PutBack(parts.Text, Nothing);

            var again = NoteParts.TakeOut(gray);
            Assert.Equal(parts.Text, again.Text);
            Assert.Equal(parts.Files.Select(f => (f.Hash, f.Payload)), again.Files.Select(f => (f.Hash, f.Payload)));
            Assert.All(again.Files, f => Assert.Null(f.Bytes));
            Assert.Equal(Form(note), Form(gray));
            Assert.Equal([Strokes], Attachments.MarkersIn(gray));   // or the next save would delete the strokes
        }

        [Fact]
        public void PicturesOfOneSizeThatArriveOneByOneEndUpInTheirPlaces()
        {
            byte[] first = Png(300, 200, 1), second = Png(300, 200, 2);
            byte[] note = Note(Picture(first), Picture(second));
            byte[] gray = NoteParts.PutBack(NoteParts.TakeOut(note).Text, Nothing);
            Assert.NotEqual(Pictures(gray)[0].Bytes, Pictures(gray)[1].Bytes);

            byte[] half = NoteParts.PutBack(NoteParts.TakeOut(gray).Text, From(second));
            Assert.Equal(second, Pictures(half)[1].Bytes);
            var left = NoteParts.TakeOut(half);
            Assert.Equal([null, second], left.Files.Select(f => f.Bytes));

            byte[] whole = NoteParts.PutBack(left.Text, From(first, second));
            Assert.Equal([first, second], Pictures(whole).Select(p => p.Bytes));
            Assert.Equal(Packages.Text(note), Packages.Text(whole));   // no trace of the gray ones
        }

        [Theory]
        [InlineData(400, 300, 400, 300)]
        [InlineData(4000, 3000, 4000, 3000)]
        [InlineData(12000, 6000, 4096, 2048)]   // a screen is smaller than that
        [InlineData(16, 16, 32, 32)]            // too small to hold the name
        [InlineData(1, 5000, 1, 4096)]
        [InlineData(0, 0, 160, 120)]            // a file that does not say
        public void TheGrayPictureHasTheShapeOfTheMissingOne(int width, int height, int grayWidth, int grayHeight)
        {
            string hash = Attachments.HashOf(Photo);
            byte[] gray = new MissingPicture(hash, "jpeg", width, height).Draw();
            Assert.Equal((grayWidth, grayHeight), PictureSize.Of(gray));
            Assert.Equal(new MissingPicture(hash, "jpeg", width, height), MissingPicture.Read(gray));
            Assert.True(gray.Length < 5000, gray.Length + " bytes");
        }

        [Fact]
        public void AGrayPictureSomebodyDrewOnIsAPictureOfItsOwn()
        {
            // The last row of a picture this small, with one pixel in it changed. The rows with the name are as they were.
            byte[] gray = new MissingPicture(Attachments.HashOf(Photo), "jpeg", 60, 40).Draw(), drawn = Png1Bit(60, 40, gray, changed: 60 * 40 - 5);
            Assert.NotNull(MissingPicture.Read(Png1Bit(60, 40, gray, changed: null)));
            Assert.Null(MissingPicture.Read(drawn));
        }

        // Packs the rows of a gray picture again, the way a drawing program would.
        private static byte[] Png1Bit(int width, int height, byte[] gray, int? changed)
        {
            int row = 1 + (width + 7) / 8, data = Encoding.ASCII.GetString(gray).IndexOf("IDAT", StringComparison.Ordinal) + 4;
            var rows = new byte[row * height];
            using (var inflate = new System.IO.Compression.DeflateStream(new MemoryStream(gray, data + 2, gray.Length - data - 2), System.IO.Compression.CompressionMode.Decompress))
                for (int got = 0, n; (n = inflate.Read(rows, got, rows.Length - got)) > 0;) got += n;
            if (changed is { } pixel) rows[pixel / width * row + 1 + pixel % width / 8] ^= (byte)(0x80 >> pixel % width % 8);
            var packed = new MemoryStream();
            using (var deflate = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionMode.Compress, leaveOpen: true)) deflate.Write(rows, 0, rows.Length);
            int length = (int)packed.Length + 2;
            // Nothing here checks the sums of a chunk, so they are left at 0.
            return [.. gray.Take(data - 8), 0, 0, (byte)(length >> 8), (byte)length, .. "IDAT"u8.ToArray(), 0x78, 0x9C, .. packed.ToArray(), 0, 0, 0, 0];
        }

        [Fact]
        public void TheSizeOfEveryKindOfFileIsRead()
        {
            Assert.Equal((1200, 700), PictureSize.Of(Shot));
            Assert.Equal((400, 300), PictureSize.Of(Photo));
            Assert.Equal((400, 300), PictureSize.Of([.. "GIF89a"u8, 0x90, 1, 0x2C, 1, .. new byte[20]]));
            byte[] head = [0x42, 0x4D, .. new byte[12], 40, 0, 0, 0];
            Assert.Equal((400, 300), PictureSize.Of([.. head, 0x90, 1, 0, 0, 0x2C, 1, 0, 0, .. new byte[20]]));
            Assert.Equal((400, 300), PictureSize.Of([.. head, 0x90, 1, 0, 0, 0xD4, 0xFE, 0xFF, 0xFF, .. new byte[20]]));   // written from the top down
            Assert.Equal((400, 300), PictureSize.Of([0x49, 0x49, 42, 0, 8, 0, 0, 0, 2, 0, 0, 1, 3, 0, 1, 0, 0, 0, 0x90, 1, 0, 0, 1, 1, 4, 0, 1, 0, 0, 0, 0x2C, 1, 0, 0, 0, 0, 0, 0]));
            Assert.Equal((400, 300), PictureSize.Of([0x4D, 0x4D, 0, 42, 0, 0, 0, 8, 0, 2, 1, 0, 0, 3, 0, 0, 0, 1, 1, 0x90, 0, 0, 1, 1, 0, 4, 0, 0, 0, 1, 0, 0, 1, 0x2C, 0, 0, 0, 0]));
            foreach (byte[] other in new byte[][] { [], [1, 2, 3], [0x89, 0x50, 0x4E, 0x47], [0xFF, 0xD8, 0xFF], [0x49, 0x49, 42, 0, 255, 255, 255, 255] })
                Assert.Equal((0, 0), PictureSize.Of(other));
        }

        [Fact]
        public void APictureInXamlThisCodeOnlyKeepsIsTakenOutToo()
        {
            const string open = "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\">";
            byte[] note = Packages.With(open + "<Paragraph><InlineUIContainer><Border><Image Source=\"./Image1.png\"/></Border></InlineUIContainer></Paragraph></Section>", ("Xaml/Image1.png", Shot));
            var parts = NoteParts.TakeOut(note);
            Assert.Equal(Shot, Assert.Single(parts.Files).Bytes);

            byte[] gray = NoteParts.PutBack(parts.Text, Nothing);
            Assert.Equal(Form(note), Form(gray));
            Assert.Equal(Shot, Assert.Single(NoteParts.TakeOut(NoteParts.PutBack(NoteParts.TakeOut(gray).Text, From(Shot))).Files).Bytes);
        }

        [Fact]
        public void AFileThatIsNotTheOneNamedCountsAsMissing()
        {
            byte[] back = NoteParts.PutBack(NoteParts.TakeOut(Note(Picture(Shot))).Text, _ => Photo);
            Assert.Null(Assert.Single(NoteParts.TakeOut(back).Files).Bytes);
        }

        [Fact]
        public void WhatIsNoRichNoteTravelsAsItIs()
        {
            byte[] whole = Note(Picture(Shot));
            byte[] outside = Packages.With("<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Paragraph><Image><Image.Source><BitmapImage UriSource=\"http://example.com/a.png\"/></Image.Source></Image></Paragraph></Section>");
            foreach (byte[] content in new byte[][] { [], Encoding.UTF8.GetBytes("# Markdown"), [.. whole.Take(whole.Length / 2)], outside })
            {
                var parts = NoteParts.TakeOut(content);
                Assert.Equal(content, parts.Text);
                Assert.Empty(parts.Files);
                Assert.Equal(content, NoteParts.PutBack(parts.Text, Nothing));
            }
        }

        [Fact]
        public void TheTextIsTheSameOnEverySystem()   // it is compared as bytes, so this hash may only change with a new header
        {
            byte[] text = NoteParts.TakeOut(Note(Picture(Photo, "jpeg"), Picture(Icon, marker: "kn-sk:" + Strokes))).Text;
            Assert.StartsWith("<?killernotes 1?><Section ", Encoding.UTF8.GetString(text));
            string hash = Attachments.HashOf(text);
            Assert.True(hash == "78b4c6ba02b1bebc1b3c456cda86f98b0f57a71ffcdd040b3baa9a0f7d499b4f", hash);
        }
    }
}
