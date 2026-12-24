using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Three notepads in which things are typed, moved, renamed, trashed and deleted at random, while messages are lost, repeated and
    /// mixed up. At the end all three have to be the same, and every text has to be there unless somebody who had it replaced or deleted it.
    /// </summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class SyncRandomTests : IDisposable
    {
        private readonly PretendDevices _devices = new();
        public void Dispose() => _devices.Dispose();

        /// <summary>KN_SYNC_SEEDS=200 tries that many more.</summary>
        public static IEnumerable<object[]> More() =>
            Enumerable.Range(100, int.TryParse(Environment.GetEnvironmentVariable("KN_SYNC_SEEDS"), out int more) ? more : 1).Select(s => new object[] { s });

        private static readonly string[] Names =["pc", "laptop", "phone"], Words = ["Work", "Home", "Music", "work"];

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [MemberData(nameof(More))]
        public void NotepadsEndUpTheSame(int seed)
        {
            var random = new Random(seed);
            var replaced = new HashSet<string>();   // texts that somebody had in front of them when they replaced or deleted them
            var typed = new List<string>();
            var onTheWay = new List<SealedItem>();
            T Any<T>(IReadOnlyList<T> of) => of[random.Next(of.Count)];
            List<NoteRecord> Live() => NoteStore.List<NoteRecord>();
            List<string> Groups() => [.. NoteStore.ListGroupTree().Select(g => g.Path)];
            string Text(long id) => NoteStore.LoadPlain(id).Trim();

            // The pc and the phone have no way in common. What they tell each other goes through the laptop.
            (_devices.Ways["pc"], _devices.Ways["laptop"], _devices.Ways["phone"]) = (SyncWay.Server, SyncWay.Server | SyncWay.Folder, SyncWay.Folder);
            foreach (string device in Names) _devices.Roles[device] = new(null, null);
            if (seed % 2 == 0)   // passes that stop in between, and somebody goes on working here meanwhile
            {
                _devices.NewNotesAtOnce = 1;
                _devices.Between = () => { if (random.Next(8) == 0) Change(); };
            }
            _devices.Slow = seed % 3 == 0;
            for (int turn = 0; turn < 14; turn++)
            {
                string device = Any(Names);
                _devices.On(device);
                for (int step = random.Next(2, 7); step > 0; step--) Change();
                switch (random.Next(4))
                {
                    case 0: break;   // nobody hears of it for now
                    case 1: _devices.Talk(device, files: false); break;
                    case 2: _devices.Talk(device); break;
                    default:   // devices nearby: states that arrive late, twice, in any order or never
                        _devices.Pass(device);
                        onTheWay.AddRange(_devices.Seal(device == "phone" ? SyncWay.Folder : SyncWay.Server));
                        if (onTheWay.Count > 0) _devices.Hear(Any(Names), Enumerable.Range(0, random.Next(1, 9)).Select(_ => Any(onTheWay)).ToList());
                        break;
                }
            }
            _devices.Between = null;
            _devices.Settle(Names);
            Assert.Equal([], Names.SelectMany(_devices.Differences));

            var states = _devices.States(Names[0]);
            foreach (string device in Names.Skip(1))
                if (_devices.States(device) is var mine && !mine.SequenceEqual(states))
                {
                    var differ = states.Except(mine).Select(s => Names[0] + ": " + s).Concat(mine.Except(states).Select(s => device + ": " + s)).ToList();
                    string id = System.Text.RegularExpressions.Regex.Match(differ[0], "[0-9a-f]{32}").Value;
                    Assert.Fail(string.Join("\n", differ.Concat(_devices.Lying().Where(l => l.Contains(id)))));
                }

            Assert.DoesNotContain(states, s => s.StartsWith("waiting ", StringComparison.Ordinal));

            // Each device empties its trash by itself. What one of them let go of is in the trash of the others, unless somebody
            // deleted it for good or they let go of it too.
            var letGo = Names.ToDictionary(d => d, d => { _devices.On(d); return _devices.Notepad.Dropped(); });
            var anywhere = new HashSet<ItemName>(letGo.Values.SelectMany(n => n));
            var there = new HashSet<string>();
            var shown = new Dictionary<string, string[]>();
            var inTrash = new Dictionary<ItemName, string>();
            foreach (string device in Names)
            {
                shown[device] = _devices.Show(device).Split('\n');
                there.UnionWith(Live().Concat(NoteStore.ListTrash<NoteRecord>()).Select(n => Text(n.Id)));
                var trash = new HashSet<string?>(NoteStore.ListTrash<NoteRecord>().Select(n => NoteStore.NoteSyncId(n.Id)));
                foreach (var name in anywhere)
                {
                    string? line = shown[device].SingleOrDefault(l => l.StartsWith("note | " + name.Id, StringComparison.Ordinal));
                    bool expected = !letGo[device].Contains(name) && _devices.Notepad.Get(name)?.State is { Deleted: false };
                    Assert.True(line != null == expected && line != null == trash.Contains(name.Id.ToString()), $"{device}: {name.Id} should be in the trash: {expected}, and there is: {line}");
                    if (line == null) continue;
                    if (!inTrash.TryGetValue(name, out string? same)) inTrash[name] = line; else Assert.Equal(same, line);
                }
            }
            string[] Everything(string device) => [.. shown[device].Where(l => !anywhere.Any(n => l.StartsWith("note | " + n.Id, StringComparison.Ordinal)))];
            string[] other = Everything(Names[0]);
            foreach (string device in Names.Skip(1))
            {
                string[] mine = Everything(device);
                Assert.True(mine.SequenceEqual(other), string.Join("\n", other.Except(mine).Select(l => Names[0] + ": " + l).Concat(mine.Except(other).Select(l => device + ": " + l))));
            }
            string first = string.Join("\n", other);
            Assert.Single(_devices.Roles.Values.Distinct());
            Assert.DoesNotContain(typed, t => !replaced.Contains(t) && !there.Contains(t));
            Assert.DoesNotContain("missing", first);
            Assert.DoesNotContain(":gray", first);
            var paths = Groups();
            Assert.All(Live().Where(n => n.Notebook.Length > 0), n => Assert.Contains(n.Notebook, paths));

            void Change()
            {
                var notes = Live();
                int what = notes.Count == 0 ? 0 : random.Next(19);
                long id = notes.Count == 0 ? 0 : Any(notes).Id;
                switch (what)
                {
                    case 0: case 1: Type(NoteStore.Create("n")); break;
                    case 2: case 3: case 4: case 5:
                        replaced.Add(Text(id));
                        Type(id);
                        break;
                    case 6:
                        NoteStore.SetPinned(id, random.Next(2) == 0);
                        NoteStore.SetSpellCheck(id, random.Next(2) == 0);
                        NoteStore.SetSyntaxHighlight(id, random.Next(2) == 0);
                        break;
                    case 7: NoteStore.SetTitleColor(id, random.Next(3) == 0 ? "" : "#00000" + random.Next(10)); break;
                    case 8: NoteStore.SetNoteTags(id, string.Join(", ", NoteStore.ListTags().Select(t => t.Name).Where(_ => random.Next(3) == 0))); break;
                    case 9: if (Groups().Count > 0) NoteStore.SetNoteGroup(id, Any(Groups())); break;
                    case 10:
                        string parent = Groups().Count > 0 && random.Next(2) == 0 ? Any(Groups()) : "", name = Any(Words);
                        NoteStore.AddGroup(NoteStore.GroupPath(parent, name), parent);
                        break;
                    case 11:
                        if (Groups().Count == 0) break;
                        string path = Any(Groups());
                        if (random.Next(3) == 0) NoteStore.DeleteGroup(path);
                        else if (random.Next(2) == 0) NoteStore.MoveGroup(path, random.Next(2) == 0 ? "" : Any(Groups()), null);
                        else if (Any(Words) is var to && !Groups().Contains(NoteStore.GroupPath(NoteStore.GroupParentOf(path), to), StringComparer.OrdinalIgnoreCase)) NoteStore.RenameGroup(path, to);
                        break;
                    case 12:
                        if (NoteStore.ListTags().Count == 0)   // each device deleted other ones
                        {
                            Assert.DoesNotContain(_devices.Notepad.All(), e => e.Name.Kind == "tag" && e.State is { Deleted: false });
                            break;
                        }
                        string tag = Any(NoteStore.ListTags()).Name;
                        if (random.Next(3) == 0 && NoteStore.ListTags().Count > 3) NoteStore.DeleteTag(tag);
                        else if (Any(Words) is var other && !NoteStore.ListTags().Any(t => string.Equals(t.Name, other, StringComparison.OrdinalIgnoreCase))) NoteStore.RenameTag(tag, other);
                        else NoteStore.SetTagColor(tag, "#11111" + random.Next(10));
                        break;
                    case 13: NoteStore.Trash(id); break;
                    case 14: foreach (var n in NoteStore.ListTrash<NoteRecord>()) NoteStore.Restore(n.Id); break;
                    case 15: NoteStore.SetNoteGroup(id, NoteStore.GroupPath(random.Next(2) == 0 ? "" : Any(Words), Any(Words))); break;   // maybe one that no group has, as an import leaves it
                    case 16:
                        if (Groups().Count == 0) break;
                        string role = Any(Groups());
                        _devices.Roles[_devices.Open] = new(role, random.Next(3) == 0 ? Any(Groups()) : role);
                        break;
                    case 17:   // their days in the trash are up here
                        foreach (var n in NoteStore.ListTrash<NoteRecord>()) replaced.Add(Text(n.Id));
                        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False"))
                        {
                            db.Open();
                            using var cmd = db.CreateCommand();
                            cmd.CommandText = "UPDATE notes SET deleted = '2020-01-01 00:00:00' WHERE deleted <> ''";
                            cmd.ExecuteNonQuery();
                        }
                        NoteStore.PurgeTrash(10);
                        break;
                    default:
                        foreach (var n in NoteStore.ListTrash<NoteRecord>()) replaced.Add(Text(n.Id));
                        NoteStore.EmptyTrash();
                        break;
                }
            }

            void Type(long id)
            {
                string text = "t" + seed + "x" + typed.Count;
                typed.Add(text);
                byte[] file = [0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 2, 0, 0, 0, 1, 0, 8, 6, 0, 0, 0, (byte)random.Next(5)];
                var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { FontSize = 10 + random.Next(4) }]));
                var picture = NoteNode.Image(new NotePicture(file, "png"));
                if (random.Next(2) == 0) picture = picture.With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash));
                var note = NoteNode.Create(NodeKind.Section, random.Next(2) == 0 ? NoteNode.Paragraph(NoteNode.Run(text)) : NoteNode.Paragraph(NoteNode.Run(text), NoteNode.Create(NodeKind.InlineUIContainer, picture)));
                NoteStore.SaveEditorState(id, "n" + random.Next(3), NotePackage.Write(note), NoteText.Of(note), [], [sketch]);
            }
        }
    }
}
