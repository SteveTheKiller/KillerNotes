using System.Linq;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>A rule's style, which either app has to read as the other one wrote it.</summary>
    public class NoteRuleTests
    {
        public static TheoryData<int, double> Styles() => RuleAppearanceTests.Styles();

        private static RuleAppearance Windows(NoteRule rule) =>
            new((TableLinePattern)(int)rule.Pattern, rule.Thickness, (Color)ColorConverter.ConvertFromString(rule.Color));

        private static NoteRule Style(int pattern, double weight) => new((RulePattern)pattern, weight, "#FFDD504B");

        [Theory]
        [MemberData(nameof(Styles))]
        public void WindowsReadsTheStyleItWasGiven(int pattern, double weight) => Sta.Run(() =>
        {
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("above"))));
            Assert.True(editor.InsertRule(Style(pattern, weight)));
            var document = NoteCorpus.Load(NotePackage.Write(editor.Note));
            var rule = document.Blocks.SelectMany(b => b is Section s ? s.Blocks.ToArray() : [b]).OfType<Paragraph>().Single(MainWindow.IsRule);
            Assert.Equal(Windows(Style(pattern, weight)), RuleStyle.Read(rule));
        });

        [Theory]
        [MemberData(nameof(Styles))]
        public void TheStyleWindowsWroteIsRead(int pattern, double weight) => Sta.Run(() =>
        {
            var document = new FlowDocument(new Paragraph(new Run("above")));
            document.Blocks.Add(RuleStyle.Create(Windows(Style(pattern, weight))));
            document.Blocks.Add(new Paragraph(new Run("below")));
            var rule = new NoteEditor(NotePackage.Read(NoteCorpus.Save(document))).Blocks.Single(b => NoteEditor.IsRule(b.Node));
            Assert.Equal(Style(pattern, weight), NoteRule.Read(rule.Node));
        });

        [Fact]
        public void OnlyTheSelectedRulesChangeAndInOneStep()
        {
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("a")), NoteRule.Default.Create(),
                NoteNode.Paragraph(NoteNode.Run("b")), NoteRule.Default.Create(), NoteNode.Paragraph(NoteNode.Run("c")), NoteRule.Default.Create(), NoteNode.Paragraph()));
            editor.Select(new(0, 0), new(4, 1));
            var red = Style(1, 4);
            Assert.Equal([NoteRule.Default, NoteRule.Default], editor.SelectedRules);
            Assert.Equal(2, editor.StyleRules(red));
            Assert.Equal([red, red, NoteRule.Default], editor.Blocks.Where(b => NoteEditor.IsRule(b.Node)).Select(b => NoteRule.Read(b.Node)));
            editor.Undo();
            Assert.False(editor.CanUndo);
            Assert.Equal([NoteRule.Default, NoteRule.Default], editor.SelectedRules);
        }
    }
}
