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
    internal static partial class WhisperSpeech
    {
        internal static string? LastError { get; private set; }

        /// <summary>True when the engine AND a model have been downloaded.</summary>
        internal static bool Ready => Available && InstalledModel() != null;

        // One that was stopped can take some seconds to notice it, and the next one waits for the engine.
        private static readonly object Engine = new();

        /// <summary>Transcribes a WAV of any length, on a thread that may take its time. The words come as they are
        /// recognized, each with how far into the recording they reach, in milliseconds. The step gets the percentage
        /// and says whether to go on. Null when whisper can't be used or failed, with the reason in LastError. What was
        /// said before that stays right.</summary>
        internal static Heard? Transcribe(byte[] wav, Action<string, int>? said = null, Func<int, bool>? step = null)
        {
            lock (Engine)
            {
                LastError = null;
                step ??= _ => true;
                if (!step(0)) return new("", false);
                if (InstalledModel() is not { } model) { LastError = "No speech model has been downloaded yet."; return null; }
                using var use = SpeechModels.Use(model);
                try
                {
                    if (PcmWave.Normalize(wav) is not { } sound) { LastError = "That recording could not be read."; return null; }
                    using var listener = Open(model);
                    if (listener == null) return null;
                    var text = new StringBuilder();
                    bool isWhole = LongSpeech.Hear(listener, sound, Language, (words, to) => { text.Append(words); said?.Invoke(words, to); }, step);
                    return new(text.ToString(), isWhole);
                }
                catch (Exception ex) { LastError = ex.Message; return null; }   // too little memory for the model, too
            }
        }

#if NET48   // Linux\Speech.Linux.cs has its own Available and Open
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
#endif

        // ---- models ----

        /// <summary>
        /// The models offered on first use. English-only ("*.en") variants throughout: they are more
        /// accurate than the multilingual models of the same size, and dictation into a note is
        /// overwhelmingly the UI language. Sizes are the real download sizes, shown to the user
        /// because a 466 MB surprise is not acceptable.
        /// </summary>
#if NET48
        internal static readonly (string Id, string File, int Mb, string Note)[] Catalog =
        [
            ("tiny",  "ggml-tiny.en.bin",   75, "Fastest. A clear step up from Windows dictation, but weaker on names and technical terms."),
            ("base",  "ggml-base.en.bin",  142, "The usual choice. Accurate enough to correct rather than rewrite, and quick on most machines."),
            ("small", "ggml-small.en.bin", 466, "Most accurate of the three. Noticeably slower on an older laptop."),
        ];
#else
        // Linux has no recognizer of its own to fall back on for other languages, so it offers the models for the
        // app's language, as the phone does (Engine/SpeechModels.cs): English ones in English, the ones for all
        // languages otherwise. Their download sizes differ from the English ones by a few MB at most.
        internal static (string Id, string File, int Mb, string Note)[] Catalog =>
        [
            ("tiny",  SpeechModels.FileFor("tiny", Language),   75, "Fastest, but weaker on names and technical terms."),
            ("base",  SpeechModels.FileFor("base", Language),  142, "The usual choice. Accurate enough to correct rather than rewrite, and quick on most machines."),
            ("small", SpeechModels.FileFor("small", Language), 466, "Most accurate of the three. Noticeably slower on an older laptop."),
        ];

        /// <summary>The code whisper has for the app's language.</summary>
        internal static string Language => SpeechModels.LanguageFor(LocaleManager.LanguageTag);
#endif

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

        internal static string PathFor(string file) => Path.Combine(ModelDir, file);

        internal static bool IsInstalled(string file) => File.Exists(PathFor(file));

        /// <summary>The model to use: whichever the user chose, if it is still on disk, else any
        /// installed one - largest first, since that is the most accurate.</summary>
        internal static string? InstalledModel()
        {
            string? want = App.GetSetting("WhisperModel");
#if !NET48
            // The chosen size in the app's language, or else the most accurate one that suits it: an English model
            // writes nonsense for any other language, so it is never used for one.
            return SpeechModels.Choose(SpeechModels.SizeOf(want), Language, IsInstalled) is { } file ? PathFor(file) : null;
#else
            if (!string.IsNullOrEmpty(want) && IsInstalled(want!)) return PathFor(want!);

            for (int i = Catalog.Length - 1; i >= 0; i--)
                if (IsInstalled(Catalog[i].File)) return PathFor(Catalog[i].File);
            return null;
#endif
        }

#if NET48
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

        // Windows only offers English models.
        private const string Language = "en";

        private static IListener? Open(string model)
        {
            if (!Available) { LastError = "Speech recognition is not installed."; return null; }
            var ctx = CreateContext(model);
            if (ctx == IntPtr.Zero) { LastError = "The speech model could not be loaded."; return null; }
            return new Listener(ctx);
        }

        /// <summary>The downloaded engine with a model in memory. It can't be asked anything while it works, so it is
        /// stopped between two pieces of a recording (Engine/LongSpeech.cs).</summary>
        private sealed class Listener(IntPtr ctx) : IListener
        {
            public string? Hear(float[] samples, string language, Func<int, bool> step)
            {
                // Whisper prints to stdout by default, which in a WPF app goes nowhere useful and
                // costs time formatting strings nobody sees.
                IntPtr blob = CreateParameters();
                try
                {
                    if (whisper_full(ctx, blob, samples, samples.Length) != 0) throw new InvalidOperationException("Transcription failed.");
                }
                finally { Marshal.FreeHGlobal(blob); }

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
                return sb.ToString();
            }

            public void Dispose()
            {
                if (ctx != IntPtr.Zero) whisper_free(ctx);
                ctx = IntPtr.Zero;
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
#endif
    }
}
