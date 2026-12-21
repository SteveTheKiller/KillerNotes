using System.Threading.Tasks;
using Avalonia;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A paragraph is a box, as on Windows: a ground somebody picked fills it across the page, its edges are
    /// drawn, and its padding keeps the text in.</summary>
    public sealed class ParagraphBoxTests
    {
        [Fact]
        public Task AParagraphDrawsItsGroundEdgesAndPadding() => RealWindow.Run(real =>
        {
            real.WriteNote("boxed");
            var boxed = NoteNode.Paragraph(NoteNode.Run("Boxed")).With("Background", "#FF3366CC").With("BorderBrush", "#FFCC2222")
                .With("BorderThickness", "4,4,4,4").With("Padding", "20,20,20,20");
            real.Editor.Open(NoteNode.Create(NodeKind.Section, boxed));
            real.Settle();
            real.Shoot("paragraph-box");

            var at = real.Editor.TranslatePoint(new Point(), real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            int left = (int)(at.X * scale), top = (int)(at.Y * scale), wide = (int)(real.Editor.Bounds.Width * scale), tall = (int)(real.Editor.Bounds.Height * scale);
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            (int blue, int redColumns) = (0, 0);
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            unsafe
            {
                bool Is(int x, int y, int r, int g, int b)
                {
                    byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                    (int red, int blueByte) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                    return System.Math.Abs(red - r) <= 2 && System.Math.Abs(p[1] - g) <= 2 && System.Math.Abs(blueByte - b) <= 2;
                }
                for (int y = top; y < top + tall; y++)
                {
                    int across = 0;
                    for (int x = left; x < left + wide; x++) if (Is(x, y, 0x33, 0x66, 0xCC)) across++;
                    if (across > wide / 2) blue++;
                }
                for (int x = left; x < left + wide; x++)
                {
                    int down = 0;
                    for (int y = top; y < top + tall; y++) if (Is(x, y, 0xCC, 0x22, 0x22)) down++;
                    if (down > blue) redColumns++;
                }
            }
            // The padding alone is 40 pixels of ground above and below the line, so the box is taller than that.
            Assert.InRange(blue, (int)(40 * scale), tall / 2);
            // The left and right edges are 4 pixels each, as tall as the box.
            Assert.InRange(redColumns, (int)(6 * scale), (int)(10 * scale));
        });

        [Fact]
        public Task AParagraphThatReadsLeftwardByItsLettersHasItsEdgesTheOtherWay() => RealWindow.Run(real =>
        {
            real.WriteNote("boxed");
            // No FlowDirection: the Hebrew letters alone turn it, so its start edge is on the right.
            var boxed = NoteNode.Paragraph(NoteNode.Run("שלום עולם")).With("BorderBrush", "#FFCC2222").With("BorderThickness", "6,0,0,0");
            real.Editor.Open(NoteNode.Create(NodeKind.Section, boxed));
            real.Settle();
            var at = real.Editor.TranslatePoint(new Point(), real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            int left = (int)(at.X * scale), top = (int)(at.Y * scale), wide = (int)(real.Editor.Bounds.Width * scale), tall = (int)(real.Editor.Bounds.Height * scale);
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            int edge = -1;
            unsafe
            {
                for (int x = left; x < left + wide && edge < 0; x++)
                    for (int y = top; y < top + tall; y++)
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int red, int blue) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                        if (System.Math.Abs(red - 0xCC) <= 2 && System.Math.Abs(p[1] - 0x22) <= 2 && System.Math.Abs(blue - 0x22) <= 2) { edge = x; break; }
                    }
            }
            Assert.True(edge > left + wide / 2, $"the edge is at {edge}, on the left half of {left}..{left + wide}");
        });
    }
}
