using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>A note is drawn in the note font chosen now, not in the one it was saved with. A note saved in any
    /// font but Segoe UI kept that one.</summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class NoteFontTests
    {
        [Theory]
        [InlineData("Georgia", "Segoe UI")]
        [InlineData("Georgia", "Verdana")]
        [InlineData("Segoe UI", "Georgia")]
        public void ANoteFollowsTheNoteFontAndKeepsAFontOfItsOwn(string saved, string now) => Sta.Run(() =>
        {
            var before = Editor(saved);
            before.Document.Blocks.Clear();
            before.Document.Blocks.Add(new Paragraph { Inlines = { new Run("plain"), new Run("code") { FontFamily = new FontFamily("Consolas") } } });
            before.Document.Blocks.Add(new List(new ListItem(new Paragraph(new Run("item")))));
            byte[] note = RichPackage.Save(before.Document, []);

            var after = Editor(now);
            after.Document.Blocks.Clear();
            RichPackage.Load(after.Document, note, []);
            MainWindow.NormalizeContentFont(after.Document);

            Assert.Equal([now, "Consolas", now], Runs(after.Document).Select(r => r.FontFamily.Source));
        });

        [Fact]
        public void ANoteChangedWithoutTheEditorDoesNotGetItsOldFontPinned() => Sta.Run(() =>
        {
            var before = Editor("Georgia");
            before.Document.Blocks.Clear();
            before.Document.Blocks.Add(new Paragraph(new Run("plain")));
            // As a quick note, a template and replacing in all notes do it.
            var document = new FlowDocument();
            RichPackage.Load(document, RichPackage.Save(before.Document, []), []);
            byte[] changed = RichPackage.Save(document, []);

            var after = Editor("Verdana");
            after.Document.Blocks.Clear();
            RichPackage.Load(after.Document, changed, []);
            MainWindow.NormalizeContentFont(after.Document);
            Assert.Equal("Verdana", Assert.Single(Runs(after.Document)).FontFamily.Source);
        });

        private static RichTextBox Editor(string font) => new() { FontFamily = new FontFamily(font) };

        private static List<Run> Runs(FlowDocument document)
        {
            var runs = new List<Run>();
            for (var at = document.ContentStart; at != null; at = at.GetNextContextPosition(LogicalDirection.Forward))
                if (at.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart && at.GetAdjacentElement(LogicalDirection.Forward) is Run run)
                    runs.Add(run);
            return runs;
        }
    }
}
