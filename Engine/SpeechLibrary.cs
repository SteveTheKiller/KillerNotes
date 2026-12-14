using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KillerNotes.Services
{
    /// <summary>Something that can turn speech into text.</summary>
    internal interface ISpeech
    {
        /// <summary>Reads a model file. This takes a while, and so does everything that is done with it, so
        /// none of it belongs on the screen's thread.</summary>
        IListener Open(string model);
    }

    /// <summary>A model in memory. It hears one recording at a time.</summary>
    internal interface IListener : IDisposable
    {
        /// <summary>The text of 16 kHz mono samples. The step gets the percentage that is done and says
        /// whether to go on. It can take some seconds until it is asked. Null when it said no.</summary>
        string? Hear(float[] samples, string language, Func<int, bool> step);
    }

    /// <summary>whisper.cpp through the few functions in third_party/audio/android/kn_speech.c. The Windows
    /// app calls whisper itself (Services/WhisperSpeech.cs).</summary>
    internal sealed class SpeechLibrary : ISpeech
    {
        private const string Name = "kn_speech", Supported = "1.9.5";

        // More threads than a phone has fast cores make it slower.
        private static readonly int Threads = Math.Min(4, Environment.ProcessorCount);

        private static readonly Lazy<string?> Problem = new(() =>
        {
            try
            {
                string version = Text(kn_speech_version());
                return version != Supported ? "whisper.cpp " + version + " is not " + Supported
                    : kn_speech_load() == 0 ? "No build of the speech engine runs on this processor" : null;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return ex.Message; }
        });

        /// <summary>The engine, or null with the reason when this build of the app has none that works.</summary>
        internal static SpeechLibrary? Find(out string? problem) => (problem = Problem.Value) == null ? new() : null;

        private SpeechLibrary() { }

        public IListener Open(string model)
        {
            var speech = kn_speech_open(model);
            return speech != IntPtr.Zero ? new Listener(speech) : throw new InvalidDataException("The speech model could not be loaded.");
        }

        private sealed class Listener(IntPtr speech) : IListener
        {
            public string? Hear(float[] samples, string language, Func<int, bool> step)
            {
                Exception? thrown = null;
                // An exception must not go through the engine.
                Step asked = percent =>
                {
                    try { return step(percent) ? 1 : 0; }
                    catch (Exception ex) { thrown = ex; return 0; }
                };
                int result = kn_speech_run(speech, samples, samples.Length, language, Threads, asked);
                GC.KeepAlive(asked);
                if (thrown != null) throw new InvalidOperationException(thrown.Message, thrown);
                if (result == 1) return null;
                if (result != 0) throw new InvalidOperationException("The speech engine stopped with an error.");
                // A letter can begin in one part and end in the next, so they are only text together.
                var all = new MemoryStream();
                for (int i = 0, count = kn_speech_parts(speech); i < count; i++)
                {
                    byte[] part = Bytes(kn_speech_part(speech, i));
                    all.Write(part, 0, part.Length);
                }
                return Encoding.UTF8.GetString(all.ToArray());
            }

            public void Dispose()
            {
                if (speech != IntPtr.Zero) kn_speech_close(speech);
                speech = IntPtr.Zero;
            }
        }

        private static string Text(IntPtr text) => Encoding.UTF8.GetString(Bytes(text));

        private static byte[] Bytes(IntPtr text)
        {
            if (text == IntPtr.Zero) return [];
            int length = 0;
            while (Marshal.ReadByte(text, length) != 0) length++;
            var bytes = new byte[length];
            Marshal.Copy(text, bytes, 0, length);
            return bytes;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Step(int percent);

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr kn_speech_version();

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kn_speech_load();

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr kn_speech_open([MarshalAs(UnmanagedType.LPUTF8Str)] string model);

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kn_speech_run(IntPtr speech, float[] samples, int count,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string language, int threads, Step step);

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern int kn_speech_parts(IntPtr speech);

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr kn_speech_part(IntPtr speech, int part);

        [DllImport(Name, CallingConvention = CallingConvention.Cdecl)]
        private static extern void kn_speech_close(IntPtr speech);
    }
}
