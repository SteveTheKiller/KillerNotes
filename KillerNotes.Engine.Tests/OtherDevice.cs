using System.Text;
using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// The notepad that is open here syncs with one other device, over a pretend server. That one has no notepad, because only
    /// one can be open: it reads what lies on the server and puts its own changes there. The app finds its keys and the way to
    /// the server where a real one does (<see cref="EngineHost"/>). Everything is called on the notepad's thread.
    /// </summary>
    internal sealed class OtherDevice : IDisposable
    {
        private const string Here = "pc", There = "phone";
        private readonly PretendDevices.Place _server = new();
        private readonly SyncKeys _keys = SyncKeys.Make();

        internal PretendDevices.Secrets Secrets { get; } = PretendDevices.SecretsOf(Here);
        /// <summary>How often the app here asked for its ways, which it does once for every loop.</summary>
        internal int Loops;

        internal OtherDevice()
        {
            if (!NoteStore.HasSyncIds) NoteStore.CreateSyncIds();
            var me = SyncSelf.Load(Secrets, PretendDevices.IdOf(Here)) ?? throw new InvalidOperationException("The device has no keys.");
            if (!PretendDevices.Now(SyncLoop.Begin(new NoteStore.SyncedNotepad(), me, PretendDevices.Everybody, _keys, SyncWay.Server, CancellationToken.None)))
                throw new InvalidOperationException("The notepad isn't open.");
            EngineHost.SyncMeans = new SyncMeans(Secrets, _ =>
            {
                Interlocked.Increment(ref Loops);
                BeforeItOpens();
                return [new PretendDevices.Road(_server, SyncWay.Server, Here, () => true)];
            }, _ => throw new NotSupportedException());
        }

        /// <summary>What goes wrong when a loop is opened.</summary>
        internal Action BeforeItOpens { get; set; } = () => { };

        public void Dispose() => EngineHost.SyncMeans = null;

        internal static ItemName NameOf(long note) => new("note", SyncId.Parse(NoteStore.NoteSyncId(note) ?? throw new InvalidOperationException("The note has no ID.")));

        /// <summary>What there is one of: the groups for templates and daily notes are in it. Its ID is the same everywhere, forever.</summary>
        internal static ItemName Notepad
        {
            get
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                return new("notepad", SyncId.From(sha.ComputeHash(Encoding.UTF8.GetBytes("KillerNotes sync\nnotepad")).AsSpan(0, 16).ToArray()));
            }
        }

        /// <summary>The titles and texts on the server, one line for each note that isn't deleted or in the trash.</summary>
        internal List<string> Notes
        {
            get
            {
                lock (_server)
                    return [.. _server.Items.Values.Select(i => Open(i.Item)).Where(i => i.Kind == "note" && !i.Deleted && i.Shown("trash")?.Here == null)
                        .Select(LineOf).OrderBy(t => t, StringComparer.Ordinal)];
            }
        }
        internal static string LineOf(SyncItem note) => TextOf(note) is var text ? text.Title + ": " + Words(text) : "";

        internal bool Has(ItemName name) => On(name) != null;

        /// <summary>Somebody writes another text there. The note keeps everything else.</summary>
        internal void Write(ItemName note, string title, string text) => Change(note, Text(title, text));

        internal void Change(ItemName name, params PartChange[] parts)
        {
            var item = On(name) ?? throw new InvalidOperationException("The server doesn't have it.");
            Put(item.Write(PretendDevices.IdOf(There), item.HighestCount + 1, parts));
        }

        /// <summary>A note that was made there.</summary>
        internal ItemName Add(string title, string text) =>
            Make(new ItemName("note", SyncId.From(Guid.NewGuid().ToByteArray())), Created, Text(title, text));

        /// <summary>The same for something that nobody may have had before.</summary>
        internal ItemName Make(ItemName name, params PartChange[] parts)
        {
            var item = On(name) ?? SyncItem.New(name.Kind, name.Id);
            Put(item.Write(PretendDevices.IdOf(There), item.HighestCount + 1, parts));
            return name;
        }

        internal void Delete(ItemName name)
        {
            var item = On(name) ?? throw new InvalidOperationException("The server doesn't have it.");
            Put(item.Delete(PretendDevices.IdOf(There), item.HighestCount + 1));
        }

        internal void Trash(ItemName name) => Change(name, new PartChange("trash", PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes(NoteTime))));

        private const string NoteTime = "2026-12-01 10:00:00";
        /// <summary>What a note has that was made elsewhere, with its <see cref="Text"/>.</summary>
        internal static PartChange Created => new("created", PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes(NoteTime)));
        internal static PartChange Text(string title, string text) => new("text", PartType.Keep,
            SyncedText.Of(title, NoteRecord.FormatRich, NoteTime, NotePackage.Write(NoteNode.Create(NodeKind.Section, [.. text.Split('\n').Select(line => NoteNode.Paragraph(NoteNode.Run(line)))]))).Value);
        private static SyncedText TextOf(SyncItem note) => SyncedText.Read(note.Shown("text")?.Here ?? throw new InvalidOperationException("The text is too long for a test.")) ?? throw new InvalidOperationException("The text can't be read.");
        private static string Words(SyncedText text)
        {
            byte[] content = NoteParts.PutBack(text.Text, _ => null);
            return content.Length == 0 ? "" : (text.Format == NoteRecord.FormatMarkdown ? MarkdownNote.Decode(content) : NoteText.Of(NotePackage.Read(content))).Trim();
        }

        private SyncItem? On(ItemName name)
        {
            lock (_server) return _server.Items.TryGetValue(SyncBytes.ToHex(_keys.NumberOf(name)), out var there) ? Open(there.Item) : null;
        }
        private SyncItem Open(SealedItem item) => _keys.Open(item.Number, item.Bytes, PretendDevices.Everybody.Find, out var open) == SyncRefusal.None && open != null ? open : throw new InvalidOperationException("The item can't be opened.");
        private void Put(SyncItem item) { lock (_server) _server.Store(new SealedItem(_keys.NumberOf(item.Name), _keys.Seal(item, PretendDevices.KeysOf(There)))); }
    }
}
