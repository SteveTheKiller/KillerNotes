using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>What has been heard so far. It is filled from the recorder's thread and looked at from the
    /// screen's. The Linux app records into it too.</summary>
    internal sealed class Take
    {
        private const int Part = WavEdit.SampleRate * 2 / 20;   // one bar of the waveform is 50 ms
        private readonly Lock _lock = new();
        private readonly MemoryStream _pcm = new();
        private readonly List<float> _peaks = [];
        private float _loudest;
        private int _inPart;

        internal void Add(byte[] heard)
        {
            lock (_lock)
            {
                _pcm.Write(heard);
                for (int at = 0; at + 1 < heard.Length; at += 2)
                {
                    _loudest = Math.Max(_loudest, Math.Abs((int)(short)(heard[at] | heard[at + 1] << 8)) / 32768f);
                    if ((_inPart += 2) < Part) continue;
                    _peaks.Add(_loudest);
                    (_loudest, _inPart) = (0, 0);
                }
            }
        }

        internal int Ms { get { lock (_lock) return (int)(_pcm.Length * 1000 / (WavEdit.SampleRate * 2)); } }

        internal float[] Peaks { get { lock (_lock) return [.. _peaks]; } }

        /// <summary>Null when it is too short to have anything in it.</summary>
        internal byte[]? ToWav()
        {
            lock (_lock) return _pcm.Length < WavEdit.SampleRate * 2 / 10 ? null : WavEdit.FromPcm(_pcm.ToArray());
        }
    }
}
