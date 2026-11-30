using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerFamily.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class CardFlyoutWidthTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALongFlyoutCaptionSizesItsParentBeforeOpening(bool displayedCaption) => Sta.Run(() =>
        {
            const string caption = "Eingabeaufforderung";
            var visible = Card(Tile(caption));
            var child = displayedCaption ? Tile("Action") with { Shown = caption } : Tile(caption);
            var nested = Card(Tile("More") with { FlyoutTiles = new[] { new[] { Tile("Copy") }, new[] { child } } });

            Assert.True(visible.MaxWidth > 320);
            Assert.Equal(visible.MaxWidth, nested.MaxWidth);
            Assert.Equal(visible.MinWidth, nested.MinWidth);
        });

        [Fact]
        public void ShortFlyoutCaptionsKeepTheFamilyWidth() => Sta.Run(() =>
            Assert.Equal(320, Card(Tile("More") with { FlyoutTiles = new[] { new[] { Tile("Copy") } } }).MaxWidth));

        [Theory]
        [InlineData((int)Theme.Dark)]
        [InlineData((int)Theme.SE98)]
        public void BuildingTheFlyoutPreservesTheRenderedTileWidth(int themeId) => Sta.RunApplication(() =>
        {
            var resources = Application.Current.Resources.MergedDictionaries;
            var saved = resources.ToList();
            resources.Clear();
            try
            {
                var theme = ThemeHarness.Create((Theme)themeId, Accent.Blue);
                resources.Add(theme);
                resources.Add(new ResourceDictionary { Source = new Uri("/KillerNotes;component/Controls/Controls.xaml", UriKind.Relative) });
                var card = CardBuilder.Menu(276);
                card.FontFamily = (FontFamily)theme["UiFont"];
                var children = new[] { Tile("Eingabeaufforderung"), Tile("Copy"), Tile("Paste") };
                var parent = CardBuilder.TileGroups(card, "Actions", new[] { new[] {
                    Tile("More") with { FlyoutTiles = new[] { children } }, Tile("Copy"), Tile("Paste") } });
                double width = card.MaxWidth;
                var flyout = CardBuilder.TileGroups(card, "More", new[] { children });
                Assert.Equal(width, card.MaxWidth);

                var host = new StackPanel { Width = width - 44, Background = (Brush)theme["MenuBackgroundBrush"] };
                host.Resources["CardCaptionWidth"] = card.Resources["CardCaptionWidth"];
                TextElement.SetFontFamily(host, card.FontFamily);
                TextElement.SetForeground(host, (Brush)theme["TextBrush"]);
                host.Children.Add(parent);
                host.Children.Add(flyout);
                host.Children.Add(new TextBox { Text = "Text field", Style = (Style)Application.Current.FindResource("DarkTextBox"), Margin = new Thickness(8) });
                host.Measure(new Size(host.Width, double.PositiveInfinity));
                host.Arrange(new Rect(host.DesiredSize));
                host.UpdateLayout();
                var parentGrid = Assert.IsAssignableFrom<Grid>(parent.Child);
                var flyoutGrid = Assert.IsAssignableFrom<Grid>(flyout.Child);
                Assert.Equal(parentGrid.ColumnDefinitions[0].ActualWidth, flyoutGrid.ColumnDefinitions[0].ActualWidth, 3);

                var image = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth), (int)Math.Ceiling(host.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                image.Render(host);
                string? folder = Environment.GetEnvironmentVariable("KN_UI_PNG_DIR");
                if (folder != null)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(Path.Combine(folder, $"flyout-{(Theme)themeId}.png"));
                    encoder.Save(file);
                }
            }
            finally
            {
                resources.Clear();
                foreach (var dictionary in saved) resources.Add(dictionary);
            }
        });

        private static CardTile Tile(string caption) => new("\uE8C8", caption, null, () => { });

        private static ContextMenu Card(CardTile tile)
        {
            var card = CardBuilder.Menu(276);
            card.FontFamily = new FontFamily("Segoe UI");
            _ = CardBuilder.TileGroups(card, "Actions", new[] { new[] { tile, Tile("Copy"), Tile("Paste") } });
            return card;
        }
    }
}
