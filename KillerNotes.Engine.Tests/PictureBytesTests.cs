using System.IO.Compression;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The files of a note's pictures through a save by WPF, which packs every picture again.</summary>
    public sealed class PictureBytesTests
    {
        private const string Part = "Xaml/Image1.png";   // what is in the file counts, not what it is called
        private readonly Dictionary<string, byte[]> _held = [];

        [Fact]
        public void TheFileComesBackAndNothingElseInTheNoteChanges()
        {
            byte[] note = Note(Picture(), Jpeg(40, 30, 1));
            byte[] named = PictureBytes.Named(note, _held);
            Assert.Contains("<Image ToolTip=\"kn-pic:", Packages.Text(named));

            byte[] saved = PictureBytes.Restored(Note(Packages.Text(named), Jpeg(40, 30, 2)), _held);
            Assert.Equal(Jpeg(40, 30, 1), File(saved));
            Assert.Equal(Packages.Text(note), Packages.Text(saved));
        }

        [Fact]
        public void ACopyWindowsMadeInsideTheNoteKeepsTheNameOfTheFirstFile()
        {
            string named = Packages.Text(PictureBytes.Named(Note(Picture(), Jpeg(40, 30, 1)), _held));
            byte[] dragged = PictureBytes.Named(Note(named, Jpeg(40, 30, 2)), _held);
            Assert.Equal(named, Packages.Text(dragged));
            Assert.Equal(Jpeg(40, 30, 1), File(PictureBytes.Restored(dragged, _held)));
        }

        [Fact]
        public void ANameWithoutItsFileGivesWayToTheFileThatIsThere()
        {
            string named = Packages.Text(PictureBytes.Named(Note(Picture(), Jpeg(40, 30, 1)), []));
            byte[] again = PictureBytes.Named(Note(named, Jpeg(40, 30, 2)), _held);
            Assert.Equal(Jpeg(40, 30, 2), Assert.Single(_held).Value);
            Assert.DoesNotContain("kn-pic", Packages.Text(PictureBytes.Restored(again, _held)));
        }

        [Fact]
        public void APictureOfAnotherSizeOrKindStaysAsItWasSaved()
        {
            string named = Packages.Text(PictureBytes.Named(Note(Picture(), Jpeg(40, 30, 1)), _held));
            foreach (byte[] other in new[] { Jpeg(41, 30, 2), Gif(3) })
            {
                byte[] saved = PictureBytes.Restored(Note(named, other), _held);
                Assert.Equal(other, File(saved));
                Assert.DoesNotContain("kn-pic", Packages.Text(saved));
            }
        }

        [Fact]
        public void SketchesRecordingsAndNotesWithoutPicturesAreLeftAlone()
        {
            byte[] sketch = Note(Picture(" ToolTip=\"kn-sk:" + new string('a', 64) + "\""), Jpeg(40, 30, 1));
            byte[] words = Packages.With("<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Paragraph>&lt;Image</Paragraph></Section>");
            foreach (byte[] note in new[] { sketch, words, [1, 2, 3], [] })
            {
                Assert.Same(note, PictureBytes.Named(note, _held));
                Assert.Same(note, PictureBytes.Restored(note, _held));
            }
            Assert.Empty(_held);
        }

        private static byte[] Note(string xaml, byte[] picture) => Packages.With(xaml, (Part, picture));

        private static string Picture(string attributes = "") =>
            "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\"><Paragraph>a &gt; é</Paragraph>" +
            $"<Paragraph><InlineUIContainer><Image{attributes} Width=\"20\"><Image.Source><BitmapImage UriSource=\"./Image1.png\" /></Image.Source></Image>" +
            "</InlineUIContainer></Paragraph></Section>";

        // As much of a file as is looked at: a start, a size, and something that tells two apart.
        private static byte[] Jpeg(int width, int height, byte which) =>
            [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 1, 0xFF, 0xC0, 0, 17, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, .. Enumerable.Repeat(which, 40)];

        private static byte[] Gif(byte which) => [0x47, 0x49, 0x46, .. Enumerable.Repeat(which, 40)];

        private static byte[] File(byte[] package)
        {
            using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
            using var part = (zip.GetEntry(Part) ?? throw new InvalidOperationException("The picture is gone.")).Open();
            var copy = new MemoryStream();
            part.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
