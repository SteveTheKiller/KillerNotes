using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Ctrl+Shift+V pastes the clipboard's text alone: no formatting of its own, the look of the line it lands
    /// in, its lines as lines, as on Linux. The box is never shown.</summary>
    [Collection("Application resources")]
    public class PlainPasteTests
    {
        [Fact]
        public void PlainTextTakesTheLookOfItsLine() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("start ") { FontStyle = FontStyles.Italic });
            var box = new RichTextBox(new FlowDocument(line));
            box.CaretPosition = line.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);

            MainWindow.PastePlainInto(box, "first line\r\nsecond line");

            var paragraphs = box.Document.Blocks.OfType<Paragraph>().ToList();
            Assert.Equal("start first line", new TextRange(paragraphs[0].ContentStart, paragraphs[0].ContentEnd).Text);
            Assert.Contains(paragraphs, p => new TextRange(p.ContentStart, p.ContentEnd).Text == "second line");
            var pasted = new TextRange(paragraphs[0].ContentStart, paragraphs[0].ContentEnd);
            Assert.Equal(FontStyles.Italic, pasted.GetPropertyValue(TextElement.FontStyleProperty));
            Assert.Equal(FontWeights.Normal, pasted.GetPropertyValue(TextElement.FontWeightProperty));
        });

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

        // The whole key path in the real window: Ctrl and Shift held in the thread's key state, as Keyboard.Modifiers
        // reads them, and V through the input manager to the window's shortcuts while the note has focus.
        [Fact]
        public void CtrlShiftVInTheNotePastesTheTextAlone() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            ((Button)window.FindName("NewNoteBtn")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var editor = (RichTextBox)window.FindName("Editor");
            editor.Focus();
            Assert.True(editor.IsKeyboardFocusWithin, "the note has no keyboard focus");
            // The system clipboard is shared with every app on the machine, so the test hands over the text itself.
            var read = MainWindow.PlainClipboardText;
            MainWindow.PlainClipboardText = () => "Bold words";
            var saved = new byte[256];
            GetKeyboardState(saved);
            var held = (byte[])saved.Clone();
            foreach (int vk in new[] { 0x10, 0x11, 0xA0, 0xA2 }) held[vk] = 0x80;   // Shift, Ctrl, left Shift, left Ctrl
            try
            {
                SetKeyboardState(held);
                Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, Keyboard.Modifiers);
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, Key.V)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent, Source = editor });
            }
            finally { SetKeyboardState(saved); MainWindow.PlainClipboardText = read; }
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            var all = new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd);
            Assert.True(all.Text.Contains("Bold words"), $"nothing pasted; the note reads [{all.Text.Trim()}]");
            Assert.Equal(FontWeights.Normal, all.GetPropertyValue(TextElement.FontWeightProperty));
        });

        // Another app holding the clipboard open makes Windows' read throw. The note stays as it was and nothing crashes,
        // as the quick note's paste handles it.
        [Fact]
        public void ABusyClipboardPastesNothing() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("as it was"));
            var box = new RichTextBox(new FlowDocument(line));
            Assert.False(MainWindow.PastePlainFrom(box, () => throw new System.Runtime.InteropServices.COMException("busy", unchecked((int)0x800401D0))));
            Assert.Equal("as it was", new TextRange(line.ContentStart, line.ContentEnd).Text);
            Assert.True(MainWindow.PastePlainFrom(box, () => "and more"));
        });

        [Fact]
        public void ItReplacesTheSelection() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("keep this, drop that"));
            var box = new RichTextBox(new FlowDocument(line));
            var start = line.ContentStart.GetPositionAtOffset("keep this, ".Length + 1)!;
            box.Selection.Select(start, line.ContentEnd);

            MainWindow.PastePlainInto(box, "and this");

            Assert.Equal("keep this, and this", new TextRange(line.ContentStart, line.ContentEnd).Text);
        });
    }
}
