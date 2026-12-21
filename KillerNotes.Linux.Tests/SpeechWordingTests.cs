using System.Text.RegularExpressions;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The speech model dialog on Linux says what the models are for without measuring them against Windows'
    /// own dictation, which Linux does not have, in every language the app ships.</summary>
    public sealed class SpeechWordingTests
    {
        private static string Repo()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "Strings")) && File.Exists(Path.Combine(dir.FullName, "KillerNotes.csproj"))) return dir.FullName;
            throw new DirectoryNotFoundException("the repository");
        }

        public static TheoryData<string> Languages() => [.. Directory.GetFiles(Path.Combine(Repo(), "Strings"), "*.xaml").Select(file => Path.GetFileName(file))];

        [Theory]
        [MemberData(nameof(Languages))]
        public void TheLinuxBlurbIsThereAndNamesNoWindows(string file)
        {
            string text = File.ReadAllText(Path.Combine(Repo(), "Strings", file));
            var blurb = Regex.Match(text, "x:Key=\"Str_Whisper_BlurbLinux\">([^<]*)<");
            Assert.True(blurb.Success, file);
            Assert.DoesNotContain("Windows", blurb.Groups[1].Value);
        }
    }
}
