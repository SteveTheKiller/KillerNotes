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
                Check(phone.App.Side);
                phone.App.ClosePanel(atOnce: true);
                phone.App.Show(new AboutPage(phone.App));
                phone.Settle();
                phone.Picture($"brand-{theme}-about");
                Check(phone.App.Front!);
            }, width, 800);
        }

        // Drawn alone on nothing, so every pixel that is not clear is the icon or a letter.
        private static void Check(Visual within)
        {
            var name = within.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines is { Count: 2 });
            var brand = (StackPanel)name.Parent!;
            var icon = brand.Children.OfType<Image>().Single();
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
            string measured = $"icon {iconTop:0.##} to {iconBottom:0.##}, name {nameTop:0.##} to {nameBottom:0.##} of {brand.Bounds.Height:0.##}";
            Assert.True(Math.Abs((iconTop + iconBottom) - (nameTop + nameBottom)) / 2 <= 0.75, "the middles differ: " + measured);
            Assert.True(iconBottom - iconTop >= nameBottom - nameTop, "the icon is smaller than the name: " + measured);
            // A letter that is drawn to the very edge was cut off there.
            Assert.True(nameTop > 0 && nameBottom < brand.Bounds.Height - 0.25, "the name is cut off: " + measured);

            (double Top, double Bottom) Rows(int from, int to)
            {
                var drawn = Enumerable.Range(0, size.Height).Where(y => Enumerable.Range(from, to - from).Any(x => bytes[(y * size.Width + x) * 4 + 3] > 60)).ToList();
                return (drawn[0] / Scale, (drawn[^1] + 1) / Scale);
            }
        }
    }
}
