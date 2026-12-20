using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Keys that must never cost anyone the text, pictures or sketches of a note.</summary>
    public sealed class KeepTextTests
    {
        private const RawInputModifiers Control = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

        private static readonly byte[] Dot = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static string Text(RealWindow real) => NoteText.Of(real.Editor.Engine.Note).Replace("\r\n", "\n").TrimEnd('\n');

        private static string[] Margins(RealWindow real) =>
            [.. real.Editor.Engine.Blocks.Select(b => (b.Node["Margin"] ?? "0").Split(',')[0])];

        private static void Save(RealWindow real)
        {
            real.Press(Key.S, Control);
            Assert.Equal("Saved", real.Status);
        }

        /// <summary>A clipboard that another program holds on to.</summary>
        public class Busy : DispatchProxy
        {
            protected override object? Invoke(MethodInfo? method, object?[]? args) => throw new InvalidOperationException("The clipboard is busy");
        }

        private static IDisposable ClipboardIsBusy()
        {
            // Avalonia keeps these to itself.
            const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var scope = (IDisposable)typeof(AvaloniaLocator).GetMethod("EnterScope", any)!.Invoke(null, null)!;
            object services = typeof(AvaloniaLocator).GetProperty("CurrentMutable", any)!.GetValue(null)!;
            object binding = services.GetType().GetMethod("Bind", any)!.MakeGenericMethod(typeof(IClipboard)).Invoke(services, null)!;
            binding.GetType().GetMethod("ToConstant", any)!.MakeGenericMethod(typeof(IClipboard)).Invoke(binding, [DispatchProxy.Create<IClipboard, Busy>()]);
            return scope;
        }

        [Fact]
        public Task CutKeepsTheTextWhenTheClipboardCannotTakeIt() => RealWindow.Run(async real =>
        {
            real.WriteNote("the only copy");
            real.Press(Key.A, Control);
            using (ClipboardIsBusy())
            {
                real.Press(Key.X, Control);
                await real.Until(() => real.Status == "Clipboard is busy - try again", "the message");
            }
            Assert.Equal("the only copy", Text(real));

            real.Press(Key.X, Control);
            await real.Until(() => Text(real).Length == 0, "the cut");
            real.Press(Key.V, Control);
            await real.Until(() => Text(real) == "the only copy", "the paste");
        });

        [Fact]
        public Task TabMovesTheSelectedLinesInAndOutAndKeepsThem() => RealWindow.Run(real =>
        {
            real.WriteNote("alpha");
            real.Press(Key.Enter);
            real.Type("beta");
            real.Press(Key.Enter);
            real.Type("gamma");
            real.Editor.Engine.Select(new(0, 2), new(1, 2));

            real.Press(Key.Tab);
            Assert.Equal(("alpha\nbeta\ngamma", "20 20 0"), (Text(real), string.Join(' ', Margins(real))));
            real.Press(Key.Tab);
            Assert.Equal("40 40 0", string.Join(' ', Margins(real)));
            real.Press(Key.Tab, Shift);
            real.Press(Key.Tab, Shift);
            real.Press(Key.Tab, Shift);
            Assert.Equal(("alpha\nbeta\ngamma", "0 0 0"), (Text(real), string.Join(' ', Margins(real))));
        });

        [Fact]
        public Task TabMovesTheSelectedLinesOfAMarkdownNoteWithATabInTheirText() => RealWindow.Run(real =>
        {
            real.Press(Key.N, RawInputModifiers.Alt);
            real.Surface.Focus();
            real.Type("alpha");
            real.Press(Key.Enter);
            real.Type("beta");
            real.Press(Key.A, Control);

            real.Press(Key.Tab);
            Assert.Equal("\talpha\n\tbeta", Text(real));
            real.Press(Key.Tab, Shift);
            Assert.Equal("alpha\nbeta", Text(real));
        });

        [Fact]
        public Task APicturePastedIntoAMarkdownNoteDoesNotStopItSaving() => RealWindow.Run(async real =>
        {
            real.WriteNote("rack ");
            real.Editor.Engine.InsertInline(NoteNode.Image(new NotePicture(Dot, "png")));
            real.Press(Key.A, Control);
            real.Press(Key.C, Control);
            real.Press(Key.N, RawInputModifiers.Alt);
            real.Surface.Focus();

            real.Press(Key.V, Control);
            await real.Until(() => Text(real).Contains("rack"), "the paste");

            Save(real);
            Assert.DoesNotContain(real.Editor.Engine.Note.Descendants(), n => n.Kind == NodeKind.Image);
        });

        [Fact]
        public Task ASketchThatIsCutFromOneNoteIsWholeInTheOther() => RealWindow.Run(async real =>
        {
            // With a version of the note from a moment ago, the next saves add none that could still hold the sketch.
            real.WriteNote("a");
            Save(real);
            real.Type("b");
            Save(real);
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "port 14" }]));
            typeof(MainWindow).GetMethod("Remember", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [sketch]);
            real.Editor.Engine.InsertInline(NoteNode.Image(new NotePicture(Dot, "png")).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash)));
            Save(real);
            Assert.NotNull(NoteStore.GetAttachment(sketch.Hash));

            real.Press(Key.A, Control);
            real.Press(Key.X, Control);
            await real.Until(() => Text(real).Length == 0, "the cut");
            Save(real);
            real.WriteNote("");
            real.Press(Key.V, Control);
            await real.Until(() => Text(real).StartsWith("ab"), "the paste");
            Save(real);

            Assert.Equal(sketch.Payload, NoteStore.GetAttachment(sketch.Hash)?.Payload);
        });
    }
}
