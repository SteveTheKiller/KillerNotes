using KillerNotes.Controls.Dictation;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The dictation window's text box can hold the words of several takes. A recording keeps only its own.</summary>
    public sealed class TakeWordsTests
    {
        private static readonly byte[] First = [1], Second = [2];
        private readonly TakeWords _words = new();

        [Fact]
        public void ATakeThatWasNotTranscribedHasNone()
        {
            Assert.Null(_words.Of(First, "typed by hand"));
            _words.Heard(First, "bring the drill", boxWasEmpty: true);
            Assert.Null(_words.Of(Second, "bring the drill"));
            Assert.Null(_words.Of(null, "bring the drill"));
        }

        [Fact]
        public void CorrectionsInTheBoxCount()
        {
            _words.Heard(First, "bring the grill", boxWasEmpty: true);
            Assert.Equal("bring the drill", _words.Of(First, " bring the drill "));
        }

        [Fact]
        public void AnEmptiedBoxLeavesWhatWasHeard()
        {
            _words.Heard(First, "bring the drill", boxWasEmpty: true);
            Assert.Equal("bring the drill", _words.Of(First, " "));
        }

        [Fact]
        public void WordsOfAnEarlierTakeInTheBoxStayOut()
        {
            _words.Heard(First, "bring the drill", boxWasEmpty: true);
            _words.Heard(Second, "and the ladder", boxWasEmpty: false);
            Assert.Equal("and the ladder", _words.Of(Second, "bring the drill and the ladder"));
        }

        [Fact]
        public void ATakeThatWasCutAndPutBackHasItsWordsAgain()
        {
            _words.Heard(First, "bring the drill", boxWasEmpty: true);
            Assert.Null(_words.Of([1], "bring the drill"));   // another take, even with the same sound
            Assert.Equal("bring the drill", _words.Of(First, "bring the drill"));
        }
    }
}
