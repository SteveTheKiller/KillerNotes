using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    public sealed class AboutTests : WithDatabase
    {
        private const string Thumbprint = "3F2A9C0071D5E84B6A1C9D3E5F7082B4C6D8EAFC0E1F2031425364758697A8B9";

        [Theory]
        [InlineData("Black", "EnUS", 360, 720, "Privacy policy")]
        [InlineData("TrashPolka", "EnUS", 360, 720, "Privacy policy")]
        [InlineData("Light", "HeIL", 360, 720, "מדיניות פרטיות")]
        [InlineData("98SE", "De", 720, 360, "Datenschutzerklärung")]
        public async Task TheAboutPageSaysWhatTheAppIsWhoSignedItAndWhereItComesFrom(string theme, string language, double width, double height, string privacy)
        {
            string file = Path.Combine(Folder, "app.apk");
            File.WriteAllText(file, "abc");
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme, ["Locale"] = language };
            await Phone.Run(Folder, async phone =>
            {
                phone.Host.Signed = ("Example Publisher", Thumbprint);
                phone.Host.App = file;
                phone.App.Show(new AboutPage(phone.App));
                phone.Settle();

                var tools = phone.Find("Killer Tools");
                var about = tools.GetVisualAncestors().OfType<TextBlock>().First();
                Assert.Equal(2, AutomationProperties.GetName(about)!.Split("GPLv3").Length);   // said once
                Assert.InRange(phone.Middle(tools).X, 0, width);
                Assert.True(phone.Shows("2.0.3"));
                Assert.True(phone.Shows("Example Publisher"));
                Assert.True(phone.Shows("3F2A9C0071D5E84B6A1C9D3E5F7082B4\nC6D8EAFC0E1F2031425364758697A8B9"));
                // The published SHA-256 of "abc".
                const string sum = "BA7816BF8F01CFEA414140DE5DAE2223\nB00361A396177A9CB410FF61F20015AD";
                await phone.Until(() => phone.Shows(sum));
                var lines = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == sum);
                Assert.Equal(2, lines.TextLayout.TextLines.Count);
                Assert.Equal(sum.Replace("\n", ""), AutomationProperties.GetName(lines));
                phone.Find("killernotes.net");
                phone.Find("github.com/SteveTheKiller/KillerNotes");
                phone.Picture($"20-{theme}-about");
                phone.Find(privacy);   // Google Play takes no app without its privacy policy inside it
                Assert.DoesNotContain(phone.Texts(), t => t.Contains("EXE", StringComparison.Ordinal));
            }, width, height);
        }

        /// <summary>Google Play installs files that Google makes, so their checksum matches nothing that is published.
        /// Its build names no file (PlayTests), and the box then ends under the certificate.</summary>
        [Fact]
        public Task WithoutAFileThereIsNoChecksumAndNoGapWhereItWas() => Phone.Run(Folder, phone =>
        {
            phone.Host.Signed = ("Example Publisher", Thumbprint);
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture("20-play-about");
            Assert.DoesNotContain(phone.Texts(), t => t.Contains("SHA-256", StringComparison.Ordinal) || t.Contains("APK", StringComparison.Ordinal));
            var last = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "3F2A9C0071D5E84B6A1C9D3E5F7082B4\nC6D8EAFC0E1F2031425364758697A8B9");
            var box = last.GetVisualAncestors().OfType<Border>().First();
            var end = last.TranslatePoint(new(0, last.Bounds.Height), box) ?? throw new InvalidOperationException("The certificate is not inside the box.");
            Assert.InRange(box.Bounds.Height - end.Y, 12, 16);
        });

        [Fact]
        public Task AnUnsignedBuildSaysSo() => Phone.Run(Folder, phone =>
        {
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            Assert.True(phone.Shows("(not signed or chain failed)"));
        });
    }
}
