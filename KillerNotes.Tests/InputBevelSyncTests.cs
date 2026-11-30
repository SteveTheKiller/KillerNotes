using System.Windows;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class InputBevelSyncTests
    {
        [Theory]
        [InlineData((int)Theme.Dark, 0)]
        [InlineData((int)Theme.SE98, 1)]
        public void TextFieldsHaveTheirOwnThemeBevel(int themeId, double edge) => Sta.RunApplication(() =>
        {
            var theme = ThemeHarness.Create((Theme)themeId, Accent.Blue);
            Assert.Equal(new Thickness(edge, edge, 0, 0), theme["InputBevelLightThickness"]);
            Assert.Equal(new Thickness(0, 0, edge, edge), theme["InputBevelDarkThickness"]);
            Assert.Equal(new Thickness(edge, edge, 0, 0), theme["InputBevel2LightThickness"]);
            Assert.Equal(new Thickness(0, 0, edge, edge), theme["InputBevel2DarkThickness"]);
        });
    }
}
