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
                Check(phone.App.Side, 48);
                phone.App.ClosePanel(atOnce: true);
                phone.App.Show(new AboutPage(phone.App));
                phone.Settle();
                phone.Picture($"brand-{theme}-about");
                Check(phone.App.Front!, 64);
            }, width, 800);
        }

        // Drawn alone on nothing, so every pixel that is not clear is the icon or a letter.
        private static void Check(Visual within, double tall)
        {
            var name = within.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines is { Count: 2 });
            var brand = (StackPanel)name.Parent!;
            var icon = brand.Children.OfType<Image>().Single();
            Assert.Equal(tall, icon.Bounds.Height);
            var size = new PixelSize((int)(brand.Bounds.Width * Scale), (int)(brand.Bounds.Height * Scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
            bitmap.Render(brand);
            var bytes = new byte[size.Width * size.Height * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { pin.Free(); }

            int edge = (int)((icon.Bounds.Right + name.Bounds.Left) / 2 * Scale);
            var (iconTop, iconBottom) = Rows(0, edge);
            var (nameTop, nameBottom) = Rows(edge, size.Width);
            double letter = name.Inlines![0].FontSize;
            // The K alone. A right-to-left screen mirrors the row and not the name in it, so there the K is at the far end.
            int wide = (int)(letter * 0.45 * Scale), left = (int)(brand.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? name.Bounds.Right * Scale - wide : name.Bounds.Left * Scale);
            var (killTop, baseline) = Rows(left, left + wide);
            string measured = $"icon {iconTop:0.##} to {iconBottom:0.##}, K {killTop:0.##} to {baseline:0.##}, name {nameTop:0.##} to {nameBottom:0.##} of {brand.Bounds.Height:0.##}";
            // The icon's shape without its shadow, which the eye doesn't count.
            var (shapeTop, shapeBottom) = Rows(0, edge, 159);
            Assert.True(Math.Abs((shapeTop + shapeBottom) - (killTop + baseline)) / 2 <= 0.5, $"the middles differ: shape {shapeTop:0.##} to {shapeBottom:0.##}, {measured}");
            Assert.True(iconBottom - baseline >= letter * 0.5, "the icon does not hang below the name: " + measured);
            Assert.True(iconBottom - iconTop >= nameBottom - nameTop, "the icon is smaller than the name: " + measured);
            // A letter that is drawn to the very edge was cut off there.
            Assert.True(nameTop > 0 && nameBottom < brand.Bounds.Height - 0.25, "the name is cut off: " + measured);

            (double Top, double Bottom) Rows(int from, int to, byte clear = 60)
            {
                var drawn = Enumerable.Range(0, size.Height).Where(y => Enumerable.Range(from, to - from).Any(x => bytes[(y * size.Width + x) * 4 + 3] > clear)).ToList();
                return (drawn[0] / Scale, (drawn[^1] + 1) / Scale);
            }
        }
    }
}
