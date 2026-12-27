using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless;
using Avalonia.VisualTree;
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

        // As on Windows (Controls/CursorTooltipPlacement.cs): a tooltip opens 4 px below what the arrow draws, so a
        // large cursor doesn't cover it.
        [Fact]
        public Task ATooltipOpensBelowTheArrow() => RealWindow.Run(real =>
        {
            string root = Path.Combine(Path.GetTempPath(), "kn-tip-" + Guid.NewGuid().ToString("N"));
            string? path = Environment.GetEnvironmentVariable("XCURSOR_PATH"), theme = Environment.GetEnvironmentVariable("XCURSOR_THEME");
            var button = new Avalonia.Controls.Button { Content = "x", Width = 40, Height = 40 };
            try
            {
                Environment.SetEnvironmentVariable("XCURSOR_PATH", root);
                Environment.SetEnvironmentVariable("XCURSOR_THEME", "Big");
                Directory.CreateDirectory(Path.Combine(root, "Big", "cursors"));
                var file = new List<byte>();
                void Word(uint value) => file.AddRange(BitConverter.GetBytes(value));
                Word(0x72756358); Word(16); Word(0x10000); Word(1);
                Word(0xfffd0002); Word(24); Word(28);
                Word(36); Word(0xfffd0002); Word(24); Word(1); Word(48); Word(48); Word(0); Word(0); Word(0);
                for (int i = 0; i < 48 * 48; i++) Word(i / 48 < 40 ? 0xFF000000 : 0);   // draws rows 0 to 39
                File.WriteAllBytes(Path.Combine(root, "Big", "cursors", "default"), [.. file]);
                Avalonia.Controls.ToolTip.SetTip(button, "tip");
                real.Window.SetRenderScaling(2);
                ((Avalonia.Controls.Panel)real.Window.GetVisualDescendants().OfType<Avalonia.Controls.Panel>().First()).Children.Add(button);
                real.Settle();
                var pointer = Avalonia.VisualExtensions.TranslatePoint(button, new Avalonia.Point(10, 10), real.Window)!.Value;
                real.Window.MouseMove(pointer);
                Avalonia.Controls.ToolTip.SetIsOpen(button, true);
                real.Settle();
                var tip = RealWindow.Shown<Avalonia.Controls.ToolTip>().Single();
                double top = Avalonia.VisualExtensions.PointToScreen(tip, new Avalonia.Point()).Y, at = Avalonia.VisualExtensions.PointToScreen(real.Window, pointer).Y;
                // The arrow's 40 rows are the screen's own pixels, and 4 units, 8 pixels at 200%, come after them.
                Assert.Equal(48, top - at, 1.0);
            }
            finally
            {
                Avalonia.Controls.ToolTip.SetIsOpen(button, false);
                (button.Parent as Avalonia.Controls.Panel)?.Children.Remove(button);
                real.Window.SetRenderScaling(1);
                real.Settle();
                Environment.SetEnvironmentVariable("XCURSOR_PATH", path);
                Environment.SetEnvironmentVariable("XCURSOR_THEME", theme);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        });
    }
}
