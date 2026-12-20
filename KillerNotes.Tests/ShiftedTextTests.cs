using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Ctrl+= stores subscript as RTF and the Linux and Android editors do, BaselineAlignment and two thirds of
    /// the size, and off gives the size back. KillerNotes.Engine.Tests holds the same cases for the other editors.</summary>
    public sealed class ShiftedTextTests
    {
        private static RichTextBox Open(double? line, double? own, out FlowDocument document)
        {
            var two = new Run("2");
            if (own is { } o) two.FontSize = o;
            var p = new Paragraph();
            p.Inlines.Add(new Run("H"));
            p.Inlines.Add(two);
            p.Inlines.Add(new Run("O"));
            if (line is { } l) p.FontSize = l;
            document = new FlowDocument(p) { FontSize = 12 };
            var box = new RichTextBox(document);
            box.Selection.Select(two.ContentStart, two.ContentEnd);
            return box;
        }

        private static Run Two(FlowDocument document) =>
            ((Paragraph)document.Blocks.FirstBlock).Inlines.OfType<Run>().First(r => r.Text.Contains("2"));

        private static (object Baseline, object Size) Own(Run run) =>
            (run.ReadLocalValue(Inline.BaselineAlignmentProperty), run.ReadLocalValue(TextElement.FontSizeProperty));

        [Theory]
        [InlineData(null, null, 8.0, null)]        // the note's 12
        [InlineData(24.0, null, 16.0, null)]       // a heading's paragraph size
        [InlineData(null, 18.0, 12.0, 18.0)]       // a size of its own
        public void SubscriptIsSmallerAndLowAndOffGivesTheSizeBack(double? line, double? own, double on, double? off) => Sta.Run(() =>
        {
            var box = Open(line, own, out var document);
            object Off = off is { } o ? o : DependencyProperty.UnsetValue;

            ShiftedText.Toggle(box, BaselineAlignment.Subscript);
            Assert.Equal(((object)BaselineAlignment.Subscript, (object)on), Own(Two(document)));
            ShiftedText.Toggle(box, BaselineAlignment.Superscript);
            Assert.Equal(((object)BaselineAlignment.Superscript, (object)on), Own(Two(document)));
            ShiftedText.Toggle(box, BaselineAlignment.Superscript);
            Assert.Equal((DependencyProperty.UnsetValue, Off), Own(Two(document)));
            for (int i = 0; i < 4; i++) ShiftedText.Toggle(box, BaselineAlignment.Subscript);
            Assert.Equal((DependencyProperty.UnsetValue, Off), Own(Two(document)));
        });

        // A 2.0.0 note keeps Ctrl+= as Typography.Variants. Opened, it takes the stored form, which then saves with no
        // Typography.Variants left, and the Linux and Android reader sees the same subscript.
        [Fact]
        public void AnOldNoteTakesTheStoredFormAndLinuxReadsIt() => Sta.Run(() =>
        {
            var box = Open(null, null, out var document);
            Typography.SetVariants(Two(document), FontVariants.Subscript);
            ShiftedText.Normalize(document);
            Assert.Equal(((object)BaselineAlignment.Subscript, (object)8.0), Own(Two(document)));
            Assert.Equal(BaselineAlignment.Subscript, ShiftedText.At(box));

            using var ms = new MemoryStream();
            new TextRange(document.ContentStart, document.ContentEnd).Save(ms, DataFormats.XamlPackage);
            var node = NotePackage.Read(ms.ToArray());
            var runs = node.Children.SelectMany(Flatten).Where(n => n.Kind == NodeKind.Run && n.Text.Contains('2')).ToList();
            Assert.Single(runs);
            Assert.Equal(("Subscript", "8", null), (runs[0]["BaselineAlignment"], runs[0]["FontSize"], runs[0]["Typography.Variants"]));
        });

        internal static System.Collections.Generic.IEnumerable<NoteNode> Flatten(NoteNode node) =>
            new[] { node }.Concat(node.Children.SelectMany(Flatten));
    }

    // The real window: a 2.0.0 note opens with its subscript drawn and nothing saved, and Ctrl+= goes through the
    // editor's own command. Opens a window, so it runs with the window tests, never on Steve's desktop.
    [Collection("Application resources")]
    public sealed class ShiftedTextWindowTests
    {
        private static System.Collections.Generic.IEnumerable<object> Inside(object node) =>
            node is DependencyObject d ? new[] { node }.Concat(LogicalTreeHelper.GetChildren(d).Cast<object>().SelectMany(Inside)) : new[] { node };

        private static void Wait(double seconds)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(seconds) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        [Fact]
        public void AnOldNoteOpensUnchangedAndCtrlEqualsShiftsInTheEditor() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            window.Width = 1200; window.Height = 700;
            MarkdownAuthoringTests.Ready(window);
            var p = new Paragraph();
            p.Inlines.Add(new Run("H"));
            var old = new Run("H");
            Typography.SetVariants(old, FontVariants.Subscript);
            p.Inlines.Add(old);
            p.Inlines.Add(new Run("H"));
            var document = new FlowDocument(p) { FontSize = 13 };
            byte[] blob;
            using (var ms = new MemoryStream()) { new TextRange(document.ContentStart, document.ContentEnd).Save(ms, DataFormats.XamlPackage); blob = ms.ToArray(); }
            long id = NoteStore.Create("Water", blob, "HHH");
            var modified = NoteStore.GetNote(id)!.Modified;
            typeof(Shell.MainWindow).GetMethod("RefreshList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                null, new[] { typeof(bool) }, null)!.Invoke(window, new object[] { false });
            host.OpenNote(id);
            Wait(3);   // longer than the autosave's two seconds

            var editor = (RichTextBox)window.FindName("Editor");
            System.Collections.Generic.List<Run> Runs() => [.. Inside(editor.Document).OfType<Run>().Where(r => r.Text.Length > 0)];
            Assert.Contains(Runs(), r => r.BaselineAlignment == BaselineAlignment.Subscript);
            Assert.Equal(modified, NoteStore.GetNote(id)!.Modified);
            Assert.Equal(blob, NoteStore.LoadContent(id));

            // Ctrl+= on the last H, through the editor's own command, and Undo takes it back in one step.
            var last = Runs().Last();
            editor.Selection.Select(last.ContentEnd.GetPositionAtOffset(-1)!, last.ContentEnd);
            EditingCommands.ToggleSubscript.Execute(null, editor);
            Assert.Equal(2, Runs().Count(r => r.BaselineAlignment == BaselineAlignment.Subscript));
            Assert.DoesNotContain(Runs(), r => r.ReadLocalValue(Typography.VariantsProperty) != DependencyProperty.UnsetValue);
            Assert.True(editor.Undo());
            Assert.Equal(1, Runs().Count(r => r.BaselineAlignment == BaselineAlignment.Subscript));
            Assert.True(editor.Redo());

            if (System.Environment.GetEnvironmentVariable("KN_ICON_OUT") is { Length: > 0 } dir)
            {
                editor.Selection.Select(editor.Document.ContentEnd, editor.Document.ContentEnd);
                window.UpdateLayout();
                var at = editor.TransformToAncestor(window).Transform(new Point());
                var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                shot.Render(window);
                var crop = new System.Windows.Media.Imaging.CroppedBitmap(shot, new Int32Rect((int)at.X, (int)at.Y, 160, 60));
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
                using var file = File.Create(Path.Combine(dir, "sub-windows.png"));
                png.Save(file);
            }
        });
    }
}
