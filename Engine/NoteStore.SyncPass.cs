using System.Text;
using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;

namespace KillerNotes.Services
{
    public static partial class NoteStore
    {
        // What a pass compares and writes. The rest of the class is in NoteStore.SyncedNotepad.cs.
        internal sealed partial class SyncedNotepad
        {
            // The names of the kinds and parts are in every device's data. None of them may ever change its meaning.
            private const string Note = "note", Group = "group", Tag = "tag", Notepad = "notepad";
            private const string TextPart = "text", Created = "created", InGroup = "group", TagPart = "tag:", Pinned = "pin", Spelling = "spelling", Syntax = "syntax", Color = "color", Trashed = "trash", Name = "name", Parent = "parent", Into = "into";
            internal const string Templates = "templates", Daily = "daily";
            private const string NewTagColor = "#50AEE8";   // for a tag that only a note knew, and for one that nobody gave a color. It may never change either: a state says nothing then.
            private const string WrongSpelling = "respell";   // in sync_meta: a note has its group or tags in another spelling than they have themselves

            private sealed record Row(long Id, string Created, string Title, string Group, string Tags, string Modified, string Color, int Format, bool Pinned, bool Spelling, bool Syntax, string Deleted);
            private sealed record GroupNow(SyncId Id, string Leaf, SyncId? Parent, string Color, string Path);
            private sealed record TagNow(SyncId Id, string Name, string Color);

            // The groups and tags as the states say, and which of them are shown as another one because they have the same name.
            private Dictionary<SyncId, GroupNow> _groups = [];
            private Dictionary<SyncId, TagNow> _tags = [];
            private readonly Dictionary<ItemName, SyncId> _joined = [];
            private bool _listsStale = true, _rewriteLists, _listsWritten;
            private GroupRoles? _roles;

            private static bool IsOurs(string kind) => kind is Note or Group or Tag or Notepad;

            // ---- What changed here ----

            /// <summary>What the notepad says that the book doesn't, as steps. The book has to get every one of them before the
            /// transaction ends, and the loop asks until nothing is left.</summary>
            public IReadOnlyList<IReadOnlyList<ItemChange>> Changes()
            {
                _ = Open;
                if (_reported.Count > 0) throw new InvalidOperationException("The book never got the steps before these.");
                _compared = true;
                var steps = new List<IReadOnlyList<ItemChange>>();
                var goesToo = new List<ItemName>();
                var stayOnTop = new HashSet<ItemName>();

                // The first pass has the whole notepad to tell, and the loop can end a transaction only between two calls. So notes
                // that no device has ever named go first, some at a time. There is nothing to compare them with, and nothing comes
                // back to write. Everything else goes at once: groups written while one of them wasn't reported would undo that one.
                while (NeverNamed() is { Count: > 0 } some)
                {
                    TakeOverOldNotes(some);
                    foreach (string uid in some)
                    {
                        FromNote(new(Note, SyncId.Parse(uid)), text: true, byHand: false);
                        Do("DELETE FROM sync_dirty WHERE kind = $a AND uid = $b", Note, uid);
                    }
                    if (_rewriteLists) RewriteListsLater();
                    if (steps.Count > 0) return steps;
                }

                if (!_asked)
                {
                    (_asked, _roles) = (true, Roles());
                    TakeOverOldNotes();
                }
                if (Meta(WrongSpelling) != null)
                {
                    _rewriteLists = true;
                    Do("DELETE FROM sync_meta WHERE key = $a", WrongSpelling);
                }
                // No state changes in here, so everything is compared with the groups and tags as they were after the last pass.
                foreach (var note in Read("SELECT uid, max(what = 'text'), max(what = 'gone') FROM sync_dirty WHERE kind = $a GROUP BY uid", r => (Uid: r.GetString(0), Text: r.GetInt64(1) != 0, ByHand: r.GetInt64(2) != 0), Note))
                    FromNote(new(Note, SyncId.Parse(note.Uid)), note.Text, note.ByHand);
                FromRoles();
                FromCircles();
                // Read again, because a note or a group can have named a group or tag that nothing else knew.
                var done = new HashSet<ItemName>();
                while (Read("SELECT DISTINCT kind, uid FROM sync_dirty WHERE kind <> $a", r => new ItemName(r.GetString(0), SyncId.Parse(r.GetString(1))), Note).Where(done.Add).ToList() is { Count: > 0 } more)
                    foreach (var name in more)
                        if (name.Kind == Group) FromGroup(name); else FromTag(name);
                foreach (var name in goesToo.Where(n => !_reported.ContainsKey(n)).ToList()) Report(ItemChange.Delete(name));
                ExtractOld();
                ForgetDirty();
                return steps;

                void Report(params ItemChange[] together)
                {
                    var step = new List<ItemChange>();
                    foreach (var change in together)
                    {
                        if (_reported.ContainsKey(change.Name)) continue;
                        var rows = change.Parts.Length > 0 && Shown(Live(change.Name)) is { } before ? before : [];
                        foreach (var part in change.Parts)
                            if (part.Value.IsNone) rows.Remove(part.Name); else rows[part.Name] = part.Value;
                        _reported.Add(change.Name, rows);
                        step.Add(change);
                    }
                    if (step.Count > 0) steps.Add(step);
                }

                void Wrote(ItemName name, List<PartChange> changes)
                {
                    if (changes.Count > 0) Report(ItemChange.Write(name, [.. changes]));
                }

                void FromNote(ItemName name, bool text, bool byHand)
                {
                    var old = Live(name);
                    if (RowOf(name.Id) is not { } row)
                    {
                        Do("DELETE FROM sync_needs WHERE uid = $a", name.Id.ToString());
                        if (old == null) return;
                        // Only what somebody deletes is gone everywhere. What the trash lets go after its days, or an older version took
                        // away, is gone from here, and so is what was made after a backup that everybody goes back to. The others have
                        // it in their trash. If they haven't heard of that yet, they do now, and nobody knows anymore since when.
                        if (byHand) { Report(ItemChange.Delete(name)); return; }
                        SetDropped(name, true);
                        if (old.Shown(Trashed)?.Here == null) Report(ItemChange.Write(name, new PartChange(Trashed, PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes(Ts(DateTime.Now))))));
                        return;
                    }
                    if (_stay.Contains(row.Id) || IsUntouched(name, row)) return;
                    SetDropped(name, false);

                    var changes = new List<PartChange>();
                    Last(changes, old, Created, Utf(row.Created));
                    Last(changes, old, Pinned, row.Pinned ? [1] : null);
                    Last(changes, old, Spelling, row.Spelling ? [1] : null);
                    Last(changes, old, Syntax, row.Syntax ? [1] : null);
                    Last(changes, old, Color, Utf(row.Color));
                    Last(changes, old, Trashed, Utf(row.Deleted));

                    byte[]? group = row.Group.Length == 0 ? null : (GroupSyncId(row.Group) ?? NewGroup(row.Group)) is { } uid ? SyncId.Parse(uid).ToBytes() : null;
                    byte[]? shown = GroupIn(old, InGroup)?.ToBytes();
                    if (shown == null && old?.Shown(InGroup)?.Here is { } named && ReadId(named) is { } newGroup && OnlyInRows(Group, newGroup)) shown = named;
                    if (!Equal(group, shown)) changes.Add(new(InGroup, PartType.Last, group == null ? PartValue.None : PartValue.Of(group)));

                    var tags = TagsOfRow(row);
                    if (Spelled(row.Group) != row.Group || row.Tags != string.Join(", ", tags.SelectMany(t => Read("SELECT t.name FROM tags t JOIN sync_tags s ON s.name = t.name WHERE s.uid = $a", r => r.GetString(0), t.ToString())))) _rewriteLists = true;
                    var had = TagsOf(old, inRows: true);
                    foreach (var tag in TagPartsOf(old, inRows: true).Where(t => !tags.Contains(t.Shown))) changes.Add(new(TagPart + tag.Id, PartType.Last, PartValue.None));
                    // A new tag comes after the others, so it is the only one written. Another order gives each its place again.
                    var stay = had.Where(t => tags.Contains(t.Id)).ToList();
                    bool inOrder = stay.Select(t => t.Id).SequenceEqual(tags.Take(stay.Count));
                    long place = inOrder ? stay.Select(t => t.Place + 1).DefaultIfEmpty(0).Max() : 0;
                    foreach (var tag in inOrder ? tags.Skip(stay.Count) : tags) changes.Add(new(TagPart + tag, PartType.Last, PartValue.Of(Numbered(place++))));

                    if (text || old == null)
                    {
                        var (bytes, value, files) = SyncedText.Of(row.Title, row.Format, row.Modified, LoadContent(row.Id));
                        // The same text with newly packed pictures is no change. The files that the state names are looked after until everybody has them.
                        if (old?.Shown(TextPart) is not { } stored || !value.SameAs(stored))
                        {
                            if (value.AsFile != null) Do("INSERT OR IGNORE INTO sync_files(hash, since, bytes) VALUES ($a, '', $b)", Attachments.HashOf(bytes), bytes);
                            changes.Add(new(TextPart, PartType.Keep, value));
                        }
                        Needs(name.Id, files);
                    }
                    Wrote(name, changes);
                }

                void FromGroup(ItemName name)
                {
                    var row = Read("SELECT g.name, g.color FROM groups g JOIN sync_groups s ON s.name = g.name WHERE s.uid = $a", r => (Path: r.GetString(0), Color: r.GetString(1)), name.Id.ToString());
                    if (row.Count == 0)
                    {
                        Gone(name);
                        return;
                    }
                    var changes = new List<PartChange>();
                    var old = Live(name);
                    Lists();
                    GroupNow? shown = old != null && _groups.TryGetValue(name.Id, out var now) ? now : null;
                    string leaf = GroupNameOf(row[0].Path), above = GroupParentOf(row[0].Path);
                    bool renamed = leaf != shown?.Leaf;
                    if (renamed) Named(changes, old, leaf);
                    byte[]? parent = above.Length == 0 ? null : (GroupSyncId(above) ?? NewGroup(above)) is { } uid ? SyncId.Parse(uid).ToBytes() : null;
                    bool moved = !Equal(parent, shown?.Parent?.ToBytes());
                    if (moved || stayOnTop.Contains(name)) changes.Add(new(Parent, PartType.Last, parent == null ? PartValue.None : PartValue.Of(parent)));
                    if (Spelled(above) != above) _rewriteLists = true;
                    WroteForAll(name, changes, renamed || moved, row[0].Color, shown?.Color ?? "");
                }

                void FromTag(ItemName name)
                {
                    var row = Read("SELECT t.name, t.color FROM tags t JOIN sync_tags s ON s.name = t.name WHERE s.uid = $a", r => (Name: r.GetString(0), Color: r.GetString(1)), name.Id.ToString());
                    if (row.Count == 0)
                    {
                        Gone(name);
                        return;
                    }
                    // Every new notepad has the default tags. When it joins others, theirs count, or it would bring back the ones they
                    // deleted and undo the names and colors they gave them.
                    if (Get(name) is { State: null, Held: not null } && DefaultTags.Contains(row[0]) && !IsUsed(row[0].Name)) return;
                    var changes = new List<PartChange>();
                    var old = Live(name);
                    Lists();
                    TagNow? shown = old != null && _tags.TryGetValue(name.Id, out var now) ? now : null;
                    bool renamed = row[0].Name != shown?.Name;
                    if (renamed) Named(changes, old, row[0].Name);
                    // A new one in the color that a tag has without one says nothing about it. Another device can have given it one.
                    WroteForAll(name, changes, renamed, row[0].Color, shown?.Color ?? NewTagColor);
                }

                // What somebody does to a group or tag is meant for every one that is shown as it. The notepad knows them by name, so of
                // two with the same name only one is shown, the one with the lowest ID. Nobody hears of that before somebody gives it
                // another name or place here. Two can have one name only because a change is still arriving, and it can take days until
                // the rest of it is there. If that had been written down, they would be one for good, and somebody's rename undone.
                // From then on the item of the other one says where it went, and a device that hasn't heard of it can still put a note into it.
                void WroteForAll(ItemName name, List<PartChange> changes, bool goAlong, string color, string shown)
                {
                    var old = Live(name);
                    bool cleared = color.Length == 0 && shown.Length > 0;
                    if (color != shown) Last(changes, old, Color, Utf(color));
                    var step = new List<ItemChange>();
                    if (changes.Count > 0) step.Add(ItemChange.Write(name, [.. changes]));
                    foreach (var other in old != null && (goAlong || cleared) ? Names("WHERE kind = $a", name.Kind).Where(n => !n.Equals(name) && ShownFor(n)?.Equals(name.Id) == true).ToList() : [])
                    {
                        var more = new List<PartChange>();
                        if (goAlong && _joined.ContainsKey(other)) Last(more, Live(other), Into, name.Id.ToBytes());
                        if (cleared) Last(more, Live(other), Color, null);
                        if (more.Count > 0) step.Add(ItemChange.Write(other, [.. more]));
                    }
                    Report([.. step]);
                }

                // Two groups that were moved into each other are shown with one of them on top. When somebody moves another one out of
                // the circle, the one on top would go back in, so it is written as well. Not before that, because half of somebody's
                // move looks the same.
                void FromCircles()
                {
                    var changed = Read("SELECT s.uid, g.parent FROM sync_dirty d JOIN sync_groups s ON s.uid = d.uid JOIN groups g ON g.name = s.name WHERE d.kind = $a", r => (Id: SyncId.Parse(r.GetString(0)), Above: r.GetString(1)), Group);
                    if (changed.Count == 0) return;
                    Lists();
                    var moved = new HashSet<SyncId>(changed.Where(c => _groups.TryGetValue(c.Id, out var now) && (c.Above.Length == 0 ? null : GroupSyncId(c.Above) ?? "") != now.Parent?.ToString()).Select(c => c.Id));
                    if (moved.Count == 0) return;
                    foreach (var top in _groups.Values.Where(g => g.Parent == null).Select(g => g.Id).ToList())
                    {
                        var circle = new HashSet<SyncId>();
                        for (SyncId? at = top; at is { } id && circle.Add(id);) at = GroupIn(Live(new(Group, id)), Parent);
                        if (circle.Count < 2 || !circle.Overlaps(moved)) continue;
                        stayOnTop.Add(new(Group, top));
                        Do("INSERT OR IGNORE INTO sync_dirty(kind, uid, what) VALUES ($a, $b, 'row')", Group, top.ToString());
                    }
                }

                bool IsUsed(string tag) => Read("SELECT tags FROM notes WHERE tags <> ''", r => r.GetString(0)).Any(t => SplitTags(t).Any(n => SameName(n) == SameName(tag)));

                // A group or tag goes with every one that was joined into it. One of those by itself never had a row to lose.
                void Gone(ItemName name)
                {
                    Lists();
                    if (ShownFor(name)?.Equals(name.Id) != true) return;
                    goesToo.AddRange(Names("WHERE kind = $a", name.Kind).Where(n => n.Equals(name) || ShownFor(n) is { } shown && shown.Equals(name.Id)));
                }

                // One that stands by itself, because what it was joined into is gone, does so for good under a name of its own.
                static void Named(List<PartChange> changes, SyncItem? old, string name)
                {
                    changes.Add(new(Name, PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes(name))));
                    if (old?.Shown(Into)?.Here != null) changes.Add(new(Into, PartType.Last, PartValue.None));
                }

                void FromRoles()
                {
                    if (_roles is not { } roles) return;
                    var changes = new List<PartChange>();
                    foreach (var (part, path) in new[] { (Templates, roles.Templates), (Daily, roles.Daily) })
                    {
                        string? chosen = path == null ? "" : GroupSyncId(path);
                        // A path that no group has is one the app hasn't heard is gone. The same choice as last time says nothing new.
                        if (chosen == null || chosen == (Meta(part) ?? "")) continue;
                        SetMeta(part, chosen);
                        string shown = GroupIn(Live(NotepadItem), part)?.ToString() ?? "";
                        if (chosen != shown) changes.Add(new(part, PartType.Last, chosen.Length == 0 ? PartValue.None : PartValue.Of(SyncId.Parse(chosen).ToBytes())));
                    }
                    Wrote(NotepadItem, changes);
                }
            }

            /// <summary>A new note that nobody has done anything with, such as the one a new notepad opens with. It stays here, or each
            /// device that joins would bring one more, and be asked first whether the two notepads shall become one.</summary>
            private bool IsUntouched(ItemName name, Row row) => (row.Title.Length == 0 || row.Title == NoTitle()) && row.Group.Length + row.Tags.Length + row.Color.Length == 0 && !row.Pinned
                && Get(name)?.State == null && LoadContent(row.Id) is null or { Length: 0 };

            /// <summary>How many notes another device would get, as somebody counts them in the list. Outside of a transaction.</summary>
            internal int NotesToShare()
            {
                if (!HasSyncIds) return 0;
                int here = Read("SELECT 1 FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.deleted = ''", _ => true).Count;
                return here - Read("SELECT s.uid FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.deleted = '' AND n.title IN ('', $a)", r => SyncId.Parse(r.GetString(0)), NoTitle())
                    .Count(id => RowOf(id) is { } row && IsUntouched(new(Note, id), row));
            }

            // What isn't set has no part. A part is only taken away when it was there, or a device that joins would clear it for all.
            private static void Last(List<PartChange> changes, SyncItem? old, string part, byte[]? now)
            {
                if (!Equal(now, old?.Shown(part)?.Here)) changes.Add(new(part, PartType.Last, now == null ? PartValue.None : PartValue.Of(now)));
            }

            /// <summary>Not before everything that was changed here is reported, which can be in another transaction.</summary>
            private void RewriteListsLater()
            {
                SetMeta(WrongSpelling, "1");
                _rewriteLists = false;
            }

            private List<string> NeverNamed() => Read("SELECT DISTINCT uid FROM sync_dirty d WHERE kind = $a AND NOT EXISTS (SELECT 1 FROM sync_items i WHERE i.kind = d.kind AND i.uid = d.uid) LIMIT $b", r => r.GetString(0), Note, NewNotesAtOnce);

            /// <summary>About how many notes, groups and tags were changed here since the last pass.</summary>
            public int NotReported() => (int)Read("SELECT count(*) FROM (SELECT DISTINCT kind, uid FROM sync_dirty)", r => r.GetInt64(0))[0];

            // ---- What arrived ----

            /// <summary>What somebody would miss, so the loop asks before many of them disappear at once: the notes that aren't in the trash.</summary>
            public bool Counts(SyncItem item) => item.Kind == Note && !item.Deleted && item.Shown(Trashed)?.Here == null;

            /// <summary>Whether an item can be shown now, as it would become.</summary>
            public bool Ready(SyncItem item)
            {
                if (!IsOurs(item.Kind)) return true;
                if (_reported.Count > 0 || AnyDirty()) return false;   // it would take the place of something that nobody has heard of
                if (item.Kind != Note) return true;
                if (IsBusy(item.Id.ToString())) return false;
                // A note here without a state is in the form from before 1.6.0 and couldn't be taken over. Nothing may replace it.
                // Or it's an empty one that this copy of the notepad got before somebody wrote into it elsewhere.
                if (Get(item.Name)?.State == null && RowOf(item.Id) is { } row
                    && (_stay.Contains(row.Id) || !IsUntouched(item.Name, row) || (item.Deleted || IsAway(item)) && ListHistory(row.Id).Count > 0)) return false;   // its earlier versions would go too
                return item.Deleted || IsAway(item) || item.Shown(TextPart) != null && item.Shown(Created) is { IsNone: false } && item.Values(TextPart).All(v => TextOf(v) != null);
            }

            /// <summary>Writes what the book shows into the notepad. What the notepad has already is left alone, and so is a kind that a newer version made.</summary>
            public void Write(IReadOnlyList<SyncItem> items)
            {
                _ = Open;
                foreach (var item in items)
                {
                    if (!IsOurs(item.Kind)) continue;
                    // One that has no state here is one that nobody ever wrote. See below.
                    if (Get(item.Name)?.State is { } state ? !Same(state, item) : !item.Deleted || item.Seen.Count + item.Gone.Count > 0) throw new InvalidOperationException("The book says something else.");
                    // Somebody worked on in a backup, and the newer long text of that note isn't here yet. Then the book doesn't take
                    // the change, which goes into a copy, and the note gets back what the backup says.
                    if (_reported.TryGetValue(item.Name, out var found))
                    {
                        _reported.Remove(item.Name);
                        _rows[item.Name] = found;
                    }
                    _toWrite.Add(item.Name);
                }
                // Groups are written all at once. Before the book has every change made here, that would undo the others.
                if (_reported.Count == 0) WriteWaiting();
            }

            private Dictionary<string, PartValue>? ShownInRows(ItemName name) => _rows.TryGetValue(name, out var shown) ? shown : Shown(Get(name)?.State);

            private void WriteWaiting()
            {
                var items = _toWrite.Select(n => Get(n)?.State).OfType<SyncItem>().Where(i => !Shows(ShownInRows(i.Name), i)).ToList();
                // The backup is from before anybody had named this note. All of it is in the copy, and the note comes with its newer text.
                var goes = _toWrite.Where(n => n.Kind == Note && Get(n)?.State == null).ToList();
                if (items.Count == 0 && goes.Count == 0 && !_rewriteLists) { _toWrite.Clear(); return; }
                if (AnyDirty()) throw new InvalidOperationException("Something was changed here that the book hasn't heard of.");
                bool lists = _rewriteLists || items.Any(i => i.Kind is Group or Tag);
                _toWrite.Clear();
                _rewriteLists = false;
                ExtractOld();   // the triggers keep only the first text of each note
                Lists();
                if (lists)
                {
                    WriteGroups();
                    WriteTags();
                    _listsWritten = true;
                }
                foreach (var name in goes)
                {
                    TakeAway(name.Id, RowOf(name.Id));
                    _rows.Remove(name);
                }
                foreach (var item in items.Where(i => i.Kind == Note)) WriteNote(item);
                if (lists) WriteNames();
                ForgetDirty();   // only what this wrote itself
                foreach (var item in items) _rows[item.Name] = Shown(item);
            }

            // ---- Groups and tags ----

            /// <summary>Brings the groups and tags up to date with the states.</summary>
            private void Lists()
            {
                if (!_listsStale) return;
                _joined.Clear();
                do _groups = GroupsNow(); while (Join(Group, _groups.Values.GroupBy(g => SameName(g.Path), g => g.Id)));
                do _tags = TagsNow(); while (Join(Tag, _tags.Values.GroupBy(t => SameName(t.Name), t => t.Id)));
                _listsStale = false;

                // The one with the lowest ID stays, so every device comes to the same result.
                bool Join(string kind, IEnumerable<IGrouping<string, SyncId>> names)
                {
                    bool any = false;
                    foreach (var same in names.Select(n => n.OrderBy(id => id).ToList()).Where(n => n.Count > 1).ToList())
                    {
                        foreach (var goes in same.Skip(1)) _joined[new(kind, goes)] = same[0];
                        any = true;
                    }
                    return any;
                }
            }

            /// <summary>The groups as the states say, with their paths. Every device has to come to the same result.</summary>
            private Dictionary<SyncId, GroupNow> GroupsNow()
            {
                var live = AllShown(Group);
                // A group whose parent is gone is on top.
                var parents = live.ToDictionary(g => g.Key, g => ReadId(g.Value.Shown(Parent)?.Here) is { } id ? ShownFor(new(Group, id)) : null);
                // Two groups that were moved into each other: the one with the lowest ID comes out on top.
                foreach (var start in live.Keys.OrderBy(id => id))
                {
                    var seen = new HashSet<SyncId> { start };
                    for (var at = parents[start]; at is { } above; at = parents[above])
                        if (above.Equals(start)) { parents[start] = null; break; }
                        else if (!seen.Add(above)) break;
                }
                var made = new Dictionary<SyncId, GroupNow>();
                var colors = ColorsNow(Group);
                foreach (var id in live.Keys) Make(id);
                return made;

                GroupNow Make(SyncId id)
                {
                    if (made.TryGetValue(id, out var done)) return done;
                    string leaf = Utf(live[id].Shown(Name)?.Here).Replace(GroupSep, " ");
                    if (leaf.Trim().Length == 0) leaf = "?";
                    var above = parents[id] is { } parent ? Make(parent) : null;
                    return made[id] = new GroupNow(id, leaf, above?.Id, colors.TryGetValue(id, out string? color) ? color : "", GroupPath(above?.Path ?? "", leaf));
                }
            }

            private Dictionary<SyncId, TagNow> TagsNow()
            {
                var colors = ColorsNow(Tag);
                return AllShown(Tag).ToDictionary(t => t.Key, t =>
                {
                    string name = Utf(t.Value.Shown(Name)?.Here).Replace(',', ' ').Trim();
                    return new TagNow(t.Key, name.Length == 0 ? "?" : name, colors.TryGetValue(t.Key, out string? color) ? color : NewTagColor);
                });
            }

            /// <summary>The colors of the groups or tags that have one: their own, or else that of one with the same name, which isn't shown.</summary>
            private Dictionary<SyncId, string> ColorsNow(string kind)
            {
                var found = new Dictionary<SyncId, string>();
                foreach (var name in Names("WHERE kind = $a", kind))   // the lowest ID first, and that is the one that's shown
                    if (Utf(Live(name)?.Shown(Color)?.Here) is { Length: > 0 } color && ShownFor(name) is { } shown && !found.ContainsKey(shown)) found.Add(shown, color);
                return found;
            }

            private Dictionary<SyncId, SyncItem> AllShown(string kind) => Names("WHERE kind = $a", kind).Where(n => ShownFor(n) is { } id && id.Equals(n.Id))
                .ToDictionary(n => n.Id, n => Live(n) ?? throw new InvalidOperationException("The group or tag is gone."));

            /// <summary>The group or tag that an ID stands for: itself, or the one it was joined into. When that one is gone, because
            /// somebody deleted it who hadn't heard of the join, it stands for itself again. Null when nothing is left.</summary>
            private SyncId? ShownFor(ItemName name)
            {
                if (Live(name) is not { } item) return null;
                // Only ever into a lower ID, so this comes to an end whatever arrives.
                SyncId? into = _joined.TryGetValue(name, out var stays) ? stays : ReadId(item.Shown(Into)?.Here);
                if (into is { } other && other.CompareTo(name.Id) < 0 && ShownFor(new(name.Kind, other)) is { } shown) return shown;
                return item.Shown(Name)?.Here != null ? name.Id : null;
            }

            private void WriteGroups()
            {
                var rows = Read("SELECT s.uid, g.name, g.parent, g.color FROM groups g JOIN sync_groups s ON s.name = g.name", r => (Id: SyncId.Parse(r.GetString(0)), Path: r.GetString(1), Parent: r.GetString(2), Color: r.GetString(3)));
                var renamed = rows.Where(r => !_groups.TryGetValue(r.Id, out var now) || now.Path != r.Path).ToDictionary(r => SameName(r.Path), r => ShownFor(new(Group, r.Id)) is { } id ? _groups[id].Path
                    : _groups.Values.FirstOrDefault(g => SameName(g.Path) == SameName(r.Path))?.Path ?? "");   // one with the same name took its place
                foreach (var row in rows)
                    if (!_groups.ContainsKey(row.Id)) DeleteRow(Group, row.Id, row.Path);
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
                // Also for a note that has no state. The others are compared with their states afterwards.
                foreach (var (id, path) in Read("SELECT id, notebook FROM notes WHERE notebook <> ''", r => (r.GetInt64(0), r.GetString(1))))
                    if (renamed.TryGetValue(SameName(path), out string? now)) Do("UPDATE notes SET notebook = $a WHERE id = $b", now, id);
            }

            private void WriteTags()
            {
                var rows = Read("SELECT s.uid, t.name, t.color FROM tags t JOIN sync_tags s ON s.name = t.name", r => (Id: SyncId.Parse(r.GetString(0)), Name: r.GetString(1), Color: r.GetString(2)));
                var renamed = rows.Where(r => !_tags.TryGetValue(r.Id, out var now) || now.Name != r.Name).ToDictionary(r => SameName(r.Name), r => ShownFor(new(Tag, r.Id)) is { } id ? _tags[id].Name
                    : _tags.Values.FirstOrDefault(t => SameName(t.Name) == SameName(r.Name))?.Name);
                foreach (var row in rows)
                    if (!_tags.ContainsKey(row.Id)) DeleteRow(Tag, row.Id, row.Name);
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

            // One that was joined into another isn't deleted, and its notes belong to the other one now. A new one of its old name
            // would find its ID, stand by itself again, and take those notes along.
            private void DeleteRow(string kind, SyncId id, string name)
            {
                Do($"DELETE FROM {kind}s WHERE name = $a", name);
                if (Live(new(kind, id)) != null) Do($"UPDATE sync_{kind}s SET name = NULL WHERE uid = $a", id.ToString());
            }

            // The row with the ID comes first, so that the trigger finds the name taken and gives out none.
            private void GiveId(string table, SyncId id, string name)
            {
                Do($"UPDATE sync_{table} SET name = NULL WHERE name = $a", name);
                Do($"INSERT OR REPLACE INTO sync_{table}(uid, name) VALUES ($a, $b)", id.ToString(), name);
            }

            /// <summary>The group and tags of every note, after groups or tags have changed.</summary>
            private void WriteNames()
            {
                foreach (var (id, uid, group, tags) in Read("SELECT n.id, s.uid, n.notebook, n.tags FROM notes n JOIN sync_notes s ON s.note_id = n.id AND s.created = n.created", r => (r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3))))
                {
                    if (Live(new(Note, SyncId.Parse(uid))) is not { } item || (GroupPathOf(item), TagNamesOf(item)) is var now && now == (group, tags)) continue;
                    Do("UPDATE notes SET notebook = $a, tags = $b WHERE id = $c", now.Item1, now.Item2, id);
                    _notes.Add(id);
                }
            }

            private string GroupPathOf(SyncItem note) => GroupIn(note, InGroup) is { } inside ? _groups[inside].Path : "";
            private string TagNamesOf(SyncItem note) => string.Join(", ", TagsOf(note).Select(t => _tags[t.Id].Name));

            // ---- Notes ----

            private void WriteNote(SyncItem item)
            {
                var row = RowOf(item.Id);
                if (item.Deleted)
                {
                    SetDropped(item.Name, false);
                    TakeAway(item.Id, row);
                    return;
                }
                string color = Utf(item.Shown(Color)?.Here), trashed = Utf(item.Shown(Trashed)?.Here);
                if (row == null && IsDropped(item.Name))
                {
                    if (trashed.Length > 0) return;
                    SetDropped(item.Name, false);   // somebody took it out of the trash
                }
                string group = GroupPathOf(item), tags = TagNamesOf(item);
                bool pinned = item.Shown(Pinned)?.Here != null, spelling = item.Shown(Spelling)?.Here != null, syntax = item.Shown(Syntax)?.Here != null;
                var value = item.Shown(TextPart) ?? throw new InvalidOperationException("The note has no text.");

                bool isNew = row == null;
                if (row == null)
                {
                    long id = AllocateNoteId(Open);
                    string created = Utf(item.Shown(Created)?.Here);
                    Do("INSERT OR REPLACE INTO sync_notes(uid, note_id, created) VALUES ($a, $b, $c)", item.Id.ToString(), id, created);
                    long place = (_lastPlace ?? Read("SELECT COALESCE(MAX(sort_order), 0) FROM notes", r => r.GetInt64(0))[0]) + 1;
                    Do("INSERT INTO notes(id, title, created, modified, plain, sort_order) VALUES ($a, '', $b, $b, '', $c)", id, created, place);
                    _lastPlace = place;
                    row = new Row(id, created, "", "", "", "", "", 0, false, false, false, "");
                }
                if (row.Group != group || row.Tags != tags || row.Color != color || row.Pinned != pinned || row.Spelling != spelling || row.Syntax != syntax || row.Deleted != trashed)
                {
                    Do("UPDATE notes SET notebook = $a, tags = $b, title_color = $c, pinned = $d, spellcheck = $e, syntax = $f, deleted = $g WHERE id = $h", group, tags, color, pinned ? 1 : 0, spelling ? 1 : 0, syntax ? 1 : 0, trashed, row.Id);
                    _notes.Add(row.Id);
                }
                WriteText(item.Id, row, !isNew && ShownInRows(item.Name) is { } shown && shown.TryGetValue(TextPart, out var before) ? before : null, value);
            }

            private void TakeAway(SyncId note, Row? row)
            {
                if (row == null) return;
                Keep(row.Id);
                RemoveNote(row.Id, Open);
                Do("DELETE FROM sync_needs WHERE uid = $a", note.ToString());
                _notes.Add(row.Id);
            }

            /// <param name="before">The text that is in the row now.</param>
            private void WriteText(SyncId note, Row row, PartValue? before, PartValue value)
            {
                if (before != null && before.SameAs(value) && (value.Files.SequenceEqual(before.Files) || !AnyMissing(note)))
                {
                    if (TextOf(value) is { } same && same.Modified != row.Modified) Do("UPDATE notes SET modified = $a WHERE id = $b", same.Modified, row.Id);
                    return;
                }
                var text = TextOf(value) ?? throw new InvalidOperationException("The note's text is not there.");
                // A picture that the new text doesn't have stays in the history, however young the last version is.
                Snapshot(row.Id, force: before != null && before.Files.Any(f => !value.Files.Contains(f)), Open);
                Keep(row.Id);
                byte[] content = NoteParts.PutBack(text.Text, Picture);
                Store(row.Id, text.Title, text.Format, content, text.Modified);
                Needs(note, NoteParts.TakeOut(content).Files);
                _notes.Add(row.Id);
            }

            private void Store(long id, string title, int format, byte[] content, string modified)
            {
                string body = "", labels = "";
                if (format == NoteRecord.FormatMarkdown) body = MarkdownNote.Decode(content);
                else if (content.Length > 0 && ReadNote(content) is { } note) (body, labels) = (NoteText.Of(note), NoteText.OfSketches(note, GetAttachment));
                Do("UPDATE notes SET title = $a, format = $b, content = $c, plain = $d, modified = $e WHERE id = $f",
                    title, format, content.Length == 0 ? DBNull.Value : content, labels.Length == 0 ? body : body + "\n" + labels, modified, id);
                SetLinks(id, WikiLinks.Parse(body), Open);
            }

            private static NoteNode? ReadNote(byte[] content)
            {
                try { return NotePackage.Read(content); }
                catch (InvalidDataException) { return null; }
            }

            // ---- What this device's trash let go of ----

            /// <summary>The notes that are gone from here after their days in the trash. The others may still have them.</summary>
            public IReadOnlyList<ItemName> Dropped() => Names("WHERE dropped = 1");

            /// <summary>This device let go of it, and the others still have it in their trash. As soon as one of them takes it out, it's wanted here again.</summary>
            private bool IsAway(SyncItem item) => !item.Deleted && item.Shown(Trashed)?.Here != null && IsDropped(item.Name);

            private bool IsDropped(ItemName name) => Read("SELECT dropped FROM sync_items WHERE kind = $a AND uid = $b", r => r.GetInt64(0) != 0, name.Kind, name.Id.ToString()).FirstOrDefault();
            private void SetDropped(ItemName name, bool dropped) => Do("UPDATE sync_items SET dropped = $c WHERE kind = $a AND uid = $b AND dropped <> $c", name.Kind, name.Id.ToString(), dropped ? 1 : 0);

            // ---- Drawings and recordings from before 1.6.0 ----

            /// <summary>They are beside the note, which doesn't name them, so it would go to the others without them. It gets today's
            /// form as a save gives it, once, before anything of it is sent. Afterwards the app looks after them. The old text stays in the history.</summary>
            /// <param name="only">The notes it's about, or null for all.</param>
            private void TakeOverOldNotes(List<string>? only = null)
            {
                foreach (string uid in Read("SELECT s.uid FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE (n.id IN (SELECT note_id FROM sketches) OR n.id IN (SELECT note_id FROM recordings)) " +
                                            "AND NOT EXISTS (SELECT 1 FROM sync_items i WHERE i.kind = $a AND i.uid = s.uid AND i.state IS NOT NULL) ORDER BY n.id", r => r.GetString(0), Note))
                {
                    if (only?.Contains(uid) == false || RowOf(SyncId.Parse(uid)) is not { } row || row.Format != NoteRecord.FormatRich) continue;
                    if (IsBusy(uid)) { _stay.Add(row.Id); continue; }
                    var note = LoadContent(row.Id) is { } content ? ReadNote(content) : NoteNode.Create(NodeKind.Section);
                    if (note == null)
                    {
                        _stay.Add(row.Id);
                        _behind.Add(row.Id);
                        continue;
                    }
                    Do("INSERT OR IGNORE INTO sync_dirty(kind, uid, what) VALUES ($a, $b, 'text')", Note, uid);   // it can have had to stay until now
                    var (taken, named, recordings) = OldAttachments.TakeOver(note, LoadSketches(row.Id), () => LoadOldRecordings(row.Id));
                    if (named.Count == 0) continue;
                    PutAttachments(named, Open);
                    Snapshot(row.Id, force: true, Open);
                    Store(row.Id, row.Title, row.Format, NotePackage.Write(taken), row.Modified);
                    if (recordings > 0) Do("DELETE FROM recordings WHERE note_id = $a", row.Id);   // the drawings' rows stay, as after a save, for the versions in the history
                    _notes.Add(row.Id);
                }
            }

            // ---- Items and rows ----

            private static ItemName NotepadItem => new(Notepad, SyncId.Parse(CalculatedId(Notepad)));

            private SyncItem? Live(ItemName name) => Get(name)?.State is { Deleted: false } item ? item : null;

            private Row? RowOf(SyncId note) => Read("SELECT n.id, n.created, n.title, n.notebook, n.tags, n.modified, n.title_color, n.format, n.pinned, n.deleted, n.spellcheck, n.syntax " +
                "FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE s.uid = $a",
                r => new Row(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), (int)r.GetInt64(7), r.GetInt64(8) != 0, r.GetInt64(10) != 0, r.GetInt64(11) != 0, r.GetString(9)), note.ToString()).FirstOrDefault();

            /// <summary>The group that a part names, as the notepad shows it.</summary>
            private SyncId? GroupIn(SyncItem? item, string part)
            {
                Lists();
                return ReadId(item?.Shown(part)?.Here) is { } id && ShownFor(new(Group, id)) is { } shown && _groups.ContainsKey(shown) ? shown : null;
            }

            /// <summary>A note's tags in the order it shows them. Of several that were joined, the place of the one that stays counts.</summary>
            private List<(SyncId Id, long Place)> TagsOf(SyncItem? note, bool inRows = false) =>
                [.. TagPartsOf(note, inRows).GroupBy(t => t.Shown).Select(t => t.OrderBy(p => p.Id.Equals(t.Key) ? 0 : 1).ThenBy(p => p.Place).First())
                    .Select(t => (t.Shown, t.Place)).OrderBy(t => t.Place).ThenBy(t => t.Shown)];

            /// <param name="inRows">Also the tags that are <see cref="OnlyInRows"/>.</param>
            private List<(SyncId Id, SyncId Shown, long Place)> TagPartsOf(SyncItem? note, bool inRows = false)
            {
                Lists();
                var found = new List<(SyncId, SyncId, long)>();
                foreach (string part in note?.Parts.Where(p => p.StartsWith(TagPart, StringComparison.Ordinal)) ?? [])
                {
                    if (note?.Shown(part)?.Here is not { } place || ReadId(part.Substring(TagPart.Length)) is not { } id) continue;
                    if (ShownFor(new(Tag, id)) is { } shown && _tags.ContainsKey(shown)) found.Add((id, shown, ReadPlace(place)));
                    else if (inRows && OnlyInRows(Tag, id)) found.Add((id, id, ReadPlace(place)));
                }
                return found;
            }

            // Any device that belongs can send these, also a broken one. What can't be read is passed over, or no pass would ever end again.
            private static SyncId? ReadId(byte[]? bytes) => bytes?.Length == SyncId.Size ? SyncId.From(bytes) : null;
            private static SyncId? ReadId(string hex) => hex.Length == 2 * SyncId.Size ? ReadId(SyncBytes.FromHex(hex)) : null;
            /// <summary>A tag's place among a note's tags. One that can't be read, or that leaves no room behind it, is the first.</summary>
            private static long ReadPlace(byte[] bytes)
            {
                try { return new SyncReader(bytes).Number() is >= 0 and < int.MaxValue and var place ? place : 0; }
                catch (SyncFormatException) { return 0; }
            }

            /// <summary>A group or tag that was here, and that the book hasn't heard of. A new note can name one, because it's
            /// reported first. If somebody takes the note out of it before the next transaction, that is a change.</summary>
            private bool OnlyInRows(string kind, SyncId id) => Get(new(kind, id))?.State == null && Read($"SELECT 1 FROM sync_{kind}s WHERE uid = $a", _ => true, id.ToString()).Count > 0;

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

            /// <summary>A group's path as the group itself has it. A note, or a group inside it, can have it in capitals or without, and the
            /// other devices only hear which group it is. Then the lists are written again from the states.</summary>
            private string Spelled(string path) => Read("SELECT name FROM groups WHERE name = $a", r => r.GetString(0), path).FirstOrDefault() ?? path;

            private string? NewGroup(string path)
            {
                EnsureGroupPath(path, Open);
                return GroupSyncId(path);
            }

            private string? RoleNow(string role) => GroupIn(Live(NotepadItem), role) is { } group ? _groups[group].Path : null;

            /// <summary>A text that arrived, or null when its file isn't here or this version cannot read it.</summary>
            private SyncedText? TextOf(PartValue value) => (value.Here ?? (value.AsFile is { } file ? FileHere(SyncBytes.ToHex(file.Sha256)) : null)) is { } bytes ? SyncedText.Read(bytes) : null;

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
