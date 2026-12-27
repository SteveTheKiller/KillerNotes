using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;
using Cursors = KillerFamily.Compat.Cursors;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>With Ctrl held, a link shows the hand that says a click opens it, as on Windows, a web link as well as a
    /// link to a note.</summary>
    public sealed class LinkHandTests
    {
        private static bool HasLink(NoteNode node) => node.Kind == NodeKind.Hyperlink || node.Children.Any(HasLink);

        /// <summary>Ctrl goes down first and stays down, as a hand on the keyboard holds it, and then the pointer moves.</summary>
        private static void HoldCtrlOver(RealWindow real, int offset)
        {
            real.Press(Key.Space);   // whatever came before, no key is held now
            var caret = real.Surface.CaretRect(new NotePosition(0, offset));
            var over = real.Surface.TranslatePoint(new Point(caret.X + 1, caret.Center.Y), real.Window)!.Value;
            real.Window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            real.Window.MouseMove(over, RawInputModifiers.Control);
            real.Settle();
        }

        [Fact]
        public Task CtrlOverALinkToANoteShowsTheHand() => RealWindow.Run(async real =>
        {
            real.WriteNote("see [[Shopping]]");
            await real.Until(() => NoteText.Of(real.Editor.Engine.Note).StartsWith("see [[Shopping]]"), "the note");
            HoldCtrlOver(real, 8);
            Assert.Same(Cursors.Hand, real.Surface.Cursor);
        });

        [Fact]
        public Task CtrlOverAWebLinkShowsTheHand() => RealWindow.Run(async real =>
        {
            real.WriteNote("see https://example.com");
            real.Press(Key.Space);   // a typed address becomes a link at the space after it
            await real.Until(() => HasLink(real.Editor.Engine.Note), "the link");
            HoldCtrlOver(real, 10);
            Assert.Same(Cursors.Hand, real.Surface.Cursor);
        });

        private static Point Over(RealWindow real, int offset)
        {
            var caret = real.Surface.CaretRect(new NotePosition(0, offset));
            return real.Surface.TranslatePoint(new Point(caret.X + 1, caret.Center.Y), real.Window)!.Value;
        }

        /// <summary>Ctrl can be let go while the keyboard is somewhere else, and then the note never hears of it.</summary>
        [Fact]
        public Task TheHandGoesWhenCtrlWasLetGoElsewhere() => RealWindow.Run(async real =>
        {
            real.WriteNote("see [[Shopping]]");
            await real.Until(() => NoteText.Of(real.Editor.Engine.Note).StartsWith("see [[Shopping]]"), "the note");
            HoldCtrlOver(real, 8);
            real.Window.MouseMove(Over(real, 9), RawInputModifiers.None);
            real.Settle();
            Assert.NotSame(Cursors.Hand, real.Surface.Cursor);
        });

        [Fact]
        public Task ACheckboxShowsTheHandAgainAfterCtrl() => RealWindow.Run(async real =>
        {
            real.WriteNote("☐ milk");
            await real.Until(() => NoteText.Of(real.Editor.Engine.Note).StartsWith("☐ milk"), "the note");
            real.Press(Key.Space);
            var box = Over(real, 0);
            real.Window.MouseMove(box, RawInputModifiers.None);
            real.Settle();
            Assert.Same(Cursors.Hand, real.Surface.Cursor);
            real.Window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            real.Window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            real.Window.MouseMove(box + new Point(1, 0), RawInputModifiers.None);
            real.Settle();
            Assert.Same(Cursors.Hand, real.Surface.Cursor);
        });
    }
}
