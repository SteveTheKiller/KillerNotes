using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // A format bar button whose format is on under the caret wears the on face, and loses it
    // when the caret moves to text without that format. Off screen; the window is never shown.
    [Collection("Application resources")]
    public sealed class FormatBarStateTests
    {
        [Fact]
        public void TheButtonsOfTheFormatsUnderTheCaretWearTheOnFace() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            typeof(MainWindow).GetField("_currentId", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 1L);
            var styled = new Run("styled") { FontWeight = FontWeights.Bold, FontStyle = FontStyles.Italic, FontFamily = new FontFamily("Consolas") };
            styled.TextDecorations = new TextDecorationCollection(TextDecorations.Underline.Concat(TextDecorations.Strikethrough));
            var plain = new Run("plain");
            var item = new ListItem(new Paragraph(new Run("item")));
            var doc = new FlowDocument(new Paragraph(styled));
            doc.Blocks.Add(new Paragraph(plain));
            doc.Blocks.Add(new List(item) { MarkerStyle = TextMarkerStyle.Decimal });
            ((Paragraph)doc.Blocks.FirstBlock).Inlines.Add(new Run(" "));
            window.Editor.Document = doc;

            void At(TextPointer p) { window.Editor.Selection.Select(p, p); window.UpdateFormatBarState(); }
            System.Windows.Controls.Button[] inline = [window.FmtBoldBtn, window.FmtItalicBtn, window.FmtUnderlineBtn, window.FmtStrikeBtn, window.FmtMonoBtn];

            At(styled.ContentStart.GetPositionAtOffset(3)!);
            foreach (var b in inline) Assert.True(Equals(b.Tag, "on"), $"{b.Name} has no ring inside bold, italic, underlined, struck mono text");
            Assert.Null(window.FmtNumberingBtn.Tag);

            At(plain.ContentStart.GetPositionAtOffset(2)!);
            foreach (var b in inline) Assert.True(b.Tag is null, $"{b.Name} keeps its ring in plain text");

            At(((Run)((Paragraph)item.Blocks.FirstBlock).Inlines.FirstInline).ContentStart.GetPositionAtOffset(1)!);
            Assert.Equal("on", window.FmtNumberingBtn.Tag);
            Assert.Null(window.FmtBulletsBtn.Tag);

            ((List)doc.Blocks.LastBlock).MarkerStyle = TextMarkerStyle.Disc;
            window.UpdateFormatBarState();
            Assert.Equal("on", window.FmtBulletsBtn.Tag);
            Assert.Null(window.FmtNumberingBtn.Tag);

            // A heading line lights H; a checkbox line lights the box.
            var line = new Paragraph(new Run(Checklist.Prefix(false, false) + "task"));
            doc.Blocks.Add(line);
            At(line.ContentEnd);
            Assert.Equal("on", window.FmtCheckBtn.Tag);
            Assert.Null(window.FmtHeadingBtn.Tag);
        });
    }
}
