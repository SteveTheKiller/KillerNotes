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
    }
}
