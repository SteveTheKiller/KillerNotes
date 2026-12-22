using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Spell check in the main window, with a dictionary of three words.</summary>
    public sealed class SpellCheckTests : IDisposable
    {
        private const RawInputModifiers ControlShift = RawInputModifiers.Control | RawInputModifiers.Shift;
        private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-spell-" + Guid.NewGuid().ToString("N"))).FullName;

        public SpellCheckTests()
        {
            Environment.SetEnvironmentVariable("DICPATH", _folder);
            Environment.SetEnvironmentVariable("LC_ALL", "en_US.UTF-8");
            // Only the folder above, whatever the machine has installed.
            Environment.SetEnvironmentVariable("XDG_DATA_DIRS", _folder);
        }

        public void Dispose()
        {
            foreach (string name in new[] { "DICPATH", "LC_ALL", "XDG_DATA_DIRS" }) Environment.SetEnvironmentVariable(name, null);
            Directory.Delete(_folder, true);
        }

        private void Install()
        {
            File.WriteAllText(Path.Combine(_folder, "en_US.aff"), "SET UTF-8\n");
            File.WriteAllText(Path.Combine(_folder, "en_US.dic"), "3\nsee\nthe\ncat\n");
        }

        /// <summary>How much of the spelling line's red is under a part of the open note's first line.</summary>
        private static unsafe int Red(RealWindow real, int from, int to)
        {
            using var frame = real.Picture().Lock();
            bool swapped = frame.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            Point At(Point p) => real.Surface.TranslatePoint(p, real.Window)!.Value;
            var area = new Rect(At(real.Surface.CaretRect(new(0, from)).TopLeft), At(real.Surface.CaretRect(new(0, to)).BottomRight));
            int count = 0;
            for (int y = (int)area.Y; y < (int)area.Bottom + 2; y++)
                for (int x = (int)area.X; x < (int)area.Right; x++)
                {
                    uint p = *(uint*)(frame.Address + y * frame.RowBytes + x * 4);
                    int r = (int)(swapped ? p & 0xFF : p >> 16 & 0xFF), g = (int)(p >> 8 & 0xFF), b = (int)(swapped ? p >> 16 & 0xFF : p & 0xFF);
                    if (r > 120 && r - g > 80 && Math.Abs(g - b) < 40) count++;
                }
            return count;
        }

        [Fact]
        public Task CtrlShiftPMarksTheMisspelledWordsOfTheNoteAndOfNoOther() => RealWindow.Run(async real =>
        {
            Install();
            real.WriteNote("see teh cat ");
            long first = real.NoteId;
            Assert.Equal(0, Red(real, 0, 11));
            real.Press(Key.P, ControlShift);
            await real.Until(() => Red(real, 4, 7) > 5, "the line under the word");
            Assert.Equal(0, Red(real, 0, 3));
            Assert.Equal(0, Red(real, 8, 11));
            real.Shoot("spelling");

            real.WriteNote("see teh cat ");
            Assert.Equal(0, Red(real, 0, 11));
            real.Press(Key.Tab, ControlShift);   // back to the first
            await real.Until(() => real.NoteId == first, "the first note");
            await real.Until(() => Red(real, 4, 7) > 5, "the line under the word, again");
            real.Surface.Focus();
            real.Press(Key.P, ControlShift);
            Assert.Equal(0, Red(real, 0, 11));
        });

        [Fact]
        public Task WithoutADictionaryItStaysOffAndSaysWhatToInstall() => RealWindow.Run(real =>
        {
            real.WriteNote("see teh cat ");
            real.Press(Key.P, ControlShift);
            Assert.Contains("hunspell-en", real.Status);
            Assert.Equal(0, Red(real, 0, 11));
        });

        // One that names an encoding nobody knows is left out like one that can't be read, and looked at again next time.
        [Fact]
        public Task ADictionaryThatCannotBeUsedIsTriedAgainOnceItIsMended() => RealWindow.Run(async real =>
        {
            Install();
            File.WriteAllText(Path.Combine(_folder, "en_US.aff"), "SET no-such-encoding\n");
            real.WriteNote("see teh cat ");
            real.Press(Key.P, ControlShift);
            await Task.Delay(500);
            real.Settle();
            Assert.Equal(0, Red(real, 0, 11));
            real.Press(Key.P, ControlShift);
            Install();
            real.Press(Key.P, ControlShift);
            await real.Until(() => Red(real, 4, 7) > 5, "the line under the word");
        });

        [Fact]
        public Task TheNotesCardHasTheSwitch() => RealWindow.Run(async real =>
        {
            Install();
            real.WriteNote("see teh cat ");
            real.Click(real.Surface, real.Surface.CaretRect(new(0, 9)).Center, MouseButton.Right);
            await real.Choose("Spelling");
            await real.Until(() => Red(real, 4, 7) > 5, "the line under the word");
        });
    }
}
