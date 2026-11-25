using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KillerNotes.Services
{
    /// <summary>
    /// Offline speech recognition via whisper.cpp. This is the transcriber; System.Speech survives
    /// only as the fallback when no model is installed.
    ///
    /// The reason for it: System.Speech is SAPI's DESKTOP DICTATION engine, a Windows 7-era acoustic
    /// model built for command-and-control with a trained user profile. It was not merely configured
    /// badly - it is at its ceiling, and it produces confident nonsense on unfamiliar words, which is
    /// worse than admitting it does not know. Whisper is a different order of accuracy.
    ///
    /// Still nothing leaves the machine. whisper.cpp runs locally, MIT-licensed, and the model file
    /// is a one-off download the user opts into.
    ///
    /// The audio format lines up exactly: whisper wants 16kHz mono, which is precisely what
    /// DictationRecorder captures, so there is no resampling anywhere in this path.
    /// </summary>
    internal static class WhisperSpeech
    {
        internal static string? LastError { get; private set; }

        /// <summary>True when the engine AND a model have been downloaded.</summary>
        internal static bool Ready => Available && InstalledModel() != null;

        /// <summary>True when the downloaded engine is loaded, whether or not a model is installed.</summary>
        internal static bool Available =>
            AudioNativeBootstrap.EnsureWhisper() && NativeVersion == SupportedNativeVersion;

        internal const string SupportedNativeVersion = "1.9.5";

        internal static string NativeVersion
        {
            get
            {
                try { return Marshal.PtrToStringAnsi(whisper_version()) ?? ""; }
                catch (DllNotFoundException) { return ""; }
                catch (EntryPointNotFoundException) { return ""; }
                catch (BadImageFormatException) { return ""; }
            }
        }

        // ---- models ----

        /// <summary>
        /// The models offered on first use. English-only ("*.en") variants throughout: they are more
        /// accurate than the multilingual models of the same size, and dictation into a note is
        /// overwhelmingly the UI language. Sizes are the real download sizes, shown to the user
        /// because a 466 MB surprise is not acceptable.
        /// </summary>
        internal static readonly (string Id, string File, int Mb, string Note)[] Catalog =
        [
            ("tiny",  "ggml-tiny.en.bin",   75, "Fastest. A clear step up from Windows dictation, but weaker on names and technical terms."),
            ("base",  "ggml-base.en.bin",  142, "The usual choice. Accurate enough to correct rather than rewrite, and quick on most machines."),
            ("small", "ggml-small.en.bin", 466, "Most accurate of the three. Noticeably slower on an older laptop."),
        ];

        /// <summary>
        /// The SHA-256 of each offered model, as the whisper.cpp repo's LFS records publish them
        /// (read 2026-11-24). A download that does not match is thrown away, so a compromised or
        /// swapped file in the repo or on the way never becomes the dictation model.
        /// </summary>
        internal static string HashFor(string file) => file switch
        {
            "ggml-tiny.en.bin"  => "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f",
            "ggml-base.en.bin"  => "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002",
            "ggml-small.en.bin" => "c6138d6d58ecc8322097e0f987c32f1be8bb0a18532a3f88f734d1bbf9c41e5d",
            _ => throw new ArgumentException("Not an offered model: " + file, nameof(file)),
        };

        /// <summary>
        /// Download URL: whisper.cpp's own model repo, checked against <see cref="HashFor"/>.
        /// </summary>
        internal static string UrlFor(string file) =>
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + file + "?download=true";

        /// <summary>Where models live: in the app's local data, so uninstalling it takes them along,
        /// but NOT under the per-version native folder. Before 1.6.0 they did, and every update
        /// hid a downloaded model until it was fetched again (AdoptEarlierModels moves those).</summary>
        internal static string ModelDir
        {
            get
            {
                string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerNotes");
                string dir = Path.Combine(local, "models");
                if (!_adopted)
                {
                    _adopted = true;
                    try { AdoptEarlierModels(dir, Path.Combine(local, "native")); } catch { /* a model not moved can still be downloaded */ }
                }
                return dir;
            }
        }

        private static bool _adopted;

        /// <summary>Moves models that earlier versions downloaded into their per-version native
        /// folders to the shared model folder. A same-drive rename, so a model is either moved
        /// whole or left where it was; one already in the shared folder is never replaced, and
        /// unfinished downloads are left alone.</summary>
        internal static void AdoptEarlierModels(string modelDir, string nativeRoot)
        {
            if (!Directory.Exists(nativeRoot)) return;
            foreach (string versionDir in Directory.GetDirectories(nativeRoot))
            {
                string old = Path.Combine(versionDir, "models");
                if (!Directory.Exists(old)) continue;
                foreach (string file in Directory.GetFiles(old, "*.bin"))
                {
                    string target = Path.Combine(modelDir, Path.GetFileName(file));
                    if (File.Exists(target)) continue;
                    Directory.CreateDirectory(modelDir);
                    try { File.Move(file, target); } catch (IOException) { /* in use: next start */ }
                }
            }
        }

        /// <summary>The most a model download may be: its catalog size plus a tenth, and no more than
        /// the server said when it said. The server's own length can lie, and the hash check only
        /// runs once the whole body is on disk.</summary>
        private static long? MaximumBytes(string target, long? expectedLength)
        {
            string name = Path.GetFileName(target);
            long? cap = expectedLength;
            foreach (var model in Catalog)
                if (string.Equals(model.File, name, StringComparison.OrdinalIgnoreCase))
                {
                    long catalog = model.Mb * 1024L * 1024L * 11 / 10;
                    cap = cap.HasValue ? Math.Min(cap.Value, catalog) : catalog;
                }
            return cap;
        }

        /// <summary>Streams a model to disk. Written to a .part file and moved into place only on full
        /// success, so an interrupted download can never leave a truncated model that would fail
        /// obscurely inside whisper months later.</summary>
        internal static void Receive(Stream source, long? expectedLength, string target, Action<long> progress,
            System.Threading.CancellationToken ct, string? expectedSha256 = null)
        {
            string part = target + ".part";
            try
            {
                using (var dst = File.Create(part))
                {
                    long got = 0;
                    SpeechEngine.CopyBody(source, dst, n => { got += n; progress(got); }, ct, MaximumBytes(target, expectedLength));
                    dst.Flush();
                    // A connection that drops ends the stream early without an error. Whisper would load the
                    // truncated file as if it were the model and then fail on every transcription.
                    if (expectedLength.HasValue && got != expectedLength.Value) throw new EndOfStreamException();
                }
                // The model's own published hash: a swapped or tampered file never takes the model's name.
                if (expectedSha256 != null)
                {
                    using var read = File.OpenRead(part);
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    string actual = BitConverter.ToString(sha.ComputeHash(read)).Replace("-", "").ToLowerInvariant();
                    if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The downloaded model does not match its published hash.");
                }
            }
            catch
            {
                // Stopped, canceled or cut short: no partial file stays behind (a model is up to 466 MB).
                try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }

            if (File.Exists(target)) File.Delete(target);
            File.Move(part, target);
        }

        internal static string PathFor(string file) => Path.Combine(ModelDir, file);

        internal static bool IsInstalled(string file) => File.Exists(PathFor(file));

        /// <summary>The model to use: whichever the user chose, if it is still on disk, else any
        /// installed one - largest first, since that is the most accurate.</summary>
        internal static string? InstalledModel()
        {
            string? want = App.GetSetting("WhisperModel");
            if (!string.IsNullOrEmpty(want) && IsInstalled(want!)) return PathFor(want!);

            for (int i = Catalog.Length - 1; i >= 0; i--)
                if (IsInstalled(Catalog[i].File)) return PathFor(Catalog[i].File);
            return null;
        }

        // ---- whisper.cpp interop ----

        private const string Dll = "libwhisper.dll";

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr whisper_version();

        [StructLayout(LayoutKind.Sequential)]
        private struct WhisperContextParams
        {
            // Native C++ bools are one byte. Keep this returned struct blittable on .NET Framework.
            public byte use_gpu;
            public byte flash_attn;
            public int gpu_device;
            public byte dtw_token_timestamps;
            public int dtw_aheads_preset;
            public int dtw_n_top;
            public IntPtr dtw_aheads_n;
            public IntPtr dtw_aheads_ptr;
            public UIntPtr dtw_mem_size;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern WhisperContextParams whisper_context_default_params();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr whisper_init_from_file_with_params(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string path, WhisperContextParams p);

        internal static IntPtr CreateContext(string model)
        {
            var parameters = whisper_context_default_params();
            parameters.use_gpu = 0;
            return whisper_init_from_file_with_params(model, parameters);
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void whisper_free(IntPtr ctx);

        // whisper_full_params is a large struct whose layout shifts between releases, and getting it
        // wrong corrupts the stack silently. It is therefore never declared here: the defaults are
        // fetched as an opaque blob, the few fields that matter are poked by offset, and the blob is
        // handed straight back. Offsets come from whisper.h for the pinned version; update the
        // native library and its reviewed ABI together.
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "whisper_full_default_params")]
        private static extern void whisper_full_default_params_raw(IntPtr outParams, int strategy);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int whisper_full(IntPtr ctx, IntPtr paramsBlob, float[] samples, int nSamples);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int whisper_full_n_segments(IntPtr ctx);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr whisper_full_get_segment_text(IntPtr ctx, int segment);

        private const int StrategyGreedy = 0;

        /// <summary>Storage for the reviewed Windows x64 whisper_full_params ABI, which is smaller
        /// than this reserved buffer. Recheck its size when updating the native library.</summary>
        private const int ParamsBlobSize = 4096;

        // Byte offsets into whisper_full_params for whisper.cpp 1.9.5. Only the flags that quieten
        // console output are touched; the five preceding ints and four bools retain their defaults.
        private const int OffPrintSpecial = 24;
        private const int OffPrintProgress = 25;
        private const int OffPrintRealtime = 26;
        private const int OffPrintTimestamps = 27;

        internal static IntPtr CreateParameters()
        {
            IntPtr blob = Marshal.AllocHGlobal(ParamsBlobSize);
            try
            {
                for (int i = 0; i < ParamsBlobSize; i += 8) Marshal.WriteInt64(blob, i, 0);
                whisper_full_default_params_raw(blob, StrategyGreedy);
                Marshal.WriteByte(blob, OffPrintSpecial, 0);
                Marshal.WriteByte(blob, OffPrintProgress, 0);
                Marshal.WriteByte(blob, OffPrintRealtime, 0);
                Marshal.WriteByte(blob, OffPrintTimestamps, 0);
                return blob;
            }
            catch { Marshal.FreeHGlobal(blob); throw; }
        }

        /// <summary>
        /// Transcribes 16-bit PCM WAV. Returns null when whisper cannot be used at all, so the
        /// caller can fall back to System.Speech rather than showing an empty transcript.
        /// </summary>
        internal static string? Transcribe(byte[] wav)
        {
            LastError = null;
            if (!Available) { LastError = "Speech recognition is not installed."; return null; }

            string? model = InstalledModel();
            if (model == null) { LastError = "No speech model has been downloaded yet."; return null; }

            float[]? samples = ToFloatMono16k(wav);
            if (samples == null || samples.Length == 0) { LastError = "That recording could not be read."; return null; }

            IntPtr ctx = IntPtr.Zero;
            IntPtr blob = IntPtr.Zero;
            try
            {
                ctx = CreateContext(model);
                if (ctx == IntPtr.Zero) { LastError = "The speech model could not be loaded."; return null; }

                // Whisper prints to stdout by default, which in a WPF app goes nowhere useful and
                // costs time formatting strings nobody sees.
                blob = CreateParameters();

                if (whisper_full(ctx, blob, samples, samples.Length) != 0)
                { LastError = "Transcription failed."; return null; }

                int n = whisper_full_n_segments(ctx);
                var sb = new StringBuilder();
                for (int i = 0; i < n; i++)
                {
                    IntPtr p = whisper_full_get_segment_text(ctx, i);
                    if (p == IntPtr.Zero) continue;
                    // Whisper emits UTF-8; Marshal.PtrToStringAnsi would mangle anything non-ASCII.
                    string? seg = Utf8(p);
                    if (!string.IsNullOrEmpty(seg)) sb.Append(seg);
                }
                // Segments arrive with their own leading spaces, so only the ends need tidying.
                return sb.ToString().Trim();
            }
            catch (Exception ex) { LastError = ex.Message; return null; }
            finally
            {
                if (blob != IntPtr.Zero) Marshal.FreeHGlobal(blob);
                if (ctx != IntPtr.Zero) whisper_free(ctx);
            }
        }

        private static string? Utf8(IntPtr p)
        {
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            if (len == 0) return null;
            var buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        /// <summary>
        /// 16-bit PCM to the normalized float mono at 16kHz that whisper expects. Our own recordings
        /// are already 16kHz mono, so this is usually just a widening pass - but a recording made
        /// before the rate was fixed, or a stereo file, still has to arrive correctly, so channels
        /// are averaged and the rate is resampled if it differs.
        /// </summary>
        private static float[]? ToFloatMono16k(byte[] wav)
        {
            if (wav == null || wav.Length <= WavEdit.HeaderBytes) return null;
            int rate = BitConverter.ToInt32(wav, 24);
            short channels = BitConverter.ToInt16(wav, 22);
            short bits = BitConverter.ToInt16(wav, 34);
            if (bits != 16 || channels < 1 || rate <= 0) return null;

            int frames = WavEdit.DataLength(wav) / (2 * channels);
            if (frames <= 0) return null;

            var mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                int sum = 0;
                for (int c = 0; c < channels; c++)
                {
                    int o = WavEdit.HeaderBytes + (i * channels + c) * 2;
                    sum += (short)(wav[o] | (wav[o + 1] << 8));
                }
                mono[i] = sum / (float)channels / 32768f;
            }

            if (rate == 16000) return mono;

            // Linear resample. Crude, but this path only runs for audio this app did not record.
            int outLen = (int)(frames * 16000L / rate);
            if (outLen <= 0) return null;
            var outp = new float[outLen];
            double ratio = frames / (double)outLen;
            for (int i = 0; i < outLen; i++)
            {
                double src = i * ratio;
                int a = (int)src;
                int b = Math.Min(frames - 1, a + 1);
                double f = src - a;
                outp[i] = (float)(mono[a] * (1 - f) + mono[b] * f);
            }
            return outp;
        }
    }
}
