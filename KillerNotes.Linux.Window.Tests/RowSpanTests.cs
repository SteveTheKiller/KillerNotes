using System.Threading.Tasks;
using Avalonia;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A table cell that spans rows keeps its column in the rows below, as on Windows: the next row's cells
    /// start after it, and its ground runs down every row it spans.</summary>
    public sealed class RowSpanTests
    {
        [Fact]
        public Task ACellThatSpansRowsKeepsItsColumnBelow() => RealWindow.Run(real =>
        {
            real.WriteNote("table");
            static NoteNode Cell(string text, string ground) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text))).With("Background", ground);
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("A", "#FF3366CC").With("RowSpan", "2"), Cell("B", "#FF22AA44")),
                NoteNode.Create(NodeKind.TableRow, Cell("C", "#FFCC2222"))));
            real.Editor.Open(NoteNode.Create(NodeKind.Section, table, NoteNode.Paragraph(NoteNode.Run("after"))));
            real.Settle();
            real.Shoot("row-span");

            var blue = Bounds(real, 0x33, 0x66, 0xCC);
            var red = Bounds(real, 0xCC, 0x22, 0x22);
            // C is in the second column, beside A, not under it.
            Assert.True(red.X >= blue.Right - 1, $"C starts at {red.X}, inside A, which ends at {blue.Right}");
            // A reaches down past the first row, to the bottom of C's.
            Assert.True(blue.Bottom >= red.Bottom - 1, $"A ends at {blue.Bottom}, above the bottom of C at {red.Bottom}");
        });

        [Fact]
        public Task ARowPushedPastTheFirstOneGetsAColumnOfItsOwn() => RealWindow.Run(real =>
        {
            real.WriteNote("table");
            static NoteNode Cell(string text, string ground) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text))).With("Background", ground);
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("A", "#FF3366CC").With("RowSpan", "2"), Cell("B", "#FF22AA44")),
                NoteNode.Create(NodeKind.TableRow, Cell("C", "#FFCC2222"), Cell("D", "#FFCC9900"))));
            real.Editor.Open(NoteNode.Create(NodeKind.Section, table, NoteNode.Paragraph(NoteNode.Run("after"))));
            real.Settle();
            var (red, gold) = (Bounds(real, 0xCC, 0x22, 0x22), Bounds(real, 0xCC, 0x99, 0x00));
            // Three columns: D stands beside C, as wide as a column, and inside the page.
            Assert.True(gold.X >= red.Right - 1 && gold.Width > 100, $"D is at {gold.X}, {gold.Width} wide, beside C ending at {red.Right}");
        });

        // The box around every pixel of one color in the editor.
        private static PixelRect Bounds(RealWindow real, int r, int g, int b)
        {
            var at = real.Editor.TranslatePoint(new Point(), real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            int left = (int)(at.X * scale), top = (int)(at.Y * scale), wide = (int)(real.Editor.Bounds.Width * scale), tall = (int)(real.Editor.Bounds.Height * scale);
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            unsafe
            {
                for (int y = top; y < top + tall; y++)
                    for (int x = left; x < left + wide; x++)
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int red, int blue) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                        if (System.Math.Abs(red - r) > 2 || System.Math.Abs(p[1] - g) > 2 || System.Math.Abs(blue - b) > 2) continue;
                        (x0, y0, x1, y1) = (System.Math.Min(x0, x), System.Math.Min(y0, y), System.Math.Max(x1, x), System.Math.Max(y1, y));
                    }
            }
            Assert.True(x1 >= 0, $"no pixel of {r:X2}{g:X2}{b:X2}");
            return new PixelRect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }
    }
}
