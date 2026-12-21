using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The demo notepad starts from either spelling Windows takes (App.xaml.cs): --demo or /demo.</summary>
    public sealed class DemoSwitchTests
    {
        [Theory]
        [InlineData("--demo")]
        [InlineData("/demo")]
        [InlineData("/DEMO")]
        public void EitherSpellingStartsTheDemo(string word) => Assert.True(App.IsDemo(["x", word]));

        [Fact]
        public void OtherWordsDoNot() => Assert.False(App.IsDemo(["demo", "-demo", "/demo.txt"]));
    }
}
