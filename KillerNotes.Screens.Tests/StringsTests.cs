using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The language files of the desktop and of the phone app.</summary>
    public sealed class StringsTests
    {
        private static readonly XName Key = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

        /// <summary>WPF turns a line break into a space, one written as a character code too, unless the text says
        /// xml:space="preserve".</summary>
        [Fact]
        public void EveryTextWithALineBreakKeepsIt()
        {
            string[] files = [.. Directory.GetFiles(Path.Combine(Repo(), "Strings"), "*.xaml"), .. Directory.GetFiles(Path.Combine(Repo(), "Screens", "Strings"), "*.xaml")];
            Assert.Equal(56, files.Length);
            string[] lost = [.. files.SelectMany(file => (XDocument.Load(file, LoadOptions.PreserveWhitespace).Root?.Elements() ?? [])
                .Where(text => text.Value.Trim().Contains('\n') && (string?)text.Attribute(XNamespace.Xml + "space") != "preserve")
                .Select(text => $"{Path.GetFileName(file)}: {text.Attribute(Key)?.Value}"))];
            Assert.True(lost.Length == 0, $"{lost.Length} texts lose their line breaks:\n" + string.Join("\n", lost));
        }

        private static string Repo([CallerFilePath] string here = "") =>
            Directory.GetParent(here)?.Parent?.FullName ?? throw new DirectoryNotFoundException(here);
    }
}
