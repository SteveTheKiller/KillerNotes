using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>A crash log gets pasted into public issues, so it names no file of the user's.</summary>
    public sealed class CrashLogTests
    {
        [Theory]
        [InlineData("open /home/someone/Taxes.xlsx failed", "open <path>.xlsx failed")]
        [InlineData("Access to the path '/home/someone/My Plans.md' is denied.", "Access to the path '<path>.md' is denied.")]
        [InlineData("Could not find file \"/media/usb stick/Band notes.kndb\".", "Could not find file \"<path>.kndb\".")]
        [InlineData("   at KillerNotes.App.Open() in /home/build/KillerNotes/App.cs:line 12", "   at KillerNotes.App.Open() in /home/build/KillerNotes/App.cs:line 12")]
        [InlineData("SQLite Error 19: 'disk full'. 3/4 done", "SQLite Error 19: 'disk full'. 3/4 done")]
        public void PathsAreMaskedAndTheRestIsKept(string text, string expected) => Assert.Equal(expected, App.ScrubPaths(text));
    }
}
