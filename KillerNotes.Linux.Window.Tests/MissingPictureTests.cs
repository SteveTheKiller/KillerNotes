using System.Reflection;
using Avalonia;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Screens;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A gray picture stands for one that has not arrived from another device yet.</summary>
    public sealed class MissingPictureTests
    {
        [Fact]
        public Task ADoubleClickOnAGrayPictureOpensNoPadAndOnARealOneItDoes() => RealWindow.Run(async real =>
        {
            byte[] gray = new MissingPicture(new('a', 64), "png", 300, 200).Draw();
            using var drawn = SketchShapes.Flatten([new SketchObject { Kind = SketchKind.Rect, Color = "#FF50AEE8", Fill = "#FF50AEE8", Width = 2, Pts = [0, 0, 300, 200] }], new PixelSize(300, 200));
            foreach (var (file, opens) in new[] { (gray, false), (SketchShapes.Png(drawn), true) })
            {
                real.WriteNote("a");
                real.Editor.Engine.InsertInline(NoteNode.Image(new NotePicture(file, "png")));
                await Task.Delay(600);   // or a click belongs to the ones before
                var (from, to) = (real.Surface.CaretRect(new(0, 1)), real.Surface.CaretRect(new(0, 2)));
                var middle = new Point((from.X + to.X) / 2, from.Center.Y);
                real.Click(real.Surface, middle);
                real.Click(real.Surface, middle);
                var pad = typeof(MainWindow).GetField("_sketchPad", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidOperationException("The window has no pad.");
                Assert.Equal(opens, pad.GetValue(real.Window) != null);
                Assert.Equal(!opens, real.Status.StartsWith("This picture hasn't arrived", StringComparison.Ordinal));
                (pad.GetValue(real.Window) as Avalonia.Controls.Window)?.Close();
            }
        });
    }
}
