using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>A device or a recovery code, as the server knows it.</summary>
    public sealed class SyncServerDevice
    {
        internal SyncServerDevice(byte[] number, bool isCode, DateTime seen, DateTime? leaves) { Number = number; IsCode = isCode; Seen = seen; Leaves = leaves; }
        /// <summary><see cref="SyncKeys.NumberOfDevice"/></summary>
        public byte[] Number { get; }
        public bool IsCode { get; }
        /// <summary>To the day. The server doesn't keep it more exactly.</summary>
        public DateTime Seen { get; }
        /// <summary>When a recovery code goes that somebody wants gone. <see cref="SyncServer.Stay"/> stops it.</summary>
        public DateTime? Leaves { get; }
    }

    /// <summary>What the server says about the whole copy.</summary>
    public sealed class SyncServerInfo
    {
        internal SyncServerInfo(long used, long limit, DateTime? ends, IReadOnlyList<SyncServerDevice> devices) { Used = used; Limit = limit; Ends = ends; Devices = devices; }
        public long Used { get; }
        /// <summary>How much fits right now. It's less than <see cref="Most"/> in a copy's first week, and as long as only one device uses it.</summary>
        public long Limit { get; }
        /// <summary>The most that the server ever gives one copy, the same number as in its own code. It doesn't send it.</summary>
        internal const long Most = 2_000_000_000;
        /// <summary>When everything there is deleted, because a device asked for it.</summary>
        public DateTime? Ends { get; }
        public IReadOnlyList<SyncServerDevice> Devices { get; }
    }

    /// <summary>What a server does that no other place can. The first device makes the copy there, and somebody decides how long it stays.</summary>
    public interface ISyncServer : ISyncPlace
    {
        /// <summary>
        /// Makes the copy with its first device, which is the one whose token this is, and its recovery code. It may be repeated.
        /// <see cref="SyncProblem.Full"/> says that the server takes no new ones right now, and <see cref="SyncProblem.TooMany"/> that this address made a few already.
        /// </summary>
        Task Make(byte[] device, byte[] code, byte[] pass, byte[] box, byte[] entry, CancellationToken stop);
        Task<SyncServerInfo> Info(CancellationToken stop);
        /// <summary>Deletes everything on the server: at once for a recovery code, and for a device after 7 days in which any other one can stop it.</summary>
        Task End(CancellationToken stop);
        /// <summary>Stops a recovery code from leaving, or the end of the whole copy if it's null.</summary>
        Task Stay(byte[]? code, CancellationToken stop);
        /// <summary>Where to knock when the app is closed. Null takes it back.</summary>
        Task Push(byte[]? address, CancellationToken stop);
    }

    /// <summary>
    /// Syncing over the server in KillerAccounts. It gets numbers, encrypted bytes and this device's token, and only over an
    /// encrypted connection. The calls are written down in sync-format.html. What goes wrong says only what kind of trouble it
    /// is, because the address has the copy's number in it.
    /// </summary>
    public sealed class SyncServer : ISyncServer, IDisposable
    {
        public static readonly Uri Home = new Uri("https://sync.killertools.net/");

        private const int MostInOne = 1024 * 1024, MostBack = 5 * 1024 * 1024, NumbersInOne = 1000;
        private const string Bytes = "application/octet-stream";
        private static readonly TimeSpan Short = TimeSpan.FromMinutes(1), Long = TimeSpan.FromMinutes(10), LongestBox = TimeSpan.FromMinutes(10);
        /// <summary>How long a wait lasts when nobody says anything, and how soon a line that broke is tried again.</summary>
        private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(15), Again = TimeSpan.FromSeconds(30);

        private readonly HttpClient _http;
        private readonly Uri _home;
        private readonly string? _copy, _token;

        /// <param name="copy"><see cref="SyncKeys.NumberOfCopy"/></param>
        /// <param name="token">The device's own 32 random bytes, or a recovery code's <see cref="SyncCode.Token"/>.</param>
        public SyncServer(byte[] copy, byte[] token, Uri? home = null) : this(copy, token, home, null) { }
        /// <summary>For a device that has only a code: the boxes, and nothing else.</summary>
        public static SyncServer ForBoxes(Uri? home = null) => new SyncServer(null, null, home, null);

        internal static SyncServer ForBoxes(Uri home, HttpMessageHandler handler) => new SyncServer(null, null, home, handler);
        internal SyncServer(byte[]? copy, byte[]? token, Uri? home, HttpMessageHandler? handler)
        {
            if (copy != null && copy.Length != 32 || token != null && token.Length != 32) throw new ArgumentException("A copy's number and a token have 32 bytes.");
            _home = home ?? Home; _copy = copy == null ? null : SyncBytes.ToHex(copy); _token = token == null ? null : SyncBytes.ToHex(token);
            if (_home.Scheme != "https" && !(_home.Scheme == "http" && _home.IsLoopback)) throw new ArgumentException("The server is only reached over an encrypted connection.");
#if NETFRAMEWORK
            // An app can start with only the encryption of .NET 4.0, which no server takes anymore. If nothing newer is chosen, this chooses it.
            var chosen = System.Net.ServicePointManager.SecurityProtocol;
            if (chosen != System.Net.SecurityProtocolType.SystemDefault && (chosen & (System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls13)) == 0)
                System.Net.ServicePointManager.SecurityProtocol = chosen | System.Net.SecurityProtocolType.Tls12;
#endif
            // It never goes where another server sends it, because the token would go with it.
            _http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, MaxConnectionsPerServer = 4 }) { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.ExpectContinue = false;
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KillerSync", "1"));   // Cloudflare can turn away whoever has none
        }

        public SyncWay Way => SyncWay.Server;
        public bool Ordered => true;

        // ---- items ----

        public Task<SyncFound> Fetch(byte[]? since, CancellationToken stop) => Ask("fetch", to => to.Bytes(since ?? Array.Empty<byte>()), from =>
        {
            bool lost = Yes(from), more = Yes(from); byte[] next = from.Bytes();
            return new SyncFound(List(from, 33, () => new SealedItem(from.Raw(32), from.Bytes())), next, more, lost);
        }, stop);

        public async Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop)
        {
            var stored = new List<bool>();
            for (int at = 0; at < items.Count;)
            {
                var some = new List<SealedItem>(); long size = 64;   // the mark and the numbers around it
                do { some.Add(items[at]); size += items[at++].Bytes.Length + 40; } while (at < items.Count && size + items[at].Bytes.Length + 40 <= MostInOne);
                stored.AddRange(await Ask("store", to => { to.Bytes(since ?? Array.Empty<byte>()); to.Number(some.Count); foreach (var i in some) { to.Raw(i.Number); to.Bytes(i.Bytes); } },
                    from => some.Select(_ => Yes(from)).ToArray(), stop).ConfigureAwait(false));
            }
            return stored;
        }

        public Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop) => Numbers("drop", items, _ => 0, stop);

        // ---- big files ----

        public Task<IReadOnlyList<SyncFileThere>> FilesThere(IReadOnlyList<byte[]> files, CancellationToken stop) =>
            Numbers("files", files, from => { int parts = Small(from); return new SyncFileThere(parts, List(from, 1, () => Small(from))); }, stop);
        public Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop) => Numbers("forget", files, _ => 0, stop);
        public Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop, Func<byte[], bool>? opens = null) => Send(HttpMethod.Get, Mine("part/" + SyncBytes.ToHex(file) + "/" + part), true, null, null, Long, stop);
        public Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop) => Send(HttpMethod.Put, Mine("part/" + SyncBytes.ToHex(file) + "/" + part + "/" + parts), true, bytes, null, Long, stop);

        // ---- the device list ----

        public async Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop)
        {
            var all = new List<SyncListStep>();
            while (true)
            {
                var some = await Ask("steps", to => to.Bytes(since ?? Array.Empty<byte>()), from => List(from, 3, () => { var arrived = Moment(from); byte[] next = from.Bytes(); return new SyncListStep(from.Bytes(), arrived, next); }), stop).ConfigureAwait(false);
                if (some.Length == 0) return all;
                all.AddRange(some); byte[] mark = some[some.Length - 1].Next!;
                if (since != null && SyncBytes.Compare(since, mark) == 0) throw new SyncPlaceException(SyncProblem.Damaged);
                since = mark;
            }
        }
        public Task AddStep(byte[] step, CancellationToken stop) => Tell("step", to => to.Bytes(step), stop);

        // ---- who may come in ----

        public Task Make(byte[] device, byte[] code, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) =>
            Tell("make", to => { to.Raw(device); to.Raw(code); to.Raw(pass); to.Raw(box); to.Bytes(entry); }, stop);
        public Task Admit(byte[] device, byte[] pass, CancellationToken stop) => Tell("admit", to => { to.Raw(device); to.Raw(pass); }, stop);
        public Task LockOut(byte[] device, CancellationToken stop) => Tell("out", to => to.Raw(device), stop);
        /// <summary>With a recovery code's own token the new one has all rights at once. With a device's it gets them after 7 days.</summary>
        public Task Paper(byte[] device, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) =>
            Tell("paper", to => { to.Raw(device); to.Raw(pass); to.Raw(box); to.Bytes(entry); }, stop);

        // ---- what only the server has ----

        public Task<SyncServerInfo> Info(CancellationToken stop) => Ask("info", _ => { }, from =>
        {
            long used = from.Number(), limit = from.Number(); var ends = Maybe(from);
            return new SyncServerInfo(used, limit, ends, List(from, 35, () => new SyncServerDevice(from.Raw(32), Yes(from), Moment(from), Maybe(from))));
        }, stop);
        public Task End(CancellationToken stop) => Tell("end", _ => { }, stop);
        public Task Stay(byte[]? code, CancellationToken stop) => Tell("stay", to => to.Bytes(code ?? Array.Empty<byte>()), stop);
        public Task Push(byte[]? address, CancellationToken stop) => Tell("push", to => to.Bytes(address ?? Array.Empty<byte>()), stop);

        // ---- boxes: whoever pairs has no token yet, so none is ever sent ----

        public Task<byte[]?> ReadBox(byte[] number, CancellationToken stop, Func<byte[], bool>? opens = null) => Send(HttpMethod.Get, "box/" + SyncBytes.ToHex(number), false, null, null, Short, stop);
        public Task WriteBox(byte[] number, byte[]? bytes, TimeSpan keep, CancellationToken stop) => bytes == null
            ? Send(HttpMethod.Delete, "box/" + SyncBytes.ToHex(number), false, null, null, Short, stop)
            : Send(HttpMethod.Put, "box/" + SyncBytes.ToHex(number), false, bytes, (int)Math.Max(1, Math.Min(keep.TotalSeconds, LongestBox.TotalSeconds)), Short, stop);

        // ---- calls ----

        private string Mine(string call) => _copy != null && _token != null ? _copy + "/" + call : throw new InvalidOperationException("Without a token there are only boxes.");
        private Task Tell(string call, Action<MemoryStream> write, CancellationToken stop) => Ask(call, write, _ => 0, stop);

        private async Task<T> Ask<T>(string call, Action<MemoryStream> write, Func<SyncReader, T> read, CancellationToken stop)
        {
            var to = new MemoryStream(); write(to);
            byte[] answer = await Send(HttpMethod.Post, Mine(call), true, to.ToArray(), null, Short, stop).ConfigureAwait(false) ?? throw new SyncPlaceException(SyncProblem.Damaged);
            var from = new SyncReader(answer);
            try { var said = read(from); return from.Left == 0 ? said : throw new SyncPlaceException(SyncProblem.Damaged); }
            catch (SyncFormatException) { throw new SyncPlaceException(SyncProblem.Damaged); }
        }

        /// <summary>One answer for each number, in several messages if they are many.</summary>
        private async Task<IReadOnlyList<T>> Numbers<T>(string call, IReadOnlyList<byte[]> numbers, Func<SyncReader, T> read, CancellationToken stop)
        {
            var all = new List<T>();
            for (int at = 0; at < numbers.Count; at += NumbersInOne)
            {
                var some = numbers.Skip(at).Take(NumbersInOne).ToArray();
                all.AddRange(await Ask(call, to => { to.Number(some.Length); foreach (byte[] n in some) to.Raw(n); }, from => some.Select(_ => read(from)).ToArray(), stop).ConfigureAwait(false));
            }
            return all;
        }

        /// <summary>The answer's bytes, or null for the server's "nothing there".</summary>
        private async Task<byte[]?> Send(HttpMethod method, string path, bool token, byte[]? body, int? seconds, TimeSpan most, CancellationToken stop)
        {
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop); time.CancelAfter(most);
            try
            {
                using var request = new HttpRequestMessage(method, new Uri(_home, "v1/" + path));
                if (token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
                if (seconds != null) request.Headers.Add("x-seconds", seconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (body != null) { request.Content = new ByteArrayContent(body); request.Content.Headers.ContentType = new MediaTypeHeaderValue(Bytes); }
                using var answer = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, time.Token).ConfigureAwait(false);
                int status = (int)answer.StatusCode;
                if (status == 204) return null;
                // A hotel's sign-in page or one of Cloudflare's own also has a status, and must not say that everything was deleted.
                if (answer.Content?.Headers.ContentType?.MediaType != Bytes) throw new SyncPlaceException(SyncProblem.Unreachable);
                if (status != 200) throw new SyncPlaceException(status == 429 && path.EndsWith("/make", StringComparison.Ordinal) ? SyncProblem.TooMany : ProblemOf(status));
                return await Read(answer.Content, time.Token).ConfigureAwait(false);
            }
            catch (SyncPlaceException) { throw; }
            catch (Exception) when (stop.IsCancellationRequested) { throw new OperationCanceledException(stop); }
            catch (Exception) { throw new SyncPlaceException(SyncProblem.Unreachable); }   // without the original, which names the address
        }

        private static SyncProblem ProblemOf(int status) => status switch
        {
            401 => SyncProblem.LockedOut, 404 => SyncProblem.Gone, 507 => SyncProblem.Full, 426 => SyncProblem.Newer,
            400 => SyncProblem.Damaged, 413 => SyncProblem.Damaged, _ => SyncProblem.Unreachable,
        };

        private static async Task<byte[]> Read(HttpContent content, CancellationToken stop)
        {
            using var from = await content.ReadAsStreamAsync().ConfigureAwait(false);
            // On .NET Framework a read that hangs doesn't look at the token, but it ends when its stream does.
            using var end = stop.Register(from.Dispose);
            var all = new MemoryStream(); var some = new byte[64 * 1024];
            for (int n; (n = await from.ReadAsync(some, 0, some.Length, stop).ConfigureAwait(false)) > 0;)
            {
                all.Write(some, 0, n);
                if (all.Length > MostBack) throw new SyncPlaceException(SyncProblem.Damaged);
            }
            return all.ToArray();
        }

        private static bool Yes(SyncReader from) => from.Number() switch { 0 => false, 1 => true, _ => throw SyncReader.Damaged() };
        private static int Small(SyncReader from) => from.Number() is var n && n < 10_000 ? (int)n : throw SyncReader.Damaged();
        private static T[] List<T>(SyncReader from, int each, Func<T> read) { var all = new T[from.Many(each)]; for (int i = 0; i < all.Length; i++) all[i] = read(); return all; }
        private static readonly DateTime Start = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static DateTime Moment(SyncReader from) => from.Number() is var ms && ms < 200_000_000_000_000 ? Start.AddTicks(ms * TimeSpan.TicksPerMillisecond) : throw SyncReader.Damaged();
        private static DateTime? Maybe(SyncReader from) => Moment(from) is var at && at > Start ? at : null;

        // ---- live ----

        private readonly byte[] _said = new byte[16];
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        private ClientWebSocket? _line;
        private Task<WebSocketReceiveResult>? _next;
        private DateTime _tried = DateTime.MinValue;

        /// <summary>
        /// Keeps one line open from the first time on, also between two waits, so nothing is missed. After every time it had to
        /// connect it comes back at once, because something may have changed before. Only one wait at a time.
        /// </summary>
        public async Task Wait(CancellationToken stop)
        {
            if (_line?.State != WebSocketState.Open || _next == null) { await Connect(stop).ConfigureAwait(false); return; }
            if (await Within(_next, Quiet, stop).ConfigureAwait(false) && Heard(_next))
                // Whoever types says it many times. All that comes right after it is the same news.
                for (int i = 0; i < 10 && await Within(_next!, TimeSpan.FromMilliseconds(200), stop).ConfigureAwait(false) && Heard(_next!); i++) { }
        }

        private async Task Connect(CancellationToken stop)
        {
            HangUp();
            // A line that breaks again and again isn't tried all the time. The clock may have been set back.
            var since = DateTime.UtcNow - _tried; if (since >= TimeSpan.Zero && since < Again) await Task.Delay(Again - since, stop).ConfigureAwait(false);
            _tried = DateTime.UtcNow;
            var line = new ClientWebSocket();
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop); time.CancelAfter(Short);
            try
            {
                line.Options.SetRequestHeader("Authorization", "Bearer " + _token);
                await line.ConnectAsync(new UriBuilder(new Uri(_home, "v1/" + Mine("live"))) { Scheme = _home.Scheme == "https" ? "wss" : "ws" }.Uri, time.Token).ConfigureAwait(false);
                _line = line; _next = Listen(line);
            }
            catch (InvalidOperationException) when (_token == null) { line.Dispose(); throw; }
            catch (Exception)
            {
                line.Dispose();
                stop.ThrowIfCancellationRequested();
                // Whoever asks next is told what the trouble is.
            }
        }

        private Task<WebSocketReceiveResult> Listen(ClientWebSocket line) => line.ReceiveAsync(new ArraySegment<byte>(_said), _closed.Token);

        private static async Task<bool> Within(Task task, TimeSpan most, CancellationToken stop)
        {
            if (task.IsCompleted) return true;
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
            await Task.WhenAny(task, Task.Delay(most, time.Token)).ConfigureAwait(false);
            time.Cancel();
            if (!task.IsCompleted) stop.ThrowIfCancellationRequested();
            return task.IsCompleted;
        }

        /// <summary>False if the line is closed. Then the next wait connects again.</summary>
        private bool Heard(Task<WebSocketReceiveResult> said)
        {
            var line = _line!;
            if (said.Status == TaskStatus.RanToCompletion && said.Result.MessageType != WebSocketMessageType.Close && line.State == WebSocketState.Open) { _next = Listen(line); return true; }
            _ = said.Exception;
            int code = (int)(line.CloseStatus ?? 0);
            HangUp();
            if (code == 4001) throw new SyncPlaceException(SyncProblem.LockedOut);
            if (code == 4004) throw new SyncPlaceException(SyncProblem.Gone);
            return false;
        }

        private void HangUp() { _line?.Dispose(); _line = null; _next = null; }

        public void Dispose() { _closed.Cancel(); HangUp(); _http.Dispose(); }
    }
}
