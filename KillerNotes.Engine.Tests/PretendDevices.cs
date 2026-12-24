using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Notepads of devices that sync with each other, each in a folder of its own, and a pretend server that keeps the
    /// latest state of every item and the files. One notepad is open at a time.
    /// </summary>
    internal sealed class PretendDevices : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-devices-" + Guid.NewGuid().ToString("N"))).FullName;

        internal Dictionary<ItemName, SyncItem> Server { get; } = [];
        internal Dictionary<string, byte[]> Files { get; } = [];
        /// <summary>What each device's app has chosen as the groups for templates and daily notes. A device that isn't in here doesn't know of them.</summary>
        internal Dictionary<string, GroupRoles> Roles { get; } = [];
        internal string Open { get; private set; } = "";

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        internal static SyncId IdOf(string device) => SyncId.Parse(Attachments.HashOf(System.Text.Encoding.UTF8.GetBytes(device)).Substring(0, 32));

        /// <summary>Opens a device's notepad, with sync turned on unless it is said otherwise.</summary>
        internal void On(string device, bool sync = true)
        {
            if (Open != device)
            {
                NoteStore.Close();
                NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, device)).FullName;
                NoteStore.Open();
                Open = device;
            }
            if (sync && !NoteStore.HasSyncIds) NoteStore.CreateSyncIds();
        }

        /// <summary>Another device starts with a copy of the open notepad.</summary>
        internal void CopyTo(string device)
        {
            string from = NoteStore.DbPath;
            NoteStore.Close();
            Open = "";
            File.Copy(from, Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, device)).FullName, Path.GetFileName(from)));
        }

        /// <summary>The device takes everything the server has, and sends what is new here, files first. Without <paramref name="files"/>
        /// it takes the items alone, as one that is cut off before the files come.</summary>
        internal SyncResult Talk(string device, bool files = true, params long[] busy)
        {
            On(device);
            var result = NoteStore.Sync(IdOf(device), new SyncArrivals { Items = [.. Server.Values.Select(Through)], Busy = busy, Roles = Roles.TryGetValue(device, out var mine) ? mine : null });
            if (result.Roles is { } roles) { Roles[device] = roles; NoteStore.SyncRolesApplied(roles); }
            Send();
            if (files)
                for (var missing = Known(); missing.Count > 0; missing = Known())
                {
                    NoteStore.Sync(IdOf(device), new SyncArrivals { Files = missing, Busy = busy });
                    Send();
                    if (Known().Count == missing.Count) break;   // the note is in use
                }
            return result;

            List<byte[]> Known() => [.. NoteStore.SyncMissing().Where(Files.ContainsKey).Select(hash => Files[hash])];
        }

        private void Send()
        {
            foreach (var item in NoteStore.SyncOutbox())
            {
                SendFiles(item);
                Server[item.Name] = Server.TryGetValue(item.Name, out var had) ? SyncItem.Merge(had, Through(item)) : Through(item);
                NoteStore.SyncSent(item);
            }
        }

        internal void SendFiles(SyncItem item)
        {
            foreach (string hash in item.Files.Select(f => string.Concat(f.Sha256.Select(b => b.ToString("x2")))))
                if (!Files.ContainsKey(hash) && NoteStore.SyncFileOf(hash) is { } bytes) Files[hash] = bytes;
        }

        /// <summary>As it is after the way there: written and read.</summary>
        internal static SyncItem Through(SyncItem item) => SyncItem.Read(item.ToBytes());

        /// <summary>Everybody talks until nothing changes any more.</summary>
        internal void Settle(params string[] devices)
        {
            for (int round = 0; round < 12; round++)
            {
                string before = State();
                foreach (string device in devices) Talk(device);
                if (State() == before) return;
            }
            throw new InvalidOperationException("The devices never agree.");

            string State() => Files.Count + "\n" + string.Join("\n", Server.OrderBy(i => i.Key).Select(i => Convert.ToBase64String(i.Value.ToBytes())));
        }

        /// <summary>Everything in a device's notepad that has to be the same on all.</summary>
        internal string Show(string device)
        {
            On(device);
            var lines = new List<string>();
            foreach (var n in NoteStore.List<NoteRecord>().Concat(NoteStore.ListTrash<NoteRecord>()))
            {
                byte[]? content = NoteStore.LoadContent(n.Id);
                var files = content == null ? [] : NoteParts.TakeOut(content).Files;
                var row = NoteStore.CaptureRow(n.Id) ?? throw new InvalidOperationException("The note is gone.");
                lines.Add(string.Join(" | ", "note", NoteStore.NoteSyncId(n.Id), row.Title, row.Notebook.Replace(NoteStore.GroupSep, "/"), row.Tags, row.Created, row.Modified, row.TitleColor,
                    row.Pinned ? "pinned" : "", row.SpellCheck ? "spelling" : "", row.SyntaxHighlight ? "syntax" : "", row.Deleted, row.Format, row.Plain.Replace("\r\n", "\\n").Replace("\n", "\\n"), NoteForm.HashOf(content, row.Format == NoteRecord.FormatMarkdown).Substring(0, 8),
                    string.Join(",", files.Select(f => f.Hash.Substring(0, 8) + (f.Payload is { } kind ? NoteStore.GetAttachment(f.Hash) is { } a && a.Kind == kind ? ":" + kind + a.DurationMs : ":missing" : f.Bytes == null ? ":gray" : "")))));
            }
            lines.AddRange(NoteStore.ListGroupTree().Select(g => "group | " + g.Path.Replace(NoteStore.GroupSep, "/") + " | " + g.Parent.Replace(NoteStore.GroupSep, "/") + " | " + g.Color + " | " + NoteStore.GroupSyncId(g.Path)));
            lines.AddRange(NoteStore.ListTags().Select(t => "tag | " + t.Name + " | " + t.Color + " | " + NoteStore.TagSyncId(t.Name)));
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }
    }
}
