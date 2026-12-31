using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.Runtime;
using Android.Views;
using KillerNotes.Screens;
using KillerNotes.Services;

namespace KillerNotes.Phone
{
    /// <summary>Android's microphone and speaker. Nothing here is ever written to a file.</summary>
    internal sealed class Sound(Activity activity) : ISound
    {
        private const int AskedFor = 7301;
        private const int MostPcm = 160 * 1024 * 1024;   // well over an hour as the app records it

        private TaskCompletionSource<bool>? _asking;
        private AudioRecord? _microphone;
        private Thread? _listening;
        private volatile bool _listens;

        // ---- Recording ----

        public Task<bool> MayRecord()
        {
            if (activity.CheckSelfPermission(Manifest.Permission.RecordAudio) == Permission.Granted) return Task.FromResult(true);
            if (_asking != null) return _asking.Task;
            _asking = new();
            activity.RequestPermissions([Manifest.Permission.RecordAudio], AskedFor);
            return _asking.Task;
        }

        /// <summary>The person has answered. An empty answer means the question went away by itself.</summary>
        internal void Answered(int question, Permission[] answers)
        {
            if (question != AskedFor) return;
            var asking = _asking;
            _asking = null;
            asking?.TrySetResult(answers is [Permission.Granted, ..]);
        }

        public bool IsRecording => _listens;

        public bool Record(Action<byte[]> heard)
        {
            StopRecording();
            int least = AudioRecord.GetMinBufferSize(WavEdit.SampleRate, ChannelIn.Mono, Encoding.Pcm16bit);
            if (least <= 0) return false;
            var microphone = new AudioRecord(AudioSource.Mic, WavEdit.SampleRate, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(least * 2, WavEdit.SampleRate));
            if (microphone.State != State.Initialized) { microphone.Release(); return false; }
            microphone.StartRecording();
            if (microphone.RecordingState != RecordState.Recording) { microphone.Release(); return false; }

            (_microphone, _listens) = (microphone, true);
            // The phone would turn its screen off in the middle of a longer sentence, and that ends a recording.
            activity.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            _listening = new Thread(() =>
            {
                var part = new byte[WavEdit.SampleRate * 2 / 20];
                try
                {
                    while (_listens)
                    {
                        int count = microphone.Read(part, 0, part.Length);
                        if (count < 0) break;   // the microphone is gone
                        if (count > 0) heard(part[..count]);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("KillerNotes", ex.ToString()); }
                _listens = false;
            }) { IsBackground = true, Name = "Microphone" };
            _listening.Start();
            return true;
        }

        public void StopRecording()
        {
            if (_microphone is not { } microphone) return;
            _listens = false;
            _listening?.Join(1000);   // at most the 50 ms that are still being read
            try { microphone.Stop(); } catch (Java.Lang.IllegalStateException) { }
            microphone.Release();
            (_microphone, _listening) = (null, null);
            activity.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
        }

        // ---- Playing ----

        public IPlaying? Play(byte[] wav, int fromMs)
        {
            var player = new MediaPlayer();
            try
            {
                player.SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Speech)!.Build());
                player.SetDataSource(new InMemory(wav));
                player.Prepare();
                if (fromMs > 0) player.SeekTo(fromMs);
                var playing = new Playing(activity, player);
                player.Start();
                return playing;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Android.Util.Log.Error("KillerNotes", ex.ToString());
                player.Release();
                return null;
            }
        }

        private sealed class InMemory(byte[] all) : MediaDataSource
        {
            public override long Size => all.Length;

            public override int ReadAt(long position, byte[]? buffer, int offset, int size)
            {
                if (position >= all.Length || buffer == null) return -1;
                int count = (int)Math.Min(size, all.Length - position);
                Buffer.BlockCopy(all, (int)position, buffer, offset, count);
                return count;
            }

            public override void Close() { }
        }

        private sealed class Playing : IPlaying
        {
            private readonly AudioManager? _others;
            private readonly AudioFocusRequestClass? _focus;
            private readonly MediaPlayer _player;
            private bool _isStopped;

            internal Playing(Activity activity, MediaPlayer player)
            {
                _player = player;
                player.Completion += (_, _) => IsDone = true;
                player.Error += (_, e) => { IsDone = true; e.Handled = true; };
                // Music waits until this is over.
                _others = (AudioManager?)activity.GetSystemService(Context.AudioService);
                if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
                _focus = new AudioFocusRequestClass.Builder(AudioFocus.GainTransient).Build();
                if (_focus != null) _others?.RequestAudioFocus(_focus);
            }

            public int PositionMs => _isStopped ? 0 : _player.CurrentPosition;
            public bool IsDone { get; private set; }

            public void Stop()
            {
                if (_isStopped) return;
                _isStopped = true;
                _player.Release();
                if (OperatingSystem.IsAndroidVersionAtLeast(26) && _focus != null) _others?.AbandonAudioFocusRequest(_focus);
            }
        }

        // ---- Recordings from Windows ----

        public byte[]? ToWav(byte[] flac)
        {
            using var file = new MediaExtractor();
            file.SetDataSource(new InMemory(flac));
            if (file.TrackCount == 0 || file.GetTrackFormat(0) is not { } format || format.GetString(MediaFormat.KeyMime) is not { } kind) return null;
            file.SelectTrack(0);
            int rate = format.GetInteger(MediaFormat.KeySampleRate), channels = format.GetInteger(MediaFormat.KeyChannelCount);
            using var codec = MediaCodec.CreateDecoderByType(kind);
            // An hour is 115 MB, so it is written right where it stays, behind the start of the WAV.
            long expected = format.ContainsKey(MediaFormat.KeyDuration) ? (long)Math.Round(format.GetLong(MediaFormat.KeyDuration) * (double)rate / 1_000_000) * channels * 2 : 0;
            var wav = new MemoryStream(WavEdit.HeaderBytes + (int)Math.Clamp(expected, 0, MostPcm));
            wav.Write(new byte[WavEdit.HeaderBytes]);
            try
            {
                codec.Configure(format, null, null, MediaCodecConfigFlags.None);
                codec.Start();
                using var about = new MediaCodec.BufferInfo();
                bool isFed = false;
                for (int idle = 0; idle < 500;)
                {
                    if (!isFed && codec.DequeueInputBuffer(10_000) is >= 0 and int into)
                    {
                        int count = file.ReadSampleData(codec.GetInputBuffer(into)!, 0);
                        isFed = count < 0;
                        codec.QueueInputBuffer(into, 0, Math.Max(0, count), isFed ? 0 : file.SampleTime, isFed ? MediaCodecBufferFlags.EndOfStream : MediaCodecBufferFlags.None);
                        if (!isFed) file.Advance();
                    }
                    int from = codec.DequeueOutputBuffer(about, 10_000);
                    if (from == (int)MediaCodecInfoState.OutputFormatChanged && codec.OutputFormat is { } now)
                    {
                        (rate, channels) = (now.GetInteger(MediaFormat.KeySampleRate), now.GetInteger(MediaFormat.KeyChannelCount));
                        // Some phones decode deeper recordings to other kinds of samples than the app works with.
                        if (now.ContainsKey(MediaFormat.KeyPcmEncoding) && now.GetInteger(MediaFormat.KeyPcmEncoding) != (int)Encoding.Pcm16bit) return null;
                    }
                    if (from < 0) { idle++; continue; }
                    idle = 0;
                    if (about.Size > 0)
                    {
                        var part = new byte[about.Size];
                        var buffer = codec.GetOutputBuffer(from)!;
                        buffer.Position(about.Offset);
                        buffer.Get(part, 0, part.Length);
                        wav.Write(part);
                        // A few bytes can claim to be hours of sound.
                        if (wav.Length > MostPcm) return null;
                    }
                    codec.ReleaseOutputBuffer(from, false);
                    if (about.Flags.HasFlag(MediaCodecBufferFlags.EndOfStream)) return Whole();
                }
                return null;

                byte[] Whole()
                {
                    var whole = wav.Length == wav.Capacity ? wav.GetBuffer() : wav.ToArray();
                    WavEdit.FromPcm([], rate, channels).CopyTo(whole, 0);
                    BitConverter.GetBytes(whole.Length - 8).CopyTo(whole, 4);
                    BitConverter.GetBytes(whole.Length - WavEdit.HeaderBytes).CopyTo(whole, WavEdit.HeaderBytes - 4);
                    return whole;
                }
            }
            finally
            {
                codec.Release();
                file.Release();
            }
        }
    }
}
