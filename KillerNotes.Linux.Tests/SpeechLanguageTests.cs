using System.Globalization;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Dictation on Linux listens in the app's language. Windows falls back on its own recognizer for the
    /// app's language; here whisper is the only one, so the models offered are the ones for that language: the
    /// English ones in English, and the ones for all languages otherwise, as on the phone.</summary>
    public sealed class SpeechLanguageTests
    {
        // The app's language, as the language menu sets it, on a desktop in another language: the app's is the one that counts.
        private static T In<T>(string appLanguage, Func<T> what)
        {
            var tag = typeof(LocaleManager).GetProperty(nameof(LocaleManager.LanguageTag))!;
            var (wasTag, wasCulture) = (LocaleManager.LanguageTag, CultureInfo.CurrentUICulture);
            tag.SetValue(null, appLanguage);
            CultureInfo.CurrentUICulture = new CultureInfo(appLanguage.StartsWith("en") ? "fr-FR" : "en-US");
            try { return what(); }
            finally { tag.SetValue(null, wasTag); CultureInfo.CurrentUICulture = wasCulture; }
        }

        [Fact]
        public void InEnglishTheEnglishModelsAreOffered() =>
            Assert.Equal(["ggml-tiny.en.bin", "ggml-base.en.bin", "ggml-small.en.bin"],
                In("en-US", () => WhisperSpeech.Catalog.Select(m => m.File).ToArray()));

        [Fact]
        public void InGermanTheModelsForAllLanguagesAreOffered() =>
            Assert.Equal(["ggml-tiny.bin", "ggml-base.bin", "ggml-small.bin"],
                In("de-DE", () => WhisperSpeech.Catalog.Select(m => m.File).ToArray()));

        [Theory]
        [InlineData("de-DE", "de")]
        [InlineData("nb-NO", "no")]
        [InlineData("en-GB", "en")]
        public void WhisperIsToldTheAppsLanguage(string culture, string spoken) =>
            Assert.Equal(spoken, In(culture, () => WhisperSpeech.Language));
    }
}
