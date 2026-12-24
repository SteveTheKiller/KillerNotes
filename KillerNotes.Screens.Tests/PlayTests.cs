using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What the app's entry on Google Play says about it: that it sends nothing anywhere, goes online only
    /// for a speech model, and never updates itself, which only the store may do there. Whoever makes one of these
    /// fail has to change the data safety and permission answers on Google Play, and the privacy policy, before the
    /// next upload.</summary>
    public sealed partial class PlayTests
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
        [InlineData(typeof(NoteStore), "System.Net.Http System.Net.WebSockets.Client")]   // Sync/SyncServer.cs, which nothing calls, see below
        public void TheAppHasNoUpdaterAndOneWayToTheInternet(Type part, string known)
        {
            var assembly = part.Assembly;
            Assert.Empty(assembly.GetTypes().Where(t => t.Name.Contains("Update", StringComparison.Ordinal)).Select(t => t.FullName));
            string[] network = ["System.Net.Http", "System.Net.Requests", "System.Net.Sockets", "System.Net.WebClient", "System.Net.WebSockets.Client"];
            Assert.Equal(known.Split(' '), assembly.GetReferencedAssemblies().Select(a => a.Name!).Intersect(network).Order(StringComparer.Ordinal));
        }

        /// <summary>The apps know how to sync, and they can't until something fills <see cref="EngineHost.SyncMeans"/>. From then on
        /// notes leave the phone or the computer, so the answers and the privacy page have to be new ones first.</summary>
        [Fact]
        public void NothingInTheAppTurnsSyncOn()
        {
            string[] files = [.. new[] { "Android", "Controls", "Engine", "Features", "Linux", "Screens", "Services", "Shell", "Sync" }
                .SelectMany(folder => Directory.GetFiles(Path.Combine(Repo(), folder), "*.cs", SearchOption.AllDirectories)), .. Directory.GetFiles(Repo(), "*.cs")];
            Assert.Contains(files, file => File.ReadAllText(file).Contains("SyncMeans? SyncMeans;", StringComparison.Ordinal));
            Assert.DoesNotContain(files, file => FillsSyncMeans().IsMatch(File.ReadAllText(file)));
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
