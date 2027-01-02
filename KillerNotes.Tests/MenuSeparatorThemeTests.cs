using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Xml.Linq;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    public sealed class MenuSeparatorThemeTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
        private static readonly XNamespace W = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        [Fact]
        public void AllThemesHaveOpaqueMenuDividersAndDeliriumKeepsMatchingSketchGray() => Sta.RunApplication(() =>
        {
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                foreach (Accent accent in Enum.GetValues(typeof(Accent)))
                {
                    var palette = ThemeHarness.Create(theme, accent);
                    var divider = Assert.IsType<SolidColorBrush>(palette["MenuSeparatorBrush"]);
                    if (theme == Theme.Mourning)
                    {
                        // Its dividers are a thin wash of the accent color. The menu under them is solid, so nothing shows
                        // through, and the wash still has to be seen on it.
                        var menu = Assert.IsType<SolidColorBrush>(palette["MenuBackgroundBrush"]);
                        Assert.Equal((byte)255, menu.Color.A);
                        double seen = divider.Color.A / 255d * (Math.Abs(divider.Color.R - menu.Color.R)
                            + Math.Abs(divider.Color.G - menu.Color.G) + Math.Abs(divider.Color.B - menu.Color.B));
                        Assert.True(seen >= 60, $"{theme} {accent}: the divider is {seen:0} away from the menu.");
                    }
                    else Assert.Equal((byte)255, divider.Color.A);
                    Assert.Equal(1d, divider.Opacity);
                    var sketch = Assert.IsType<SolidColorBrush>(palette["SketchMenuSeparatorBrush"]);
                    // Delirium's teal and purple were Malaise and Ectoplasm, which had the card's edge there too.
                    if (theme == Theme.Delirium && accent is Accent.Teal or Accent.Purple)
                        Assert.Equal(((SolidColorBrush)palette["CardBorderBrush"]).Color, sketch.Color);
                    else if (theme == Theme.Delirium)
                        Assert.Equal(Color.FromRgb(0x66, 0x66, 0x66), sketch.Color);
                    else
                        Assert.Same(palette["CardBorderBrush"], palette["SketchMenuSeparatorBrush"]);
                }
        });

        [Fact]
        public void OnlyKeyedMenuSeparatorsUseTheMenuSeparatorBrush()
        {
            var styles = XDocument.Load(Path.Combine(FindRepoRoot(), "Controls", "Controls.xaml"))
                .Descendants(W + "Style").Where(style => (string?)style.Attribute("TargetType") == "Separator").ToList();
            var menu = styles.Single(style => (string?)style.Attribute(X + "Key") == "{x:Static MenuItem.SeparatorStyleKey}");
            var generic = styles.Single(style => style.Attribute(X + "Key") == null);
            Assert.Equal("{DynamicResource MenuSeparatorBrush}", Background(menu));
            Assert.Equal("{DynamicResource MenuBorderBrush}", Background(generic));
        }

        private static string? Background(XElement style) =>
            (string?)style.Elements(W + "Setter").Single(setter => (string?)setter.Attribute("Property") == "Background").Attribute("Value");

        private static string FindRepoRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj")))
                directory = directory.Parent;
            return directory?.FullName ?? throw new DirectoryNotFoundException("KillerNotes repository root not found.");
        }
    }
}
