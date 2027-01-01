using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>A note written to a file has to come out the same on Windows, which reads it with WPF, and on Linux,
    /// which does not.</summary>
    public class NoteFileTests
    {
        private static readonly Attachment Take = new(AttachmentKind.Recording, [1, 2, 3], 65_000);

        [Fact]
        public void EveryNoteOfTheCorpusGivesTheSameMarkdownFile() => Sta.Run(() =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "kn-notefile-" + Guid.NewGuid().ToString("N"));
            try
            {
                var wrong = new List<string>();
                int n = 0;
                // A note whose own font is Consolas has a test of its own, below.
                foreach (var note in NoteCorpus.Build().ToDictionary(p => p.Key, p => NotePackage.Write(NotePackage.Read(p.Value).With("FontFamily", "Segoe UI"))))
                    foreach (bool held in new[] { true, false })
                    {
                        Attachment? Find(string hash) => held ? Take : null;
                        string theirs = Path.Combine(folder, "wpf" + ++n), ours = Path.Combine(folder, "node" + n);
                        Directory.CreateDirectory(theirs);
                        Directory.CreateDirectory(ours);
                        var want = MarkdownWriter.FromDocument(NoteCorpus.Load(note.Value), Path.Combine(theirs, "A note.md"), Find);
                        var got = NoteMarkdownFile.Of(NotePackage.Read(note.Value), Path.Combine(ours, "A note.md"), Find);
                        Compare(note.Key, want.Markdown, got.Markdown, wrong);
                        if (want.Lost != got.Lost) wrong.Add($"{note.Key}: want {want.Lost} lost, got {got.Lost}");
                        if (!Names(theirs).SequenceEqual(Names(ours))) wrong.Add($"{note.Key}: the files beside it differ");
                    }
                Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

            static string[] Names(string root) => [.. Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(f => f.Substring(root.Length)).OrderBy(f => f, StringComparer.Ordinal)];
        });

        /// <summary>WPF puts the note's font on every paragraph as it loads one, and all of it would be code.</summary>
        [Fact]
        public void TheFontOfTheWholeNoteMakesNoTextCode()
        {
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("plain")),
                NoteNode.Paragraph(NoteNode.Run("code").With("FontFamily", "Consolas"))).With("FontFamily", "Consolas");
            Assert.Equal("plain\r\n\r\n```\r\ncode\r\n```\r\n", NoteMarkdownFile.Of(note, @"C:\x\a.md", null).Markdown);
        }

        /// <summary>Ctrl+= in the editor: subscript and superscript leave in a page and in Markdown as sub and sup.</summary>
        [Fact]
        public void SubscriptAndSuperscriptLeaveAsSubAndSup() => Sta.Run(() =>
        {
            var note = NotePackage.Read(NoteCorpus.Build()["variants"]);
            Assert.Contains("H<sub>2</sub>O and x<sup>n</sup>", NoteHtmlFile.Of(note, colors: false));
            Assert.Contains("H<sub>2</sub>O and x<sup>n</sup>", NoteMarkdownFile.Of(note, @"C:\x\a.md", null).Markdown);
            Assert.Contains("CO<sub>2</sub> and E=mc<sup>2</sup>", NoteHtmlFile.Of(note, colors: false));
            Assert.Contains("CO<sub>2</sub> and E=mc<sup>2</sup>", NoteMarkdownFile.Of(note, @"C:\x\a.md", null).Markdown);
            var document = NoteCorpus.Load(NoteCorpus.Build()["variants"]);
            Assert.Contains("CO<sub>2</sub> and E=mc<sup>2</sup>", HtmlExport.FragmentFromDocument(document));

            // RTF from the Linux and Android writer: a 2.0.0 note exported before it was ever saved again keeps its subscript.
            string Shifts(byte[] rtf) => string.Concat(System.Text.RegularExpressions.Regex.Matches(Encoding.ASCII.GetString(rtf), @"\\(sub|super)\b").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value + ";"));
            using (var file = new MemoryStream()) { NoteRtf.Write(note, file); Assert.Equal("sub;super;sub;super;", Shifts(file.ToArray())); }
        });

        [Fact]
        public void EveryNoteOfTheCorpusGivesTheSamePage() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (var note in NoteCorpus.Build())
            {
                var document = NoteCorpus.Load(note.Value);
                Shell.MainWindow.NormalizeThemeColors(document);
                Compare(note.Key, Drawn(HtmlExport.FromDocument(document, "A <note>", "#111111", "#EEEEEE", "#B982E3", "#333333")),
                    NoteHtmlFile.Page(NoteHtmlFile.Of(NotePackage.Read(note.Value), colors: true), "A <note>", "#111111", "#EEEEEE", "#B982E3", "#333333"), wrong);
            }
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
        });

        [Fact]
        public void EveryNoteOfTheCorpusGivesTheSameFragmentForTheClipboard() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (var note in NoteCorpus.Build())
                Compare(note.Key, Drawn(HtmlExport.FragmentFromDocument(NoteCorpus.Load(note.Value))), NoteHtmlFile.Of(NotePackage.Read(note.Value), colors: false), wrong);
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
        });

        [Fact]
        public void TemplateTokensAreFilledInEveryRunAndNothingElseChanges() => Sta.Run(() =>
        {
            var now = new DateTime(2026, 9, 1, 14, 5, 0);
            foreach (var note in NoteCorpus.Build().Values)
            {
                var document = NoteCorpus.Load(note);
                TemplateText.ExpandDocument(document, now);
                Assert.Equal(NoteCorpus.Text(document), NoteText.Of(TemplateText.Expand(NotePackage.Read(note), now)));
            }
            var cell = NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run("on {DATE} at {time}, {else}").With("FontWeight", "Bold")));
            var run = TemplateText.Expand(cell, now).Children[0].Children[0];
            Assert.Equal("on 2026-09-01 at 14:05, {else}", run.Text);
            Assert.Equal("Bold", run["FontWeight"]);
        });

        /// <summary>WPF writes a recording's name where the engine leaves its picture. The app exports and copies a note with
        /// recordings through RecordingText first (RecordingExportTests), so neither is ever in a file. The name is in the language a
        /// test running beside this one has the app in.</summary>
        private static string Drawn(string page) => Regex.Replace(page, @"\[[^\[\]<>]+ 0:00\]", "<img src=\"data:image/png;base64,\"/>");

        private static void Compare(string name, string want, string got, List<string> wrong)
        {
            // WPF packs a picture again and the engine passes on the stored file, so the bytes are not the same.
            want = Regex.Replace(want, "base64,[^\"]*", "base64");
            got = Regex.Replace(got, "base64,[^\"]*", "base64");
            if (want == got) return;
            int at = Enumerable.Range(0, Math.Max(want.Length, got.Length)).First(i => i >= want.Length || i >= got.Length || want[i] != got[i]);
            string Part(string s) => s.Substring(Math.Max(0, Math.Min(s.Length, at - 80)), Math.Min(200, s.Length - Math.Max(0, Math.Min(s.Length, at - 80))));
            wrong.Add($"{name}, character {at}\n  want {Part(want)}\n  got  {Part(got)}");
        }
    }
}
