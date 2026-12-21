using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note opens where it was left, its caret and its scroll, as on Windows (Notes.Document.cs).</summary>
    public sealed class SavedPlaceTests
    {
        private static void Open(RealWindow real, long id) =>
            typeof(MainWindow).GetMethod("OpenNote", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [id]);

        [Fact]
        public Task ANoteOpensWhereItWasLeft() => RealWindow.Run(async real =>
        {
            real.WriteNote(string.Join("\n", Enumerable.Range(1, 200).Select(i => "line " + i)));
            real.Press(Key.S, RawInputModifiers.Control);
            long id = real.NoteId;
            real.Press(Key.Home, RawInputModifiers.Control);
            for (int i = 0; i < 120; i++) real.Press(Key.Down);
            real.Settle();
            var caret = real.Editor.Engine.Caret;
            double scroll = real.Editor.Offset.Y;
            Assert.True(scroll > 0, "the long note should have scrolled");

            real.WriteNote("elsewhere");
            Open(real, id);
            await real.Until(() => real.NoteId == id && real.Editor.Offset.Y > 0, "the note's place");

            Assert.Equal(caret, real.Editor.Engine.Caret);
            Assert.Equal(scroll, real.Editor.Offset.Y, 1);
        });
    }
}
