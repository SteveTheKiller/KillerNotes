using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace KillerFamily.Security;

/// <summary>How long a Wayland desktop has had no input, from its ext_idle_notifier_v1, which KDE and the wlroots desktops
/// have. It is asked over a connection of its own in Wayland's wire format, because Avalonia's may be an X11 one: every
/// message is an object's number, a word of size and opcode, then its arguments, all in 32-bit words.</summary>
internal sealed class WaylandIdle(TimeSpan after)
{
    // The numbers this side gives its objects, in the order they are made. The display is always 1.
    private const uint Display = 1, Registry = 2, Listed = 3, Seat = 4, Notifier = 5, Notification = 6;

    private volatile bool _telling;
    private volatile System.Diagnostics.Stopwatch? _idled;

    /// <summary>Null while no desktop is telling. It says nothing of the first moments, which count as none.</summary>
    internal TimeSpan? Idle => !_telling ? null : _idled is { } since ? after + since.Elapsed : TimeSpan.Zero;

    /// <summary>The desktop's socket, or null outside Wayland.</summary>
    internal static string? Socket()
    {
        string? name = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"), folder = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(name) ? null : Path.IsPathRooted(name) ? name : string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, name);
    }

    /// <summary>Listens until the desktop goes away, or returns at once if it can't tell.</summary>
    internal async Task Listen(string path)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path));
            using var stream = new NetworkStream(socket);
            await stream.WriteAsync((byte[])[.. Message(Display, 1, Word(Registry)), .. Message(Display, 0, Word(Listed))]);

            (uint Name, uint Version) seat = default, notifier = default;
            var head = new byte[8];
            while (true)
            {
                await stream.ReadExactlyAsync(head);
                uint id = Read(head, 0), size = Read(head, 4);
                var body = new byte[(size >> 16) - 8];
                await stream.ReadExactlyAsync(body);
                switch (id, size & 0xFFFF)
                {
                    case (Display, 0): return;   // an error, after which the desktop hangs up
                    case (Registry, 0):
                        int length = (int)Read(body, 4);
                        string name = Encoding.UTF8.GetString(body, 8, length - 1);
                        var global = (Read(body, 0), Read(body, body.Length - 4));
                        if (name == "wl_seat" && seat.Name == 0) seat = global;
                        else if (name == "ext_idle_notifier_v1") notifier = global;
                        break;
                    case (Listed, 0):
                        if (seat.Name == 0 || notifier.Name == 0) return;
                        // The second version can tell input alone, so a playing video doesn't count as someone being there.
                        uint version = Math.Min(notifier.Version, 2);
                        await stream.WriteAsync((byte[])
                        [
                            .. Message(Registry, 0, [.. Word(seat.Name), .. Text("wl_seat"), .. Word(1), .. Word(Seat)]),
                            .. Message(Registry, 0, [.. Word(notifier.Name), .. Text("ext_idle_notifier_v1"), .. Word(version), .. Word(Notifier)]),
                            .. Message(Notifier, version, [.. Word(Notification), .. Word((uint)after.TotalMilliseconds), .. Word(Seat)]),
                        ]);
                        _telling = true;
                        break;
                    case (Notification, 0): _idled = System.Diagnostics.Stopwatch.StartNew(); break;
                    case (Notification, 1): _idled = null; break;
                }
            }
        }
        catch (Exception e) when (e is SocketException or IOException or ArgumentException or OverflowException) { }
        finally { _telling = false; _idled = null; }
    }

    private static uint Read(byte[] from, int at) => BinaryPrimitives.ReadUInt32LittleEndian(from.AsSpan(at));
    private static byte[] Word(uint value) => BitConverter.GetBytes(value);
    private static byte[] Message(uint id, uint opcode, byte[] body) => [.. Word(id), .. Word((uint)(8 + body.Length) << 16 | opcode), .. body];

    // Its length with the closing zero, then the text padded with zeros to a whole word.
    private static byte[] Text(string text)
    {
        var padded = new byte[(text.Length + 4) & ~3];
        Encoding.UTF8.GetBytes(text, padded);
        return [.. Word((uint)text.Length + 1), .. padded];
    }
}
