using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The app's icon and name side by side, measured by what is drawn instead of the room it takes.</summary>
    public sealed class BrandTests : WithDatabase
    {
        private const double Scale = 4;

        [Theory]
        [InlineData("98SE", "EnUS", 412)]
        [InlineData("98SE", "HeIL", 412)]
        [InlineData("Black", "EnUS", 412)]
        [InlineData("Dark", "EnUS", 360)]
        [InlineData("Light", "HeIL", 412)]
        public async Task TheNameStandsLevelWithTheIcon(string theme, string language, double width)
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture($"brand-{theme}-panel");
                CheckPiece(phone.App.Side, phone.App.Kit.P);
                phone.App.ClosePanel(atOnce: true);
                phone.App.Show(new AboutPage(phone.App));
                phone.Settle();
                phone.Picture($"brand-{theme}-about");
                CheckPiece(phone.App.Front!, phone.App.Kit.P);
            }, width, 800);
        }

        /// <summary>The opening screens have the icon with the name under it in one piece, and the line on a phone on its side. The
        /// button under it is where it was when the two stood apart.</summary>
        [Theory]
        [InlineData("Dark", false)]
        [InlineData("98SE", false)]
        [InlineData("Exposure", false)]
        [InlineData("Exposure", true)]
        public async Task TheOpeningScreensHaveTheNameUnderTheIcon(string theme, bool locked)
        {
            Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme, ["Locale"] = "EnUS" };
            await Phone.Run(Folder, phone =>
            {
                Page page = locked ? new UnlockPage(phone.App) : new WelcomePage(phone.App);
                phone.App.Show(page, canBack: false);
                phone.Settle();
                phone.Picture($"opening-{theme}{(locked ? "-locked" : "")}");
                // Exposure's film is behind them: light at the right edge, which the plain color has nothing of.
                if (theme == "Exposure") Assert.True(phone.ColorsIn(new(330, 300, 30, 200)) > 100);
                var button = phone.Find(locked ? "Unlock" : "Start a new database");
                Assert.Equal(locked ? 454 : 357, button.TranslatePoint(default, page)!.Value.Y, 1.0);
                var piece = Assert.Single(page.GetVisualDescendants().OfType<AppName>(), name => name.IsEffectivelyVisible);
                Assert.Equal(284, piece.Bounds.Width, 0.5);
                Assert.DoesNotContain(page.GetVisualDescendants().OfType<Image>(), image => image.IsEffectivelyVisible && image.Bounds.Height > 90);
                return Task.CompletedTask;
            }, 360, 720);
        }

        /// <summary>The icon and the name in one piece: the border is paper at both ends, the stroke has the theme's color, and nothing of it is cut off.</summary>
        private static void CheckPiece(Visual within, Palette palette)
        {
            var mark = within.GetVisualDescendants().OfType<AppName>().Single();
            Assert.DoesNotContain(within.GetVisualDescendants().OfType<TextBlock>(), t => t.Inlines is { Count: 2 });
            var size = new PixelSize((int)Math.Ceiling(mark.Bounds.Width * Scale), (int)Math.Ceiling(mark.Bounds.Height * Scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
            bitmap.Render(mark);
            var bytes = new byte[size.Width * size.Height * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { pin.Free(); }
            var drawn = Enumerable.Range(0, size.Width * size.Height).Where(i => bytes[i * 4 + 3] == 255).ToList();
            Assert.InRange(drawn.Min(i => i % size.Width), 0, 4);
            Assert.InRange(drawn.Max(i => i % size.Width), size.Width - 6, size.Width - 1);
            // 98SE's is the light end of its blue caption.
            var ink = palette.Theme == "98SE" ? Avalonia.Media.Color.Parse("#1084D0") : palette.Color(palette.HasInk ? "MarkerBrush" : palette.Theme == "TrashPolka" ? "HeadingMarkerBrush" : "AccentLogo");
            bool rgb = bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            var stroke = drawn.Where(i => (bytes[i * 4 + (rgb ? 0 : 2)], bytes[i * 4 + 1], bytes[i * 4 + (rgb ? 2 : 0)]) == (ink.R, ink.G, ink.B)).ToList();
            Assert.True(stroke.Count > size.Width * size.Height / 20, $"the stroke has {stroke.Count} points of {size}");
            // The stroke's middle is the middle of the box, which the icon has as well.
            Assert.Equal(size.Height / 2.0, (stroke.Min(i => i / size.Width) + stroke.Max(i => i / size.Width)) / 2.0, size.Height * .12);
        }
    }
}
