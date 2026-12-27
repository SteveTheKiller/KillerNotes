using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace KillerNotes.Services
{
    /// <summary>The speech models that can be downloaded for whisper.cpp, and what each system needs
    /// around them: which one a language takes, the checked download, and a recording as whisper
    /// wants to hear it.</summary>
    internal static class SpeechModels
    {
        /// <summary>The sizes offered, with the real size of the download in MB.</summary>
        internal static readonly (string Id, int Mb)[] Sizes = [("tiny", 75), ("base", 142), ("small", 466)];

        /// <summary>The code whisper has for an app language such as "de-DE".</summary>
        internal static string LanguageFor(string tag)
        {
            string two = tag.Split('-')[0].ToLowerInvariant();
            return two == "nb" ? "no" : two;
        }

        /// <summary>The model of a size for a spoken language. English has its own, which are more accurate
        /// than the ones for all languages. Those also serve "auto".</summary>
        internal static string FileFor(string size, string language) => "ggml-" + size + (language == "en" ? ".en" : "") + ".bin";

        /// <summary>The size a model file is of, whatever language it's for: the usual one when there is no file.</summary>
        internal static string SizeOf(string? file) => file?.Split('-', '.') is { Length: > 1 } parts ? parts[1] : "base";

        /// <summary>The installed model to use: the chosen size, or else the most accurate there is. Models for
        /// all languages know English too, but an English one writes nonsense for any other language, so
        /// it is never used for that. Null when there is none.</summary>
        internal static string? Choose(string size, string language, Func<string, bool> isInstalled)
        {
            foreach (string known in language == "en" ? new[] { "en", "auto" } : new[] { language })
                foreach (string one in new[] { size }.Concat(Sizes.OrderByDescending(s => s.Mb).Select(s => s.Id)))
                    if (isInstalled(FileFor(one, known))) return FileFor(one, known);
            return null;
        }

        /// <summary>A recording in parts of at most this length, so that a long one does not have to be in
        /// memory as a whole for whisper. Each ends at the quietest moment near its end, where a cut
        /// goes through no word.</summary>
        internal static List<(int From, int To)> Pieces(byte[] wav, int mostMs = 5 * 60_000, int searchMs = 30_000)
        {
            const int moment = 200;
            var pieces = new List<(int From, int To)>();
            int end = WavEdit.DurationMs(wav), from = 0;
            while (end - from > mostMs)
            {
                int to = from + mostMs;
                double least = double.MaxValue;
                for (int at = from + mostMs - searchMs; at + moment <= from + mostMs; at += moment / 2)
                {
                    int start = WavEdit.HeaderBytes + WavEdit.OffsetOf(wav, at), stop = WavEdit.HeaderBytes + WavEdit.OffsetOf(wav, at + moment);
                    double loud = 0;
                    for (int i = start; i + 1 < stop; i += 2) loud += Math.Abs((int)(short)(wav[i] | wav[i + 1] << 8));
                    if (loud < least) (least, to) = (loud, at + moment / 2);
                }
                pieces.Add((from, to));
                from = to;
            }
            if (end > from) pieces.Add((from, end));
            return pieces;
        }

        /// <summary>
        /// The SHA-256 of each offered model, as the whisper.cpp repo's LFS records publish them
        /// (read 2026-12-13). A download that does not match is thrown away, so a compromised or
        /// swapped file in the repo or on the way never becomes the dictation model.
        /// </summary>
        internal static string HashFor(string file) => file switch
        {
            "ggml-tiny.en.bin"  => "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f",
            "ggml-base.en.bin"  => "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002",
            "ggml-small.en.bin" => "c6138d6d58ecc8322097e0f987c32f1be8bb0a18532a3f88f734d1bbf9c41e5d",
            "ggml-tiny.bin"     => "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21",
            "ggml-base.bin"     => "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe",
            "ggml-small.bin"    => "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b",
            _ => throw new ArgumentException("Not an offered model: " + file, nameof(file)),
        };

        /// <summary>
        /// Download URL: whisper.cpp's own model repo, checked against <see cref="HashFor"/>.
        /// </summary>
        internal static string UrlFor(string file) =>
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + file + "?download=true";

        /// <summary>Streams a model to disk. Written to a .part file and moved into place only on full
        /// success, so an interrupted download can never leave a truncated model that would fail
        /// obscurely inside whisper months later.</summary>
        internal static void Receive(Stream source, long? expectedLength, string target, Action<long> progress,
            CancellationToken ct, string? expectedSha256 = null)
        {
            string part = target + ".part";
            try
            {
                using (var dst = File.Create(part))
                {
                    long got = 0;
                    CopyBody(source, dst, n => { got += n; progress(got); }, ct);
                    dst.Flush();
                    // A connection that drops ends the stream early without an error. Whisper would load the
                    // truncated file as if it were the model and then fail on every transcription.
                    if (expectedLength.HasValue && got != expectedLength.Value) throw new EndOfStreamException();
                }
                // The model's own published hash: a swapped or tampered file never takes the model's name.
                if (expectedSha256 != null && !HashMatches(part, expectedSha256))
                    throw new InvalidDataException("The downloaded model does not match its published hash.");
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

        /// <summary>Streams a response body to disk, reporting each block's size.</summary>
        internal static void CopyBody(Stream src, Stream dst, Action<int> received, CancellationToken ct)
        {
            var buf = new byte[81920];
            int n;
            // A read on a stalled connection never returns, and the token is only looked at between
            // reads, so Cancel closes the stream under it instead.
            using var closeOnCancel = ct.Register(src.Dispose);
            try
            {
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    dst.Write(buf, 0, n);
                    received(n);
                }
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(ct);
            }
        }

        internal static bool HashMatches(string path, string sha256)
        {
            using var stream = File.OpenRead(path);
            using var hasher = SHA256.Create();
            string actual = BitConverter.ToString(hasher.ComputeHash(stream)).Replace("-", "");
            return string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 16-bit PCM to the normalized float mono at 16kHz that whisper expects. Our own recordings
        /// are already 16kHz mono, so this is usually just a widening pass - but a recording made
        /// before the rate was fixed, or a stereo file, still has to arrive correctly, so channels
        /// are averaged and the rate is resampled if it differs.
        /// </summary>
        internal static float[]? Samples(byte[] wav)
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
