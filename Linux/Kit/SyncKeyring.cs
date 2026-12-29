using Tmds.DBus.Protocol;

namespace KillerFamily.Sync;

/// <summary>
/// The desktop's key ring (GNOME's, KDE's wallet, or another one behind org.freedesktop.secrets) with a key for the app. What the
/// app wants to keep lies in its own files, sealed with that key (<see cref="SyncKeySeal"/>). Each key has a number, and none is ever
/// replaced, so what was sealed with an older one can still be opened.
///
/// It may ask the person to unlock it, and that takes as long as it takes, so never call this on the window's thread. If they say
/// no, it doesn't ask again before <see cref="Again"/>. The key goes only over the person's own session bus.
/// </summary>
/// <param name="app">What the person reads in the key ring's own list.</param>
public sealed class SyncKeyring(string app)
{
    private const string Bus = "org.freedesktop.secrets", Root = "/org/freedesktop/secrets", None = "/";
    private const string Service = "org.freedesktop.Secret.Service", Collection = "org.freedesktop.Secret.Collection", Item = "org.freedesktop.Secret.Item", Prompt = "org.freedesktop.Secret.Prompt";
    private const string NumberName = "number";

    private readonly object _one = new();
    private readonly Dictionary<string, SyncRingKey> _known = [];
    private SyncRingKey? _new;
    private volatile bool _no;

    /// <summary>Somebody wants to be asked again. From any thread.</summary>
    public void Again() => _no = false;

    /// <summary>For <see cref="SyncKeySeal"/>.</summary>
    public SyncRingKey? Find(byte[]? number)
    {
        lock (_one)
        {
            if ((number == null ? _new : _known.GetValueOrDefault(Convert.ToHexStringLower(number))) is { } found) return found;
            if (_no) throw new SyncSecretsException("The key ring wasn't unlocked.");
            try
            {
                var key = Task.Run(() => Ask(number)).GetAwaiter().GetResult();
                if (key != null) _known[Convert.ToHexStringLower(key.Number)] = key;
                _new ??= key;   // one that was loaded is good for saving too, without another question
                return key;
            }
            catch (SyncSecretsException) { _no = true; throw; }
            catch (Exception ex) { throw new SyncSecretsException("The key ring doesn't answer.", ex); }
        }
    }

    private async Task<SyncRingKey?> Ask(byte[]? number)
    {
        if (DBusAddress.Session is not { } address) return null;
        using var bus = new DBusConnection(address);
        try { await bus.ConnectAsync(); }
        catch (DBusConnectFailedException) { return null; }
        ObjectPath session;
        try { session = await OpenSession(bus); }
        catch (DBusErrorReplyException ex) when (IsMissing(ex.ErrorName)) { return null; }

        foreach (var item in await Search(bus, number))
            if (await KeyOf(bus, item, session) is { } key && (number == null || key.Number.AsSpan().SequenceEqual(number))) return key;
        return number == null ? await Make(bus, session) : null;
    }

    /// <summary>Nobody on this desktop has a key ring, and nobody can start one.</summary>
    private static bool IsMissing(string? error) => error is "org.freedesktop.DBus.Error.ServiceUnknown" or "org.freedesktop.DBus.Error.NameHasNoOwner" or "org.freedesktop.DBus.Error.Spawn.ServiceNotFound" or "org.freedesktop.DBus.Error.Spawn.ServiceNotValid";

    private Dictionary<string, string> Marks(byte[]? number)
    {
        var marks = new Dictionary<string, string> { ["application"] = app, ["purpose"] = "sync" };
        if (number != null) marks[NumberName] = Convert.ToHexStringLower(number);
        return marks;
    }

    private delegate void Body(ref MessageWriter to);

    // The writer can't be kept across an await.
    private static MessageBuffer Call(DBusConnection bus, string path, string on, string member, string? signature, Body? body = null)
    {
        var to = bus.GetMessageWriter();
        try
        {
            to.WriteMethodCallHeader(Bus, path, on, member, signature, MessageFlags.None);
            body?.Invoke(ref to);
            return to.CreateMessage();
        }
        finally { to.Dispose(); }
    }

    private static Task<ObjectPath> OpenSession(DBusConnection bus) =>
        bus.CallMethodAsync(Call(bus, Root, Service, "OpenSession", "sv", (ref MessageWriter to) => { to.WriteString("plain"); to.WriteVariantString(""); }),
            static (message, _) => { var from = message.GetBodyReader(); from.ReadVariantValue(); return from.ReadObjectPath(); }, null);

    /// <summary>The app's keys. If some are locked, the person may be asked to unlock them.</summary>
    private async Task<IReadOnlyList<ObjectPath>> Search(DBusConnection bus, byte[]? number)
    {
        var (open, locked) = await bus.CallMethodAsync(Call(bus, Root, Service, "SearchItems", "a{ss}", (ref MessageWriter to) =>
        {
            var start = to.WriteDictionaryStart();
            foreach (var (name, value) in Marks(number)) { to.WriteDictionaryEntryStart(); to.WriteString(name); to.WriteString(value); }
            to.WriteDictionaryEnd(start);
        }), static (message, _) => { var from = message.GetBodyReader(); return (from.ReadArrayOfObjectPath(), from.ReadArrayOfObjectPath()); }, null);
        return locked.Length == 0 || number == null && open.Length > 0 ? open : [.. open, .. await Unlock(bus, locked)];
    }

    private static async Task<ObjectPath[]> Unlock(DBusConnection bus, ObjectPath[] what)
    {
        var (open, prompt) = await bus.CallMethodAsync(Call(bus, Root, Service, "Unlock", "ao", (ref MessageWriter to) => to.WriteArray(what)),
            static (message, _) => { var from = message.GetBodyReader(); return (from.ReadArrayOfObjectPath(), from.ReadObjectPath()); }, null);
        if (prompt.ToString() == None) return open;
        var answer = await Answer(bus, prompt);
        return answer.Type == VariantValueType.Array ? [.. open, .. answer.GetArray<ObjectPath>()] : open;
    }

    /// <summary>The key ring shows its own window, and this waits for what the person does there.</summary>
    private static async Task<VariantValue> Answer(DBusConnection bus, ObjectPath prompt)
    {
        var done = new TaskCompletionSource<VariantValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = prompt.ToString(), Interface = Prompt, Member = "Completed" },
            static (message, _) => { var from = message.GetBodyReader(); return (Dismissed: from.ReadBool(), Result: from.ReadVariantValue()); },
            heard =>
            {
                if (!heard.HasValue) done.TrySetException(new SyncSecretsException("The key ring is gone."));
                else if (heard.Value.Dismissed) done.TrySetException(new SyncSecretsException("The key ring wasn't unlocked."));
                else done.TrySetResult(heard.Value.Result);
            }, emitOnCapturedContext: false);
        await bus.CallMethodAsync(Call(bus, prompt.ToString(), Prompt, "Prompt", "s", (ref MessageWriter to) => to.WriteString("")));
        return await done.Task;
    }

    /// <summary>Null for one that isn't ours after all.</summary>
    private static async Task<SyncRingKey?> KeyOf(DBusConnection bus, ObjectPath item, ObjectPath session)
    {
        var marks = await bus.CallMethodAsync(Call(bus, item.ToString(), "org.freedesktop.DBus.Properties", "Get", "ss", (ref MessageWriter to) => { to.WriteString(Item); to.WriteString("Attributes"); }),
            static (message, _) => message.GetBodyReader().ReadVariantValue().GetDictionary<string, string>(), null);
        if (!marks.TryGetValue(NumberName, out var number) || number.Length != 32 || !number.All(char.IsAsciiHexDigit)) return null;
        byte[] key = await bus.CallMethodAsync(Call(bus, item.ToString(), Item, "GetSecret", "o", (ref MessageWriter to) => to.WriteObjectPath(session)),
            static (message, _) => { var from = message.GetBodyReader(); from.AlignStruct(); from.ReadObjectPath(); from.ReadArrayOfByte(); return from.ReadArrayOfByte(); }, null);
        return key.Length == 32 ? new SyncRingKey(Convert.FromHexString(number), key) : null;
    }

    /// <summary>A new key, in the key ring that the desktop uses by default. If there's none yet, the desktop makes one.</summary>
    private async Task<SyncRingKey> Make(DBusConnection bus, ObjectPath session)
    {
        var ring = await bus.CallMethodAsync(Call(bus, Root, Service, "ReadAlias", "s", (ref MessageWriter to) => to.WriteString("default")), static (message, _) => message.GetBodyReader().ReadObjectPath(), null);
        if (ring.ToString() == None)
        {
            var (made, prompt) = await bus.CallMethodAsync(Call(bus, Root, Service, "CreateCollection", "a{sv}s", (ref MessageWriter to) =>
            {
                to.WriteDictionary(new Dictionary<string, VariantValue> { [Collection + ".Label"] = VariantValue.String("Login") });
                to.WriteString("default");
            }), static (message, _) => { var from = message.GetBodyReader(); return (from.ReadObjectPath(), from.ReadObjectPath()); }, null);
            ring = prompt.ToString() == None ? made : (await Answer(bus, prompt)).GetObjectPath();
        }
        await Unlock(bus, [ring]);

        byte[] number = SyncCrypto.Random(SyncRingKey.Size), key = SyncCrypto.Random(32);
        var marks = new Dict<string, string>();
        foreach (var (name, value) in Marks(number)) marks[name] = value;
        var (item, last) = await bus.CallMethodAsync(Call(bus, ring.ToString(), Collection, "CreateItem", "a{sv}(oayays)b", (ref MessageWriter to) =>
        {
            to.WriteDictionary(new Dictionary<string, VariantValue> { [Item + ".Label"] = VariantValue.String(app + " sync"), [Item + ".Attributes"] = marks.AsVariantValue() });
            to.WriteStructureStart();
            to.WriteObjectPath(session);
            to.WriteArray(Array.Empty<byte>());
            to.WriteArray(key);
            to.WriteString("application/octet-stream");
            to.WriteBool(false);   // never replaces one
        }), static (message, _) => { var from = message.GetBodyReader(); return (from.ReadObjectPath(), from.ReadObjectPath()); }, null);
        if (last.ToString() != None) item = (await Answer(bus, last)).GetObjectPath();

        // Only what comes back out may be used for sealing, or the files would be worth nothing after a restart.
        return await KeyOf(bus, item, session) is { } kept && kept.Key.AsSpan().SequenceEqual(key) ? kept : throw new SyncSecretsException("The key ring didn't keep the key.");
    }
}
