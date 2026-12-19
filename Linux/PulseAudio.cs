using System.Runtime.InteropServices;

namespace KillerNotes.Services;

/// <summary>What a recording is read from.</summary>
internal interface IMicrophone : IDisposable
{
    /// <summary>Fills the array, and waits until it is full. Null when it worked, or else the reason.</summary>
    string? Read(byte[] data);

    /// <summary>How long it takes from the microphone to here.</summary>
    double DelayMs { get; }
}

/// <summary>A stream of 16-bit samples to the speaker or from the microphone, through PulseAudio's simple API. PipeWire
/// answers the same calls, so this works on every desktop. Each call waits until it is done, so a stream belongs to
/// a thread of its own.</summary>
internal sealed class PulseAudio : IMicrophone
{
    private nint _stream;

    private PulseAudio(nint stream) => _stream = stream;

    /// <summary>Null with the reason when there is no sound server, or no such device.</summary>
    internal static PulseAudio? Open(bool records, int rate, int channels, int latencyMs, out string? problem)
    {
        var format = new SampleFormat { Format = 3, Rate = (uint)rate, Channels = (byte)channels };   // PA_SAMPLE_S16LE
        uint part = (uint)(rate * channels * 2 * latencyMs / 1000);
        var sizes = new BufferSizes { Most = uint.MaxValue, Target = records ? uint.MaxValue : part, Before = uint.MaxValue, Least = uint.MaxValue, Fragment = records ? part : uint.MaxValue };
        try
        {
            nint stream = pa_simple_new(null, "KillerNotes", records ? 2 : 1, null, records ? "Dictation" : "Recording", format, 0, sizes, out int error);
            problem = stream == 0 ? Text(error) : null;
            return stream == 0 ? null : new(stream);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            problem = ex.Message;
            return null;
        }
    }

    /// <summary>Null when it worked, or else the reason.</summary>
    internal string? Write(byte[] data, int from, int count) => Done(pa_simple_write(_stream, in data[from], (nuint)count, out int error), error);
    public string? Read(byte[] data) => Done(pa_simple_read(_stream, out data[0], (nuint)data.Length, out int error), error);

    /// <summary>Waits until everything written has been heard.</summary>
    internal void Drain() => pa_simple_drain(_stream, out _);

    /// <summary>Drops what was written and not heard yet.</summary>
    internal void Flush() => pa_simple_flush(_stream, out _);

    /// <summary>How long it takes from here to the speaker, or from the microphone to here.</summary>
    public double DelayMs
    {
        get
        {
            ulong delay = pa_simple_get_latency(_stream, out _);
            return delay == ulong.MaxValue ? 0 : delay / 1000.0;
        }
    }

    public void Dispose()
    {
        if (_stream != 0) pa_simple_free(_stream);
        _stream = 0;
    }

    private static string? Done(int result, int error) => result < 0 ? Text(error) : null;
    private static string Text(int error) => Marshal.PtrToStringUTF8(pa_strerror(error)) ?? "PulseAudio error " + error;

    [StructLayout(LayoutKind.Sequential)]
    private struct SampleFormat { internal int Format; internal uint Rate; internal byte Channels; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferSizes { internal uint Most, Target, Before, Least, Fragment; }

    private const string Simple = "libpulse-simple.so.0";

    [DllImport(Simple)]
    private static extern nint pa_simple_new([MarshalAs(UnmanagedType.LPUTF8Str)] string? server, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int direction,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? device, [MarshalAs(UnmanagedType.LPUTF8Str)] string stream, in SampleFormat format, nint map, in BufferSizes sizes, out int error);
    [DllImport(Simple)] private static extern int pa_simple_write(nint stream, in byte data, nuint bytes, out int error);
    [DllImport(Simple)] private static extern int pa_simple_read(nint stream, out byte data, nuint bytes, out int error);
    [DllImport(Simple)] private static extern int pa_simple_drain(nint stream, out int error);
    [DllImport(Simple)] private static extern int pa_simple_flush(nint stream, out int error);
    [DllImport(Simple)] private static extern ulong pa_simple_get_latency(nint stream, out int error);
    [DllImport(Simple)] private static extern void pa_simple_free(nint stream);
    [DllImport("libpulse.so.0")] private static extern nint pa_strerror(int error);
}
