using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What the app's entry on Google Play says about it: that it goes online only for sync, which nobody but the
    /// person's own devices can read, and for a speech model, and that it never updates itself, which only the store may
    /// do there. Whoever makes one of these fail has to change the data safety and permission answers on Google Play,
    /// and the privacy policy, before the next upload.</summary>
    public sealed partial class PlayTests
    {
        [Fact]
        public void TheAppAsksAndroidForNothingElse()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var asked = XDocument.Load(Path.Combine(Repo(), "Android", "AndroidManifest.xml")).Root!.Elements()
                .Where(e => e.Name.LocalName.StartsWith("uses-permission", StringComparison.Ordinal)).Select(e => (string)e.Attribute(android + "name")!);
            Assert.Equal(new[] { "ACCESS_NETWORK_STATE", "INTERNET", "RECEIVE_BOOT_COMPLETED", "RECORD_AUDIO", "USE_BIOMETRIC" },
                asked.Select(a => a.Replace("android.permission.", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        }

        [Theory]
        [InlineData(typeof(AppView), "System.Net.Http")]   // Host.Fetch, for the speech models
        [InlineData(typeof(NoteStore), "System.Net.Http System.Net.WebSockets.Client")]   // Sync/SyncServer.cs
        public void TheAppHasNoUpdaterAndTwoWaysToTheInternet(Type part, string known)
        {
            var assembly = part.Assembly;
            Assert.Empty(assembly.GetTypes().Where(t => t.Name.Contains("Update", StringComparison.Ordinal)).Select(t => t.FullName));
            string[] network = ["System.Net.Http", "System.Net.Requests", "System.Net.Sockets", "System.Net.WebClient", "System.Net.WebSockets.Client"];
            Assert.Equal(known.Split(' '), assembly.GetReferencedAssemblies().Select(a => a.Name!).Intersect(network).Order(StringComparer.Ordinal));
        }

        /// <summary>An app can sync from the moment it fills <see cref="EngineHost.SyncMeans"/>, each in its own start and nowhere
        /// else. Everything goes one way, to our server, and the privacy page tells about it.</summary>
        [Fact]
        public void EachAppCanSyncAndThePrivacyPageSaysSo()
        {
            string[] folders = ["Android", "Controls", "Engine", "Features", "Linux", "Screens", "Services", "Shell", "Sync"];
            char slash = Path.DirectorySeparatorChar;
            var files = folders.SelectMany(folder => Directory.GetFiles(Path.Combine(Repo(), folder), "*.cs", SearchOption.AllDirectories)).Concat(Directory.GetFiles(Repo(), "*.cs"))
                .Select(file => Path.GetRelativePath(Repo(), file)).Where(file => !file.Split(slash).Intersect(["bin", "obj", "gen"]).Any());
            Assert.Equal(["Android/MainActivity.cs", "App.xaml.cs", "Linux/Program.cs"],
                files.Where(file => FillsSyncMeans().IsMatch(File.ReadAllText(Path.Combine(Repo(), file)))).Select(file => file.Replace(slash, '/')).Order(StringComparer.Ordinal));
            Assert.Equal("https://sync.killertools.net/", KillerFamily.Sync.SyncServer.Home.AbsoluteUri);
            Assert.Contains("<div class=\"about-card\" id=\"sync\">", File.ReadAllText(Path.Combine(Repo(), "notes-landing", "privacy.html")), StringComparison.Ordinal);
        }

        [GeneratedRegex(@"\bSyncMeans\s*=[^=>]")]
        private static partial Regex FillsSyncMeans();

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

        /// <summary>Android and Google Play replace the app only with a version code at least as high. The .apk has
        /// two zeros where a bundle has its upload, so every bundle of its version is above it, and it is above every
        /// bundle of the version before.</summary>
        [Theory]
        [InlineData("2.0.2", "-p:ForRelease=true", "2000200")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=1", "2000201")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=99", "2000299")]
        [InlineData("2.0.3", "-p:ForRelease=true", "2000300")]
        [InlineData("2.10.0", "-p:ForRelease=true", "2100000")]
        public void TheApkAndThePlayCopyCanUpdateEachOther(string version, string build, string code) =>
            Assert.Equal(code, Read("ApplicationVersion", $"-p:AppVersion={version} {build}"));

        /// <summary>About shows the SHA-256 of the installed file, to compare with the one of the download. Google Play
        /// installs files of its own making, so there the line would match nothing. PhoneHost.cs leaves it out.</summary>
        [Theory]
        [InlineData("-p:ForPlay=true -p:PlayUpload=1", true)]
        [InlineData("-p:ForRelease=true", false)]
        [InlineData("", false)]
        public void OnlyThePlayCopyIsBuiltWithoutItsChecksum(string build, bool without) =>
            Assert.Equal(without, Read("DefineConstants", build).Split(';').Contains("GOOGLE_PLAY"));

        /// <summary>A property of the phone app's project, as a build with these switches gets it.</summary>
        private static string Read(string property, string build)
        {
            string project = Path.Combine(Repo(), "Android", "KillerNotes.Android.csproj");
            // Reading it needs no Android tools, and outside the project's folder no particular SDK.
            var start = new System.Diagnostics.ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
                $"msbuild \"{project}\" -getProperty:{property} -p:Configuration=Release {build}")
            { RedirectStandardOutput = true, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
            using var run = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
            string found = run.StandardOutput.ReadToEnd().Trim();
            run.WaitForExit();
            Assert.True(run.ExitCode == 0, $"dotnet could not read {property}: {found}");
            return found;
        }

        private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;
    }
}
