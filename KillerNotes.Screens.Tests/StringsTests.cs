using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KillerFamily.Sync;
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
            Assert.Equal(60, files.Length);
            string[] lost = [.. files.SelectMany(file => (XDocument.Load(file, LoadOptions.PreserveWhitespace).Root?.Elements() ?? [])
                .Where(text => text.Value.Trim().Contains('\n') && (string?)text.Attribute(XNamespace.Xml + "space") != "preserve")
                .Select(text => $"{Path.GetFileName(file)}: {text.Attribute(Key)?.Value}"))];
            Assert.True(lost.Length == 0, $"{lost.Length} texts lose their line breaks:\n" + string.Join("\n", lost));
        }

        /// <summary>Everything the shared core has to say about sync, with as many things in it as the core puts in, and the texts of
        /// sync's pages as the English file has them.</summary>
        [Fact]
        public void EveryLanguageHasTheSentencesAboutSync()
        {
            string[] files = Directory.GetFiles(Path.Combine(Repo(), "Strings"), "*.xaml");
            Assert.Equal(30, files.Length);
            var keys = Texts(files.Single(f => Path.GetFileName(f) == "en-US.xaml")).Where(t => t.Key.StartsWith(SyncSentences.Start, StringComparison.Ordinal)).ToDictionary(t => t.Key, t => Places(t.Value).Count());
            foreach (var (key, with) in SyncSentences.Keys.Concat(SyncDesk.Keys)) keys[key] = with;
            var wrong = new List<string>();
            foreach (string file in files)
            {
                var texts = Texts(file);
                foreach (var (key, with) in keys)
                {
                    string text = texts.GetValueOrDefault(key, "");
                    if (text.Length == 0 || !Places(text).SequenceEqual(Enumerable.Range(0, with))) wrong.Add($"{Path.GetFileName(file)}: {key} \"{text}\"");
                }
            }
            Assert.True(wrong.Count == 0, $"{wrong.Count} are missing or have other places in them:\n" + string.Join("\n", wrong));

            static Dictionary<string, string> Texts(string file) => (XDocument.Load(file).Root?.Elements() ?? []).Where(t => t.Attribute(Key) != null).ToDictionary(t => t.Attribute(Key)!.Value, t => t.Value);
            static IEnumerable<int> Places(string text) => Regex.Matches(text, @"\{(\d+)\}").Select(m => int.Parse(m.Groups[1].Value)).Distinct().Order();   // a name can stand in two sentences
        }

        private static string Repo([CallerFilePath] string here = "") =>
            Directory.GetParent(here)?.Parent?.FullName ?? throw new DirectoryNotFoundException(here);
    }
}
