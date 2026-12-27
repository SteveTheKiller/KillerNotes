using System.Linq;
using System.Threading.Tasks;
using Avalonia.VisualTree;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The speech model window opens on the size that was chosen, also after the app's language changed and the
    /// models offered are other files.</summary>
    public sealed class SpeechModelChoiceTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public Task TheChosenSizeStaysChosen(string language) => RealWindow.Run(real =>
        {
            var tag = typeof(LocaleManager).GetProperty(nameof(LocaleManager.LanguageTag))!;
            var (wasTag, wasModel) = (LocaleManager.LanguageTag, App.GetSetting("WhisperModel"));
            tag.SetValue(null, language);
            App.SetSetting("WhisperModel", "ggml-small.en.bin");
            var dialog = new WhisperModelDialog(null);
            try
            {
                dialog.Show();
                real.Settle();
                var chosen = dialog.GetVisualDescendants().OfType<Avalonia.Controls.RadioButton>().Where(r => r.IsChecked == true).Select(r => r.Tag);
                Assert.Equal(["small"], chosen);
            }
            finally
            {
                dialog.Close();
                tag.SetValue(null, wasTag);
                App.SetSetting("WhisperModel", wasModel ?? "");
            }
        });
    }
}
