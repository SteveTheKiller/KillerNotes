using System.Globalization;
using System.Text;
using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    public static partial class NoteStore
    {
        /// <summary>One pass of sync over the open notepad, in one transaction (NoteStore.Sync.cs).</summary>
        private sealed class SyncPass(SqliteConnection db, SqliteTransaction tx, SyncId device, SyncArrivals arrived)
        {
            // The names of the kinds and parts are in every device's data. None of them may ever change its meaning.
            private const string Note = "note", Group = "group", Tag = "tag", Notepad = "notepad";
            private const string TextPart = "text", Created = "created", InGroup = "group", TagPart = "tag:", Pinned = "pin", Spelling = "spelling", Syntax = "syntax", Color = "color", Trashed = "trash", Name = "name", Parent = "parent", Into = "into";
            internal const string Templates = "templates", Daily = "daily";
            private const string NewTagColor = "#50AEE8";   // for a tag that only a note knew
            private static readonly TimeSpan UnusedFilesStay = TimeSpan.FromDays(7);

            /// <summary>An item as this device has it.</summary>
            private sealed class Known(ItemName name)
            {
                internal readonly ItemName Name = name;
                internal SyncItem? Item, Waiting;
                internal bool Dropped, Send, Changed;
                /// <summary>Set once something from another device went in, with what the item was before.</summary>
                internal bool Touched;
                internal SyncItem? Before;
                internal SyncItem? Live => Item is { Deleted: false } item ? item : null;
            }

            private sealed record Row(long Id, string Created, string Title, string Group, string Tags, string Modified, string Color, int Format, bool Pinned, bool Spelling, bool Syntax, string Deleted);
            private sealed record GroupNow(SyncId Id, string Leaf, SyncId? Parent, string Color, string Path);
            private sealed record TagNow(SyncId Id, string Name, string Color);

            private readonly Dictionary<ItemName, Known> _known = [];
            private readonly HashSet<string> _allOf = [];
            private readonly HashSet<long> _notes = [];
            private readonly HashSet<long> _stay = [], _behind = [];   // not sent in this pass: still in an old form, and of those, the ones that can't be read
            private readonly Dictionary<string, byte[]> _pictures = new(StringComparer.Ordinal);   // from the texts this pass replaces
            private Dictionary<SyncId, GroupNow> _groups = [];
            private Dictionary<SyncId, TagNow> _tags = [];
            private long _count;
            private bool _cameBack;   // a deleted group or tag is here again, and other items can still name it

            internal SyncResult Run()
            {
                _count = Meta("count") is { } count ? long.Parse(count, CultureInfo.InvariantCulture) : 0;
                _groups = GroupsNow();
                _tags = TagsNow();
                TakeOverOldNotes();
                TakeLocalChanges();   // compares the notes with the groups and tags as they were after the last pass
                _groups = GroupsNow();
                _tags = TagsNow();
                foreach (byte[] file in arrived.Files)
                    Do("INSERT OR IGNORE INTO sync_files(hash, since, bytes) VALUES ($a, $b, $c)", Attachments.HashOf(file), Ts(DateTime.Now), file);
                TakeArrivals();
                EndConflicts();
                bool lists = _cameBack || Touched(Group) || Touched(Tag);
                if (lists)
                {
                    _groups = GroupsNow();
                    JoinSameNames();
                    WriteGroups();
                    WriteTags();
                }
                foreach (var note in (lists ? All(Note) : _known.Values.Where(k => k.Name.Kind == Note && k.Touched)).ToList()) WriteNote(note);
                PlaceFiles();
                var roles = arrived.Roles == null ? null : new GroupRoles(RoleNow(Templates), RoleNow(Daily));
                Save();
                return new SyncResult(_notes, lists, roles, _behind);
            }

            // ---- What changed here ----

            private void TakeLocalChanges()
            {
                var changed = Read("SELECT kind, uid, what FROM sync_dirty", r => (Kind: r.GetString(0), Uid: SyncId.Parse(r.GetString(1)), What: r.GetString(2)))
                    .GroupBy(d => new ItemName(d.Kind, d.Uid)).ToDictionary(d => d.Key, d => new HashSet<string>(d.Select(w => w.What)));
                long count = _count + 1;
                bool wrote = false;

                foreach (var note in changed.Where(c => c.Key.Kind == Note)) FromNote(Get(note.Key), note.Value.Contains("text"), note.Value.Contains("gone"));
                FromRoles();
                // Read again, because a note or a group can have named a group or tag that nothing else knew.
                var done = new HashSet<ItemName>();
                while (Read("SELECT DISTINCT kind, uid FROM sync_dirty WHERE kind <> 'note'", r => new ItemName(r.GetString(0), SyncId.Parse(r.GetString(1)))).Where(done.Add).ToList() is { Count: > 0 } more)
                    foreach (var name in more)
                        if (name.Kind == Group) FromGroup(Get(name)); else FromTag(Get(name));
                if (wrote) _count = count;

                void FromNote(Known known, bool text, bool byHand)
                {
                    if (RowOf(known.Name.Id) is not { } row)
                    {
                        Do("DELETE FROM sync_needs WHERE uid = $a AND kind < 3", known.Name.Id.ToString());
                        if (known.Live is not { } was) return;
                        // Only what somebody deletes is gone everywhere. What the trash lets go after its days, or an older version took away, is gone from here.
                        if (byHand) Take(known, was.Delete(device, count)); else (known.Dropped, known.Changed) = (true, true);
                        return;
                    }
                    if (_stay.Contains(row.Id)) return;
                    if (known.Dropped) (known.Dropped, known.Changed) = (false, true);

                    var changes = new List<PartChange>();
                    var old = known.Live;
                    Last(changes, old, Created, Utf(row.Created));
                    Last(changes, old, Pinned, row.Pinned ? [1] : null);
                    Last(changes, old, Spelling, row.Spelling ? [1] : null);
                    Last(changes, old, Syntax, row.Syntax ? [1] : null);
                    Last(changes, old, Color, Utf(row.Color));
                    Last(changes, old, Trashed, Utf(row.Deleted));

                    byte[]? group = row.Group.Length == 0 ? null : (GroupSyncId(row.Group) ?? NewGroup(row.Group)) is { } uid ? SyncId.Parse(uid).ToBytes() : null;
                    byte[]? shown = GroupIn(old, InGroup)?.ToBytes();
                    if (!Equal(group, shown)) changes.Add(new(InGroup, PartType.Last, group == null ? PartValue.None : PartValue.Of(group)));

                    var tags = TagsOfRow(row);
                    var had = TagsOf(old);
                    foreach (var tag in TagPartsOf(old).Where(t => !tags.Contains(t.Shown))) changes.Add(new(TagPart + tag.Id, PartType.Last, PartValue.None));
                    // A new tag comes after the others, so it is the only one written. Another order gives each its place again.
                    var stay = had.Where(t => tags.Contains(t.Id)).ToList();
                    bool inOrder = stay.Select(t => t.Id).SequenceEqual(tags.Take(stay.Count));
                    long place = inOrder ? stay.Select(t => t.Place + 1).DefaultIfEmpty(0).Max() : 0;
                    foreach (var tag in inOrder ? tags.Skip(stay.Count) : tags) changes.Add(new(TagPart + tag, PartType.Last, PartValue.Of(Numbered(place++))));

                    if (text || old == null)
                    {
                        var (bytes, value, files) = SyncedText.Of(row.Title, row.Format, row.Modified, LoadContent(row.Id));
                        // While nobody else has the old value, one with the same text and newly packed pictures takes its place.
                        // Afterwards it doesn't: the others have the old files, and a change of nothing could end in a conflict.
                        if (old?.Shown(TextPart) is not { } stored || !value.SameAs(stored) || known.Send && !value.Files.SequenceEqual(stored.Files))
                        {
                            if (value.AsFile != null) Do("INSERT OR IGNORE INTO sync_files(hash, since, bytes) VALUES ($a, $b, $c)", Attachments.HashOf(bytes), Ts(DateTime.Now), bytes);
                            changes.Add(new(TextPart, PartType.Keep, value));
                        }
                        Needs(known.Name.Id, files);
                    }
                    Write(known, changes);
                }

                void FromGroup(Known known)
                {
                    var row = Read("SELECT g.name, g.color FROM groups g JOIN sync_groups s ON s.name = g.name WHERE s.uid = $a", r => (Path: r.GetString(0), Color: r.GetString(1)), known.Name.Id.ToString());
                    if (row.Count == 0)
                    {
                        Gone(known);
                        return;
                    }
                    var changes = new List<PartChange>();
                    var old = known.Live;
                    GroupNow? shown = old != null && _groups.TryGetValue(known.Name.Id, out var now) ? now : null;
                    string leaf = GroupNameOf(row[0].Path), above = GroupParentOf(row[0].Path);
                    if (leaf != shown?.Leaf) Named(changes, old, leaf);
                    byte[]? parent = above.Length == 0 ? null : (GroupSyncId(above) ?? NewGroup(above)) is { } uid ? SyncId.Parse(uid).ToBytes() : null;
                    if (!Equal(parent, shown?.Parent?.ToBytes())) changes.Add(new(Parent, PartType.Last, parent == null ? PartValue.None : PartValue.Of(parent)));
                    Last(changes, old, Color, Utf(row[0].Color));
                    Write(known, changes);
                }

                void FromTag(Known known)
                {
                    var row = Read("SELECT t.name, t.color FROM tags t JOIN sync_tags s ON s.name = t.name WHERE s.uid = $a", r => (Name: r.GetString(0), Color: r.GetString(1)), known.Name.Id.ToString());
                    if (row.Count == 0)
                    {
                        Gone(known);
                        return;
                    }
                    var changes = new List<PartChange>();
                    var old = known.Live;
                    if (old == null || !_tags.TryGetValue(known.Name.Id, out var shown) || shown.Name != row[0].Name) Named(changes, old, row[0].Name);
                    Last(changes, old, Color, Utf(row[0].Color));
                    Write(known, changes);
                }

                // A group or tag goes with every one that was joined into it.
                void Gone(Known known)
                {
                    if (known.Live == null) return;
                    foreach (var one in All(known.Name.Kind).ToList().Where(k => k == known || ShownFor(k.Name) is { } shown && shown.Equals(known.Name.Id)).ToList())
                        if (one.Live is { } was) Take(one, was.Delete(device, count));
                }

                // One that stands by itself, because what it was joined into is gone, does so for good under a name of its own.
                static void Named(List<PartChange> changes, SyncItem? old, string name)
                {
                    changes.Add(new(Name, PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes(name))));
                    if (old?.Shown(Into)?.Here != null) changes.Add(new(Into, PartType.Last, PartValue.None));
                }

                void FromRoles()
                {
                    if (arrived.Roles is not { } roles) return;
                    var known = Get(NotepadItem);
                    var changes = new List<PartChange>();
                    foreach (var (part, path) in new[] { (Templates, roles.Templates), (Daily, roles.Daily) })
                    {
                        string? chosen = path == null ? "" : GroupSyncId(path);
                        // A path that no group has is one the app hasn't heard is gone. The same choice as last time says nothing new.
                        if (chosen == null || chosen == (Meta(part) ?? "")) continue;
                        SetMeta(part, chosen);
                        string shown = GroupIn(known.Live, part)?.ToString() ?? "";
                        if (chosen != shown) changes.Add(new(part, PartType.Last, chosen.Length == 0 ? PartValue.None : PartValue.Of(SyncId.Parse(chosen).ToBytes())));
                    }
                    Write(known, changes);
                }

                void Write(Known known, List<PartChange> changes)
                {
                    if (changes.Count == 0) return;
                    if (known.Name.Kind is Group or Tag && known.Item is { Deleted: true }) _cameBack = true;
                    Take(known,(known.Item ?? SyncItem.New(known.Name.Kind, known.Name.Id)).Write(device, count, changes));
                }

                void Take(Known known, SyncItem item)
                {
                    (known.Item, known.Changed, known.Send) = (item, true, true);
                    wrote = true;
                }
            }

            // What isn't set has no part. A part is only taken away when it was there, or a device that joins would clear it for all.
            private static void Last(List<PartChange> changes, SyncItem? old, string part, byte[]? now)
            {
                if (!Equal(now, old?.Shown(part)?.Here)) changes.Add(new(part, PartType.Last, now == null ? PartValue.None : PartValue.Of(now)));
            }

            // ---- What arrived ----

            private void TakeArrivals()
            {
                var waiting = Read("SELECT kind, uid FROM sync_items WHERE waiting IS NOT NULL", r => new ItemName(r.GetString(0), SyncId.Parse(r.GetString(1)))).ToDictionary(n => n, n => Get(n).Waiting ?? SyncItem.New(n.Kind, n.Id));
                foreach (var item in arrived.Items) waiting[item.Name] = waiting.TryGetValue(item.Name, out var had) ? SyncItem.Merge(had, item) : item;
                foreach (var item in waiting.Values) _count = Math.Max(_count, item.HighestCount);

                var busy = new HashSet<string>(arrived.Busy.Select(NoteSyncId).OfType<string>());
                var ready = waiting.Where(w => CanBeTaken(w.Value)).ToDictionary(w => w.Key, w => w.Value);
                // What was changed in one step is taken in one step.
                while (ready.Values.Where(i => !i.Together.All(step => step.Items.All(n => ready.TryGetValue(n, out var beside) && beside.Contains(step.Mark) || Get(n).Item?.Contains(step.Mark) == true)))
                           .Select(i => i.Name).ToList() is { Count: > 0 } early)
                    foreach (var name in early) ready.Remove(name);

                foreach (var (name, item) in waiting.Select(w => (w.Key, w.Value)))
                {
                    var known = Get(name);
                    if (!ready.ContainsKey(name))
                    {
                        if (known.Waiting != null && SyncBytes.Compare(known.Waiting.ToBytes(), item.ToBytes()) == 0) continue;
                        (known.Waiting, known.Changed) = (item, true);
                        continue;
                    }
                    if (known.Waiting != null) (known.Waiting, known.Changed) = (null, true);
                    var merged = known.Item == null ? item : SyncItem.Merge(known.Item, item);
                    // Only SyncSent says that the others have it. What arrived can be this device's own, back on another way.
                    if (!known.Send && SyncBytes.Compare(merged.ToBytes(), item.ToBytes()) != 0) (known.Send, known.Changed) = (true, true);
                    if (known.Item != null && SyncBytes.Compare(merged.ToBytes(), known.Item.ToBytes()) == 0) continue;
                    Put(known, merged);
                    // One that was let go here comes back when somebody took it out of the trash.
                    if (known.Dropped && known.Live is { } live && live.Shown(Trashed)?.Here == null) known.Dropped = false;
                }

                bool CanBeTaken(SyncItem item)
                {
                    if (item.Kind != Note) return true;
                    if (busy.Contains(item.Id.ToString())) return false;
                    // A note here without an item is in the form from before 1.6.0 and couldn't be taken over. Nothing may replace it.
                    if (Get(item.Name).Item == null && RowOf(item.Id) != null) return false;
                    return item.Deleted || item.Shown(TextPart) != null && item.Shown(Created) is { IsNone: false } && item.Values(TextPart).All(v => TextOf(v) != null);
                }
            }

            private void Put(Known known, SyncItem item)
            {
                if (!known.Touched) (known.Touched, known.Before) = (true, known.Item);
                (known.Item, known.Changed) = (item, true);
            }

            private void PutToSend(Known known, SyncItem item) { Put(known, item); known.Send = true; }

            /// <summary>Texts changed on two devices: one stays in the note, and each other one becomes a note beside it.</summary>
            private void EndConflicts()
            {
                foreach (var known in _known.Values.Where(k => k.Name.Kind == Note && k.Item is { InConflict: true }).ToList())
                    if (known.Item is { } item)
                        foreach (var made in item.Split(device, ++_count, n => Get(n) is { Item: not null } or { Waiting: not null })) PutToSend(Get(made.Name), made);
            }

            // ---- Groups and tags ----

            /// <summary>The groups as the states say, with their paths. Every device has to come to the same result.</summary>
            private Dictionary<SyncId, GroupNow> GroupsNow()
            {
                var live = AllShown(Group);
                // A group whose parent is gone is on top.
                var parents = live.ToDictionary(g => g.Key, g => g.Value.Shown(Parent)?.Here is { } id ? ShownFor(new(Group, SyncId.From(id))) : null);
                // Two groups that were moved into each other: the one with the lowest ID comes out on top.
                foreach (var start in live.Keys.OrderBy(id => id))
                {
                    var seen = new HashSet<SyncId> { start };
                    for (var at = parents[start]; at is { } above; at = parents[above])
                        if (above.Equals(start)) { parents[start] = null; break; }
                        else if (!seen.Add(above)) break;
                }
                var made = new Dictionary<SyncId, GroupNow>();
                foreach (var id in live.Keys) Make(id);
                return made;

                GroupNow Make(SyncId id)
                {
                    if (made.TryGetValue(id, out var done)) return done;
                    string leaf = Utf(live[id].Shown(Name)?.Here).Replace(GroupSep, " ");
                    if (leaf.Trim().Length == 0) leaf = "?";
                    var above = parents[id] is { } parent ? Make(parent) : null;
                    return made[id] = new GroupNow(id, leaf, above?.Id, Utf(live[id].Shown(Color)?.Here), GroupPath(above?.Path ?? "", leaf));
                }
            }

            private Dictionary<SyncId, TagNow> TagsNow() => AllShown(Tag).ToDictionary(t => t.Key, t =>
            {
                string name = Utf(t.Value.Shown(Name)?.Here).Replace(',', ' ').Trim();
                return new TagNow(t.Key, name.Length == 0 ? "?" : name, Utf(t.Value.Shown(Color)?.Here));
            });

            private Dictionary<SyncId, SyncItem> AllShown(string kind) => All(kind).ToList().Where(k => ShownFor(k.Name) is { } id && id.Equals(k.Name.Id))
                .ToDictionary(k => k.Name.Id, k => k.Live ?? throw new InvalidOperationException("The group or tag is gone."));

            /// <summary>The group or tag that an ID stands for: itself, or the one it was joined into. When that one is gone, because
            /// somebody deleted it who hadn't heard of the join, it stands for itself again. Null when nothing is left.</summary>
            private SyncId? ShownFor(ItemName name)
            {
                if (Get(name).Live is not { } item) return null;
                // Only ever into a lower ID, so this comes to an end whatever arrives.
                if (item.Shown(Into)?.Here is { } into && SyncId.From(into) is var other && other.CompareTo(name.Id) < 0 && ShownFor(new(name.Kind, other)) is { } shown) return shown;
                return item.Shown(Name)?.Here != null ? name.Id : null;
            }

            /// <summary>The notepad knows groups and tags by name, so of two with the same name the one with the lower ID stays. The
            /// other one keeps its item, which says where it went: a device that hasn't heard of it can still put a note into it.</summary>
            private void JoinSameNames()
            {
                // A group that came out on top of a circle is written that way, or it would go back in as soon as somebody moves the other one out.
                _count++;
                foreach (var group in _groups.Values)
                    if (group.Parent == null && Get(new(Group, group.Id)) is { } known && GroupIn(known.Live, Parent) != null) Change(known, Parent, PartValue.None);
                while (true)
                {
                    _groups = GroupsNow();
                    var same = _groups.Values.GroupBy(g => SameName(g.Path)).Where(g => g.Count() > 1).OrderBy(g => g.Key.Length).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
                    if (same == null) break;
                    Join(Group, [.. same.Select(g => g.Id)]);
                }
                while (true)
                {
                    _tags = TagsNow();
                    var same = _tags.Values.GroupBy(t => SameName(t.Name)).FirstOrDefault(t => t.Count() > 1);
                    if (same == null) break;
                    Join(Tag, [.. same.Select(t => t.Id)]);
                }

                void Join(string kind, List<SyncId> same)
                {
                    var stays = same.OrderBy(id => id).First();
                    _count++;
                    foreach (var goes in same.Where(id => !id.Equals(stays))) Change(Get(new(kind, goes)), Into, PartValue.Of(stays.ToBytes()));
                }
                void Change(Known known, string part, PartValue value) { if (known.Item is { } item) PutToSend(known, item.Write(device, _count, [new PartChange(part, PartType.Last, value)])); }
            }

            private void WriteGroups()
            {
                var rows = Read("SELECT s.uid, g.name, g.parent, g.color FROM groups g JOIN sync_groups s ON s.name = g.name", r => (Id: SyncId.Parse(r.GetString(0)), Path: r.GetString(1), Parent: r.GetString(2), Color: r.GetString(3)));
                var renamed = rows.Where(r => !_groups.TryGetValue(r.Id, out var now) || now.Path != r.Path).ToDictionary(r => SameName(r.Path), r => ShownFor(new(Group, r.Id)) is { } id ? _groups[id].Path
                    : _groups.Values.FirstOrDefault(g => SameName(g.Path) == SameName(r.Path))?.Path ?? "");   // one with the same name took its place
                foreach (var row in rows)
                    if (!_groups.ContainsKey(row.Id)) Do("DELETE FROM groups WHERE name = $a", row.Path);
                    else if (renamed.ContainsKey(SameName(row.Path))) Do("UPDATE groups SET name = $a WHERE name = $b", Aside(row.Id), row.Path);   // two can have swapped their names
                foreach (var group in _groups.Values.OrderBy(g => g.Path.Length))
                {
                    string parent = GroupParentOf(group.Path);
                    var row = rows.FirstOrDefault(r => r.Id.Equals(group.Id));
                    if (row.Path == null)
                    {
                        GiveId("groups", group.Id, group.Path);
                        Do("INSERT INTO groups(name, parent, sort_order, color) VALUES ($a, $b, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM groups), $c)", group.Path, parent, group.Color);
                    }
                    else if (row.Path != group.Path) Do("UPDATE groups SET name = $a, parent = $b, color = $c WHERE name = $d", group.Path, parent, group.Color, Aside(group.Id));
                    else if (row.Parent != parent || row.Color != group.Color) Do("UPDATE groups SET parent = $a, color = $b WHERE name = $c", parent, group.Color, group.Path);
                }
                // Also for a note that has no item. The others are compared with their items afterwards.
                foreach (var (id, path) in Read("SELECT id, notebook FROM notes WHERE notebook <> ''", r => (r.GetInt64(0), r.GetString(1))))
                    if (renamed.TryGetValue(SameName(path), out string? now)) Do("UPDATE notes SET notebook = $a WHERE id = $b", now, id);
            }

            private void WriteTags()
            {
                var rows = Read("SELECT s.uid, t.name, t.color FROM tags t JOIN sync_tags s ON s.name = t.name", r => (Id: SyncId.Parse(r.GetString(0)), Name: r.GetString(1), Color: r.GetString(2)));
                var renamed = rows.Where(r => !_tags.TryGetValue(r.Id, out var now) || now.Name != r.Name).ToDictionary(r => SameName(r.Name), r => ShownFor(new(Tag, r.Id)) is { } id ? _tags[id].Name
                    : _tags.Values.FirstOrDefault(t => SameName(t.Name) == SameName(r.Name))?.Name);
                foreach (var row in rows)
                    if (!_tags.ContainsKey(row.Id)) Do("DELETE FROM tags WHERE name = $a", row.Name);
                    else if (renamed.ContainsKey(SameName(row.Name))) Do("UPDATE tags SET name = $a WHERE name = $b", Aside(row.Id), row.Name);
                foreach (var tag in _tags.Values.OrderBy(t => t.Id))
                {
                    var row = rows.FirstOrDefault(r => r.Id.Equals(tag.Id));
                    if (row.Name == null)
                    {
                        GiveId("tags", tag.Id, tag.Name);
                        Do("INSERT INTO tags(name, color) VALUES ($a, $b)", tag.Name, tag.Color);
                    }
                    else if (row.Name != tag.Name) Do("UPDATE tags SET name = $a, color = $b WHERE name = $c", tag.Name, tag.Color, Aside(tag.Id));
                    else if (row.Color != tag.Color) Do("UPDATE tags SET color = $a WHERE name = $b", tag.Color, tag.Name);
                }
                if (renamed.Count == 0) return;
                foreach (var (id, tags) in Read("SELECT id, tags FROM notes WHERE tags <> ''", r => (r.GetInt64(0), r.GetString(1))))
                {
                    var names = SplitTags(tags);
                    if (names.Any(n => renamed.ContainsKey(SameName(n))))
                        Do("UPDATE notes SET tags = $a WHERE id = $b", string.Join(", ", names.Select(n => renamed.TryGetValue(SameName(n), out string? now) ? now : n).OfType<string>()), id);
                }
            }

            private static string Aside(SyncId id) => "\u001E" + id;

            // The row with the ID comes first, so that the trigger finds the name taken and gives out none.
            private void GiveId(string table, SyncId id, string name)
            {
                Do($"UPDATE sync_{table} SET name = NULL WHERE name = $a", name);
                Do($"INSERT OR REPLACE INTO sync_{table}(uid, name) VALUES ($a, $b)", id.ToString(), name);
            }

            // ---- Notes ----

            private void WriteNote(Known known)
            {
                if (known.Item is not { } item || known.Dropped) return;
                var row = RowOf(known.Name.Id);
                if (item.Deleted)
                {
                    if (row == null) return;
                    Keep(row.Id);
                    RemoveNote(row.Id, tx);
                    Do("DELETE FROM sync_needs WHERE uid = $a AND kind < 3", known.Name.Id.ToString());
                    _notes.Add(row.Id);
                    return;
                }
                string group = GroupIn(item, InGroup) is { } inside ? _groups[inside].Path : "";
                string tags = string.Join(", ", TagsOf(item).Select(t => _tags[t.Id].Name));
                string color = Utf(item.Shown(Color)?.Here), trashed = Utf(item.Shown(Trashed)?.Here);
                bool pinned = item.Shown(Pinned)?.Here != null, spelling = item.Shown(Spelling)?.Here != null, syntax = item.Shown(Syntax)?.Here != null;
                var value = item.Shown(TextPart) ?? throw new InvalidOperationException("The note has no text.");

                bool isNew = row == null;
                if (row == null)
                {
                    long id = AllocateNoteId(tx);
                    string created = Utf(item.Shown(Created)?.Here);
                    Do("INSERT OR REPLACE INTO sync_notes(uid, note_id, created) VALUES ($a, $b, $c)", known.Name.Id.ToString(), id, created);
                    Do("INSERT INTO notes(id, title, created, modified, plain, sort_order) VALUES ($a, '', $b, $b, '', (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes))", id, created);
                    row = new Row(id, created, "", "", "", "", "", 0, false, false, false, "");
                }
                if (row.Group != group || row.Tags != tags || row.Color != color || row.Pinned != pinned || row.Spelling != spelling || row.Syntax != syntax || row.Deleted != trashed)
                {
                    Do("UPDATE notes SET notebook = $a, tags = $b, title_color = $c, pinned = $d, spellcheck = $e, syntax = $f, deleted = $g WHERE id = $h", group, tags, color, pinned ? 1 : 0, spelling ? 1 : 0, syntax ? 1 : 0, trashed, row.Id);
                    _notes.Add(row.Id);
                }
                if (known.Touched) WriteText(known, row, value, isNew);
            }

            private void WriteText(Known known, Row row, PartValue value, bool isNew)
            {
                if (!isNew && known.Before?.Shown(TextPart) is { } before && before.SameAs(value) && (value.Files.SequenceEqual(before.Files) || !AnyMissing(known.Name.Id)))
                {
                    if (TextOf(value) is { } same && same.Modified != row.Modified) Do("UPDATE notes SET modified = $a WHERE id = $b", same.Modified, row.Id);
                    return;
                }
                var text = TextOf(value) ?? throw new InvalidOperationException("The note's text is not there.");
                // A picture that the new text doesn't have stays in the history, however young the last version is.
                bool loses = known.Before?.Shown(TextPart) is { } old && old.Files.Any(f => !value.Files.Contains(f));
                Snapshot(row.Id, force: loses, tx);
                Keep(row.Id);
                byte[] content = NoteParts.PutBack(text.Text, Picture);
                Store(row.Id, text.Title, text.Format, content, text.Modified);
                Needs(known.Name.Id, NoteParts.TakeOut(content).Files);
                _notes.Add(row.Id);
            }

            private void Store(long id, string title, int format, byte[] content, string modified)
            {
                string body = "", labels = "";
                if (format == NoteRecord.FormatMarkdown) body = MarkdownNote.Decode(content);
                else if (content.Length > 0 && ReadNote(content) is { } note) (body, labels) = (NoteText.Of(note), NoteText.OfSketches(note, GetAttachment));
                Do("UPDATE notes SET title = $a, format = $b, content = $c, plain = $d, modified = $e WHERE id = $f",
                    title, format, content.Length == 0 ? DBNull.Value : content, labels.Length == 0 ? body : body + "\n" + labels, modified, id);
                SetLinks(id, WikiLinks.Parse(body), tx);
            }

            private static NoteNode? ReadNote(byte[] content)
            {
                try { return NotePackage.Read(content); }
                catch (InvalidDataException) { return null; }
            }

            // ---- Pictures, drawings and recordings ----

            /// <summary>The pictures of a text that is about to be replaced. A copy made in the same pass can need them.</summary>
            private void Keep(long id)
            {
                if (LoadContent(id) is not { } content) return;
                foreach (var file in NoteParts.TakeOut(content).Files)
                    if (file is { Payload: null, Bytes: { } bytes }) _pictures[file.Hash] = bytes;
            }

            private byte[]? Picture(string hash)
            {
                if (_pictures.TryGetValue(hash, out var kept)) return kept;
                if ((FileHere(hash) ?? PictureOf(db, hash)) is not { } found) return null;
                return _pictures[hash] = found;
            }

            private byte[]? FileHere(string hash) => Read("SELECT bytes FROM sync_files WHERE hash = $a", r => (byte[])r.GetValue(0), hash).FirstOrDefault();

            private void Needs(SyncId note, IReadOnlyList<NoteFile> files)
            {
                Do("DELETE FROM sync_needs WHERE uid = $a AND kind < 3", note.ToString());
                foreach (var file in files)
                    Do("INSERT OR IGNORE INTO sync_needs(uid, hash, kind, missing) VALUES ($a, $b, $c, $d)", note.ToString(), file.Hash, (int?)file.Payload ?? 0,
                        (file.Payload == null ? file.Bytes == null : GetAttachment(file.Hash) == null) ? 1 : 0);
            }

            private bool AnyMissing(SyncId note) => Read("SELECT 1 FROM sync_needs WHERE uid = $a AND kind < 3 AND missing = 1 LIMIT 1", _ => true, note.ToString()).Count > 0;

            /// <summary>Puts what has arrived into every note that shows a gray picture for it, wherever it was moved or copied to.</summary>
            private void PlaceFiles()
            {
                var busy = new HashSet<string>(arrived.Busy.Select(NoteSyncId).OfType<string>());
                foreach (string uid in Read("SELECT DISTINCT uid FROM sync_needs d WHERE missing = 1 AND kind < 3 AND (hash IN (SELECT hash FROM sync_files) OR hash IN (SELECT hash FROM attachments) " +
                                            "OR EXISTS (SELECT 1 FROM sync_needs h WHERE h.hash = d.hash AND h.kind = d.kind AND h.missing = 0))", r => r.GetString(0)))
                {
                    if (busy.Contains(uid) || RowOf(SyncId.Parse(uid)) is not { } row || LoadContent(row.Id) is not { } content) continue;
                    var parts = NoteParts.TakeOut(content);
                    foreach (var file in parts.Files)
                        if (file.Payload is { } kind && GetAttachment(file.Hash) == null && FileHere(file.Hash) is { } payload)
                            PutAttachments([new Attachment(kind, payload, kind == AttachmentKind.Recording ? AudioCodec.DurationMs(payload) : 0)], tx);
                    if (parts.Files.Any(f => f.Payload == null && f.Bytes == null)) content = NoteParts.PutBack(parts.Text, hash => parts.Files.FirstOrDefault(f => f.Payload == null && f.Hash == hash)?.Bytes ?? Picture(hash));
                    Store(row.Id, row.Title, row.Format, content, row.Modified);
                    Needs(SyncId.Parse(uid), NoteParts.TakeOut(content).Files);
                    _notes.Add(row.Id);
                }
            }

            // ---- Reading and writing ----

            private static ItemName NotepadItem => new(Notepad, SyncId.Parse(CalculatedId(Notepad)));

            private Known Get(ItemName name)
            {
                if (_known.TryGetValue(name, out var known)) return known;
                known = new Known(name);
                foreach (var (state, waiting, dropped, send) in Read("SELECT state, waiting, dropped, send FROM sync_items WHERE kind = $a AND uid = $b",
                             r => (r.GetValue(0) as byte[], r.GetValue(1) as byte[], r.GetInt64(2) != 0, r.GetInt64(3) != 0), name.Kind, name.Id.ToString()))
                    (known.Item, known.Waiting, known.Dropped, known.Send) = (state == null ? null : SyncItem.Read(state), waiting == null ? null : SyncItem.Read(waiting), dropped, send);
                return _known[name] = known;
            }

            private IEnumerable<Known> All(string kind)
            {
                if (_allOf.Add(kind))
                    foreach (string uid in Read("SELECT uid FROM sync_items WHERE kind = $a", r => r.GetString(0), kind)) Get(new ItemName(kind, SyncId.Parse(uid)));
                return _known.Values.Where(k => k.Name.Kind == kind);
            }

            private bool Touched(string kind) => _known.Values.Any(k => k.Name.Kind == kind && k.Touched);

            private Row? RowOf(SyncId note) => Read("SELECT n.id, n.created, n.title, n.notebook, n.tags, n.modified, n.title_color, n.format, n.pinned, n.deleted, n.spellcheck, n.syntax " +
                "FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE s.uid = $a",
                r => new Row(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), (int)r.GetInt64(7), r.GetInt64(8) != 0, r.GetInt64(10) != 0, r.GetInt64(11) != 0, r.GetString(9)), note.ToString()).FirstOrDefault();

            // ---- Drawings and recordings from before 1.6.0 ----

            /// <summary>They are beside the note, which doesn't name them, so it would go to the others without them. It gets today's
            /// form as a save gives it, once, before anything of it is sent. Afterwards the app looks after them. The old text stays in the history.</summary>
            private void TakeOverOldNotes()
            {
                var busy = new HashSet<long>(arrived.Busy);
                foreach (string uid in Read("SELECT s.uid FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE (n.id IN (SELECT note_id FROM sketches) OR n.id IN (SELECT note_id FROM recordings)) " +
                                            "AND NOT EXISTS (SELECT 1 FROM sync_items i WHERE i.kind = $a AND i.uid = s.uid AND i.state IS NOT NULL) ORDER BY n.id", r => r.GetString(0), Note))
                {
                    if (RowOf(SyncId.Parse(uid)) is not { } row || row.Format != NoteRecord.FormatRich) continue;
                    if (busy.Contains(row.Id)) { _stay.Add(row.Id); continue; }
                    var note = LoadContent(row.Id) is { } content ? ReadNote(content) : NoteNode.Create(NodeKind.Section);
                    if (note == null)
                    {
                        _stay.Add(row.Id);
                        _behind.Add(row.Id);
                        continue;
                    }
                    var (taken, named, recordings) = OldAttachments.TakeOver(note, LoadSketches(row.Id), () => LoadOldRecordings(row.Id));
                    if (named.Count == 0) continue;
                    PutAttachments(named, tx);
                    Snapshot(row.Id, force: true, tx);
                    Store(row.Id, row.Title, row.Format, NotePackage.Write(taken), row.Modified);
                    if (recordings > 0) Do("DELETE FROM recordings WHERE note_id = $a", row.Id);   // the drawings' rows stay, as after a save, for the versions in the history
                    _notes.Add(row.Id);
                }
            }

            /// <summary>The group that a part names, as it was when the groups were last put together.</summary>
            private SyncId? GroupIn(SyncItem? item, string part) => item?.Shown(part)?.Here is { } id && ShownFor(new(Group, SyncId.From(id))) is { } shown && _groups.ContainsKey(shown) ? shown : null;

            /// <summary>A note's tags in the order it shows them. Of several that were joined, the place of the one that stays counts.</summary>
            private List<(SyncId Id, long Place)> TagsOf(SyncItem? note) =>
                [.. TagPartsOf(note).GroupBy(t => t.Shown).Select(t => t.OrderBy(p => p.Id.Equals(t.Key) ? 0 : 1).ThenBy(p => p.Place).First())
                    .Select(t => (t.Shown, t.Place)).OrderBy(t => t.Place).ThenBy(t => t.Shown)];

            private List<(SyncId Id, SyncId Shown, long Place)> TagPartsOf(SyncItem? note)
            {
                var found = new List<(SyncId, SyncId, long)>();
                foreach (string part in note?.Parts.Where(p => p.StartsWith(TagPart, StringComparison.Ordinal)) ?? [])
                    if (note?.Shown(part)?.Here is { } place && SyncId.Parse(part.Substring(TagPart.Length)) is var id && ShownFor(new(Tag, id)) is { } shown && _tags.ContainsKey(shown))
                        found.Add((id, shown, new SyncReader(place).Number()));
                return found;
            }

            private List<SyncId> TagsOfRow(Row row)
            {
                var found = new List<SyncId>();
                foreach (string name in SplitTags(row.Tags))
                {
                    if (TagSyncId(name) == null) Do("INSERT OR IGNORE INTO tags(name, color) VALUES ($a, $b)", name, NewTagColor);
                    if (TagSyncId(name) is { } uid && !found.Contains(SyncId.Parse(uid))) found.Add(SyncId.Parse(uid));
                }
                return found;
            }

            private string? NewGroup(string path)
            {
                EnsureGroupPath(path, tx);
                return GroupSyncId(path);
            }

            private string? RoleNow(string role) => GroupIn(Get(NotepadItem).Live, role) is { } group ? _groups[group].Path : null;

            /// <summary>A text that arrived, or null when its file isn't here or this version cannot read it.</summary>
            private SyncedText? TextOf(PartValue value) => (value.Here ?? (value.AsFile is { } file ? FileHere(SyncBytes.ToHex(file.Sha256)) : null)) is { } bytes ? SyncedText.Read(bytes) : null;

            private void Save()
            {
                foreach (var known in _known.Values.Where(k => k.Changed))
                {
                    string uid = known.Name.Id.ToString();
                    Do("INSERT OR REPLACE INTO sync_items(kind, uid, state, waiting, dropped, send) VALUES ($a, $b, $c, $d, $e, $f)", known.Name.Kind, uid,
                        known.Item is { } item ? item.ToBytes() : DBNull.Value, known.Waiting is { } waiting ? waiting.ToBytes() : DBNull.Value, known.Dropped ? 1 : 0, known.Send ? 1 : 0);
                    if (known.Name.Kind != Note) continue;
                    Do("DELETE FROM sync_needs WHERE uid = $a AND kind = 3", uid);
                    foreach (var file in new[] { known.Item, known.Waiting }.OfType<SyncItem>().SelectMany(i => i.Values(TextPart)).Select(v => v.AsFile).OfType<SyncFile>())
                    {
                        string hash = SyncBytes.ToHex(file.Sha256);
                        Do("INSERT OR IGNORE INTO sync_needs(uid, hash, kind, missing) VALUES ($a, $b, 3, $c)", uid, hash, FileHere(hash) == null ? 1 : 0);
                    }
                }
                // A file that has its place goes at once, and one that nothing asks for waits a while for its note.
                Do("DELETE FROM sync_files WHERE hash NOT IN (SELECT hash FROM sync_needs WHERE missing = 1 OR kind = 3) AND (hash IN (SELECT hash FROM sync_needs) OR since < $a)", Ts(DateTime.Now - UnusedFilesStay));
                Do("DELETE FROM sync_dirty");   // also what this pass itself wrote
                SetMeta("count", _count.ToString(CultureInfo.InvariantCulture));
                SweepAttachments(tx);
            }

            private string? Meta(string key) => Read("SELECT value FROM sync_meta WHERE key = $a", r => r.GetString(0), key).FirstOrDefault();
            private void SetMeta(string key, string value) => Do("INSERT OR REPLACE INTO sync_meta(key, value) VALUES ($a, $b)", key, value);

            private void Do(string sql, params object[] values)
            {
                using var cmd = SyncCommand(db, sql, values);
                cmd.ExecuteNonQuery();
            }

            private List<T> Read<T>(string sql, Func<SqliteDataReader, T> row, params object[] values)
            {
                var found = new List<T>();
                using var cmd = SyncCommand(db, sql, values);
                using var r = cmd.ExecuteReader();
                while (r.Read()) found.Add(row(r));
                return found;
            }

            private static byte[]? Utf(string text) => text.Length == 0 ? null : Encoding.UTF8.GetBytes(text);
            private static string Utf(byte[]? bytes) => bytes == null ? "" : Encoding.UTF8.GetString(bytes);
            private static bool Equal(byte[]? a, byte[]? b) => a == null || b == null ? a == b : SyncBytes.Compare(a, b) == 0;

            private static byte[] Numbered(long number)
            {
                var to = new MemoryStream();
                to.Number(number);
                return to.ToArray();
            }
        }
    }
}
