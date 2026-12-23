using System.Runtime.CompilerServices;
using System.Xml.Linq;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What the app's entry on Google Play says about it: that it sends nothing anywhere, goes online only
    /// for a speech model, and never updates itself, which only the store may do there. Whoever makes one of these
    /// fail has to change the data safety and permission answers on Google Play, and the privacy policy, before the
    /// next upload.</summary>
    public sealed class PlayTests
    {
        [Fact]
        public void TheAppAsksAndroidForNothingElse()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var asked = XDocument.Load(Path.Combine(Repo(), "Android", "AndroidManifest.xml")).Root!.Elements()
                .Where(e => e.Name.LocalName.StartsWith("uses-permission", StringComparison.Ordinal)).Select(e => (string)e.Attribute(android + "name")!);
            Assert.Equal(new[] { "INTERNET", "RECORD_AUDIO", "USE_BIOMETRIC" },
                asked.Select(a => a.Replace("android.permission.", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        }

        [Theory]
        [InlineData(typeof(AppView), "System.Net.Http")]   // Host.Fetch, for the speech models
        [InlineData(typeof(NoteStore), "")]
        public void TheAppHasNoUpdaterAndOneWayToTheInternet(Type part, string known)
        {
            var assembly = part.Assembly;
            Assert.Empty(assembly.GetTypes().Where(t => t.Name.Contains("Update", StringComparison.Ordinal)).Select(t => t.FullName));
            string[] network = ["System.Net.Http", "System.Net.Requests", "System.Net.Sockets", "System.Net.WebClient", "System.Net.WebSockets.Client"];
            Assert.Equal(known.Length > 0 ? [known] : Array.Empty<string>(), assembly.GetReferencedAssemblies().Select(a => a.Name!).Intersect(network));
        }

        [Fact]
        public void EverySpeechModelComesFromHuggingFace()
        {
            foreach (var (size, _) in SpeechModels.Sizes)
                foreach (string language in new[] { "en", "de" })
                {
                    var address = new Uri(SpeechModels.UrlFor(SpeechModels.FileFor(size, language)));
                    Assert.Equal(("https", "huggingface.co"), (address.Scheme, address.Host));
                }
        }

        private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;
    }
}
