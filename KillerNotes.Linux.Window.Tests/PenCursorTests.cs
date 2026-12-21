using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using KillerFamily.Compat;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The sketch pad's Pen tool shows the desktop's pencil, as Windows shows its pen, and a crosshair where
    /// the cursor theme has none.</summary>
    public sealed class PenCursorTests
    {
        [Fact]
        public Task ThePenIsTheThemesPencil() => RealWindow.Run(_ =>
        {
            string root = Path.Combine(Path.GetTempPath(), "kn-pen-" + Guid.NewGuid().ToString("N"));
            string? path = Environment.GetEnvironmentVariable("XCURSOR_PATH"), theme = Environment.GetEnvironmentVariable("XCURSOR_THEME");
            try
            {
                Environment.SetEnvironmentVariable("XCURSOR_PATH", root);
                Environment.SetEnvironmentVariable("XCURSOR_THEME", "Empty");
                Assert.Same(Cursors.Cross, Cursors.Pen);   // a theme with no pencil

                Directory.CreateDirectory(Path.Combine(root, "Mine", "cursors"));
                var file = new List<byte>();
                void Word(uint value) => file.AddRange(BitConverter.GetBytes(value));
                Word(0x72756358); Word(16); Word(0x10000); Word(1);
                Word(0xfffd0002); Word(24); Word(28);
                Word(36); Word(0xfffd0002); Word(24); Word(1); Word(24); Word(24); Word(1); Word(22); Word(0);
                for (int i = 0; i < 24 * 24; i++) Word(0xFF000000);
                File.WriteAllBytes(Path.Combine(root, "Mine", "cursors", "pencil"), [.. file]);
                Environment.SetEnvironmentVariable("XCURSOR_THEME", "Mine");

                Assert.NotSame(Cursors.Cross, Cursors.Pen);
                Assert.Same(Cursors.Pen, Cursors.Pen);   // made once
            }
            finally
            {
                Environment.SetEnvironmentVariable("XCURSOR_PATH", path);
                Environment.SetEnvironmentVariable("XCURSOR_THEME", theme);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        });
    }
}
