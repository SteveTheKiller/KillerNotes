using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerNotes.Services
{
    /// <summary>
    /// The whisper.cpp speech engine is not inside the exe. It is downloaded with the first speech
    /// model, in the build that matches this processor, so the app carries no speech code until
    /// someone uses dictation. Four files: ggml-base, ggml and libwhisper, plus ONE CPU backend
    /// picked here from what the processor supports. Every file is pinned by SHA-256 and checked
    /// before it is moved into place; a file that does not match is never loaded.
    /// Built from third_party/audio (README.md there has the build and the hashes).
    /// </summary>
    internal static class SpeechEngine
    {
        internal const string Version = "1.9.5";

        internal static readonly string BaseUrl =
            "https://github.com/SteveTheKiller/KillerNotes/releases/download/speech-engine-" + Version + "-2/";

        /// <summary>Loaded in this order: each links against the ones before it.</summary>
        internal static readonly (string File, string Sha256, long Bytes)[] Core =
        [
            ("ggml-base.dll", "6a9b9750aa78bc00f554cf2c9fe262fcccff9292d29d2ebeab61e732b301165b", 1093120),
            ("ggml.dll", "9aa6c07c71cc395b701787be4fb886853871341029fe36902662ae4b99934614", 855040),
            ("libwhisper.dll", "fc8dc06e459171c61d4321df5162d676dd7d09ddfd8583b03f1ba9bb14439bcc", 1204736),
        ];

        /// <summary>The CPU backends, slowest first. AVX2 covers Intel from 2013 (Haswell) and AMD
        /// from 2015 on; the AVX-512 builds were left out because they add little for speech.</summary>
        internal static readonly (string Level, string File, string Sha256, long Bytes)[] CpuBuilds =
        [
            ("x64", "ggml-cpu-x64.dll", "4556ee907144a66f98d9be5b27b11e9ebece9a4fc4a95ac64cdd1bffffe2276d", 1302528),
            ("sse42", "ggml-cpu-sse42.dll", "39dcf52fefafba4c7423949eab51aa0123863a9c842e4aaf8aa2ff59631fe1ef", 1315328),
            ("avx", "ggml-cpu-sandybridge.dll", "4911aafc3563818cd1d3a08c2dc2ded52bf83a3e43f966a4a281a2c849e62a18", 1574912),
            ("avx2", "ggml-cpu-haswell.dll", "48e78386c6f0620d15b94abd90a867348d72d830e914ddfb2db9d7082085d49b", 1718272),
        ];

        /// <summary>The files that KillerNotes 1.6.0 to 2.0.1 downloaded. They do exactly the same, so whoever
        /// has them keeps them. Only new downloads get the files above.</summary>
        internal static readonly System.Collections.Generic.Dictionary<string, string> EarlierSha256 = new()
        {
            ["ggml-base.dll"] = "90d9411c713e71e96937457fba6432f08cd9595ad539b3e21f5130fb82e42811",
            ["ggml.dll"] = "b300f1f6a73ce224e950630937d19a11b06aa051d0596d27bd2b2e82057d063c",
            ["libwhisper.dll"] = "36cc9ea86e96973cca62e2aca3ced617f24e27faea551f11fbd4180a5fb3680f",
            ["ggml-cpu-x64.dll"] = "0a5084ffbd679e89ebca1ba5910499a8d5e3ac7d378cab5fa917fdcea4fa2fce",
            ["ggml-cpu-sse42.dll"] = "9d5dc858f4afd6fa9d9d03af2854766383c3679db7b476b39dd5dc18c9291fa6",
            ["ggml-cpu-sandybridge.dll"] = "c943c52adba6d3054913e5431f297651e99a7768b0cab0bf37362da691e23cbe",
            ["ggml-cpu-haswell.dll"] = "a270be86d5657ac4bc61865dd78a628a9820f5708d485a11b23c9f9dfdc3b5ba",
        };

        private const int PF_SSE4_2_INSTRUCTIONS_AVAILABLE = 38;
        private const int PF_AVX_INSTRUCTIONS_AVAILABLE = 39;
        private const int PF_AVX2_INSTRUCTIONS_AVAILABLE = 40;

        [DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(int feature);

        /// <summary>The fastest CPU build this processor runs. Windows versions that predate a
        /// feature flag report it absent, which only ever picks a slower, safe build.</summary>
        internal static (string Level, string File, string Sha256, long Bytes) CpuBuild => CpuBuildFor(
            IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE),
            IsProcessorFeaturePresent(PF_AVX_INSTRUCTIONS_AVAILABLE),
            IsProcessorFeaturePresent(PF_SSE4_2_INSTRUCTIONS_AVAILABLE));

        internal static (string Level, string File, string Sha256, long Bytes) CpuBuildFor(bool avx2, bool avx, bool sse42) =>
            CpuBuilds.First(b => b.Level == (avx2 ? "avx2" : avx ? "avx" : sse42 ? "sse42" : "x64"));

        /// <summary>Beside the models, outside the per-version folders, so an app update does not
        /// download the engine again; the engine version is its own folder.</summary>
        internal static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerNotes", "speech", Version);

        private static (string File, string Sha256, long Bytes)[] Files()
        {
            var cpu = CpuBuild;
            return [.. Core, (cpu.File, cpu.Sha256, cpu.Bytes)];
        }

        internal static bool IsInstalled => Files().All(f => File.Exists(Path.Combine(Dir, f.File)));

        /// <summary>The first engine file in <paramref name="dir"/> that no longer matches its
        /// pinned hash or the earlier one, or null when all do. Checked again just before loading, because the
        /// download check only covers the moment the file arrived. A file that fails is deleted
        /// so the next use downloads a good copy.</summary>
        internal static string? RemoveFirstMismatch(string dir)
        {
            foreach (var (file, sha, _) in Files())
            {
                string path = Path.Combine(dir, file);
                bool good;
                // A file something else holds open (a virus scan) is not loaded this time, but it
                // may be a good copy, so it is left for the next check instead of deleted.
                try { good = File.Exists(path) && (SpeechModels.HashMatches(path, sha) || SpeechModels.HashMatches(path, EarlierSha256[file])); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return file; }
                if (good) continue;
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return file;
            }
            return null;
        }

        internal static long DownloadBytes => Files().Where(f => !File.Exists(Path.Combine(Dir, f.File))).Sum(f => f.Bytes);

        /// <summary>Downloads whichever engine files are missing. Each goes to a .part file, is
        /// checked against its pinned hash, and only then takes its real name.</summary>
        internal static void Download(Action<long, long> progress, CancellationToken ct)
        {
            Directory.CreateDirectory(Dir);
            long total = DownloadBytes, done = 0;
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("KillerNotes");
            foreach (var (file, sha, _) in Files())
            {
                string target = Path.Combine(Dir, file);
                if (File.Exists(target)) continue;
                string part = target + ".part";
                try
                {
                    using var resp = http.GetAsync(BaseUrl + file, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult();
                    resp.EnsureSuccessStatusCode();
                    using var src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using var dst = File.Create(part);
                    SpeechModels.CopyBody(src, dst, n => { done += n; progress(done, total); }, ct);
                }
                catch
                {
                    // Stopped, canceled or cut short: no partial file stays behind.
                    try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    throw;
                }
                if (!SpeechModels.HashMatches(part, sha))
                {
                    File.Delete(part);
                    throw new InvalidDataException(file + " did not match its expected checksum, so it was not installed.");
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);
            }
        }
    }
}
