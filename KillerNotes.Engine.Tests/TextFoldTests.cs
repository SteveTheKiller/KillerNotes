using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Folded text is stored in the database, so the same note has to fold to the same characters
    /// on every system that opens it. The expected values are what Windows gives .NET Framework,
    /// written out; other systems capitalize more letters than Windows does.
    /// </summary>
    public sealed class TextFoldTests
    {
        [Theory]
        [InlineData("café", "CAFÉ")]
        [InlineData("café", "CAFÉ")]                    // accent typed apart
        [InlineData("рус", "РУС")]   // Cyrillic
        [InlineData("ÿɐᵹ", "ŸⱯꝽ")]   // capitals far from their letters
        [InlineData("ǆǳ", "ǄǱ")]               // dz digraphs
        [InlineData("\U00010428", "\U00010400")]                   // Deseret, a surrogate pair
        [InlineData("istanbulı", "ISTANBULı")]           // no Turkish rule, dotless i stays
        [InlineData("σς", "ΣΣ")]               // both small sigmas
        public void LettersFoldToTheirCapitals(string text, string folded) =>
            Assert.Equal(folded, TextFold.Fold(text));

        [Theory]
        [InlineData("µ")]       // micro sign
        [InlineData("ſ")]       // long s
        [InlineData("ǅ")]       // title-case dz
        [InlineData("ϐ")]       // beta symbol
        [InlineData("ԥ")]       // Cyrillic pe with descender
        [InlineData("ა")]       // Georgian an
        [InlineData("\U000104D8")]   // Osage a
        [InlineData("\uD800")]       // half a surrogate pair
        public void LettersWindowsLeavesAloneStayAsTheyAre(string text) =>
            Assert.Equal(text, TextFold.Fold(text));
    }
}
