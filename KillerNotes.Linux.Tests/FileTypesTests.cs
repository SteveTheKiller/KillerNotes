using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The Linux menu entry offers KillerNotes for the same files Windows does (App.xaml.cs registers .kndb and
    /// .knote as their own types, and opens .md, .markdown, .txt, .rtf, .log, .html and .htm), and a database and a
    /// shared note are told apart by the file manager, as Explorer does.</summary>
    public sealed class FileTypesTests
    {
        private static string Repo()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerNotes.csproj"))) return dir.FullName;
            throw new DirectoryNotFoundException("the repository");
        }

        private static string Package(string file) => Path.Combine(Repo(), "Linux", "Package", file);

        private static string[] Claimed()
        {
            var line = File.ReadAllLines(Package("net.thekiller.KillerNotes.desktop")).Single(l => l.StartsWith("MimeType="));
            return line["MimeType=".Length..].Split(';', StringSplitOptions.RemoveEmptyEntries);
        }

        [Theory]
        [InlineData("text/markdown")]
        [InlineData("text/plain")]
        [InlineData("application/rtf")]
        [InlineData("text/x-log")]
        [InlineData("text/html")]
        [InlineData("application/x-killernotes-database")]
        [InlineData("application/x-killernotes-note")]
        public void TheMenuEntryOpensWhatWindowsOpens(string type) => Assert.Contains(type, Claimed());

        [Theory]
        [InlineData("application/x-killernotes-database", "*.kndb", "application-x-killernotes-database")]
        [InlineData("application/x-killernotes-note", "*.knote", "application-x-killernotes-note")]
        public void ADatabaseAndASharedNoteAreTheirOwnTypes(string type, string glob, string icon)
        {
            XNamespace mime = "http://www.freedesktop.org/standards/shared-mime-info";
            var entry = XDocument.Load(Package("killernotes-mime.xml")).Root!.Elements(mime + "mime-type").Single(e => (string?)e.Attribute("type") == type);
            Assert.Equal([glob], entry.Elements(mime + "glob").Select(g => (string?)g.Attribute("pattern")));
            Assert.Equal(icon, (string?)entry.Element(mime + "icon")?.Attribute("name"));
            Assert.Matches(new Regex(Regex.Escape($"{icon}.png")), File.ReadAllText(Package("build-packages.sh")));
        }

        /// <summary>The packages turn each Windows icon into the PNG the file manager shows, the way build-packages.sh
        /// runs it: a 256 pixel RGBA picture with clear corners and a solid middle.</summary>
        [Theory]
        [InlineData("kn-db.ico")]
        [InlineData("kn-note.ico")]
        public void TheIconBecomesAPictureTheFileManagerCanShow(string icon)
        {
            string png = Path.Combine(Path.GetTempPath(), $"kn-icon-{Guid.NewGuid():N}.png");
            try
            {
                using (var python = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python3")
                {
                    ArgumentList = { Package("ico-to-png.py"), Path.Combine(Repo(), "Resources", icon), png },
                    RedirectStandardError = true,
                })!)
                {
                    string error = python.StandardError.ReadToEnd();
                    python.WaitForExit();
                    Assert.True(python.ExitCode == 0, error);
                }
                byte[] file = File.ReadAllBytes(png);
                Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, file[..8]);
                Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(file, 12, 4));
                int Big(int at) => file[at] << 24 | file[at + 1] << 16 | file[at + 2] << 8 | file[at + 3];
                Assert.Equal((256, 256), (Big(16), Big(20)));
                Assert.Equal((8, 6), (file[24], file[25]));   // 8 bits a channel, RGBA

                using var pixels = new MemoryStream();
                for (int at = 8; at < file.Length;)
                {
                    int length = Big(at);
                    if (System.Text.Encoding.ASCII.GetString(file, at + 4, 4) == "IDAT") pixels.Write(file, at + 8, length);
                    at += 12 + length;
                }
                pixels.Position = 0;
                using var rows = new MemoryStream();
                using (var unpack = new System.IO.Compression.ZLibStream(pixels, System.IO.Compression.CompressionMode.Decompress)) unpack.CopyTo(rows);
                byte[] raw = rows.ToArray();
                const int Row = 1 + 256 * 4;
                Assert.Equal(256 * Row, raw.Length);
                byte Alpha(int x, int y) { Assert.Equal(0, raw[y * Row]); return raw[y * Row + 1 + x * 4 + 3]; }
                Assert.Equal(0, Alpha(0, 0));
                Assert.Equal(0, Alpha(255, 255));
                Assert.Equal(255, Alpha(128, 128));
            }
            finally { File.Delete(png); }
        }
    }
}
