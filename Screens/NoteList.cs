using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>One line of the panel's list. Bars are the colors of the groups it is in, outermost
    /// first; "" is a group without a color.</summary>
    internal abstract record ListRow(IReadOnlyList<string> Bars);

    internal sealed record GroupRow(string Path, string Name, int Count, bool Collapsed, string Color, IReadOnlyList<string> Bars) : ListRow(Bars);

    internal sealed record NoteRow(NoteRecord Note, IReadOnlyList<string> Bars) : ListRow(Bars);

    internal sealed record TrashRow(int Count, bool Collapsed) : ListRow([]);

    /// <summary>The notes in the order the Windows app lists them (Shell/Groups.cs): groups first, with
    /// the notes of each, then loose notes, then the trash.</summary>
    internal static class NoteList
    {
        internal static readonly string[] Sorts = ["created-desc", "created-asc", "title-asc", "title-desc", "custom"];

        internal static List<ListRow> Rows(string search, string sort, bool trashCollapsed, bool subgroupsOnTop = true)
        {
            bool searching = !string.IsNullOrWhiteSpace(search);
            var notes = NoteStore.List<NoteRecord>(searching ? search : null, sort).OrderByDescending(n => n.Pinned).ToList();
            // What was searched for is wanted in one list, not scattered over the groups.
            if (searching) return [.. notes.Select(n => new NoteRow(n, []))];

            var rows = new List<ListRow>();
            var groups = NoteStore.ListGroupTree();
            var known = groups.Select(g => g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string name in notes.Select(n => n.Notebook).Where(n => n.Length > 0 && !known.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                groups.Add((name, "", false, ""));
            // A group whose parent is gone is still shown, at the top.
            known = groups.Select(g => g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var children = groups.ToLookup(g => known.Contains(g.Parent) ? g.Parent : "", StringComparer.OrdinalIgnoreCase);
            var members = notes.ToLookup(n => n.Notebook, StringComparer.OrdinalIgnoreCase);

            void Add((string Path, string Parent, bool Collapsed, string Color) group, IReadOnlyList<string> outside)
            {
                var own = members[group.Path].ToList();
                string[] bars = [.. outside, group.Color];
                rows.Add(new GroupRow(group.Path, NoteStore.GroupNameOf(group.Path), own.Count, group.Collapsed, group.Color, bars));
                if (group.Collapsed) return;
                if (!subgroupsOnTop) rows.AddRange(own.Select(n => new NoteRow(n, bars)));
                foreach (var child in children[group.Path]) Add(child, bars);
                if (subgroupsOnTop) rows.AddRange(own.Select(n => new NoteRow(n, bars)));
            }

            foreach (var group in children[""]) Add(group, []);
            rows.AddRange(members[""].Select(n => new NoteRow(n, [])));

            var trash = NoteStore.ListTrash<NoteRecord>();
            if (trash.Count > 0)
            {
                rows.Add(new TrashRow(trash.Count, trashCollapsed));
                if (!trashCollapsed) rows.AddRange(trash.Select(n => new NoteRow(n, [])));
            }
            return rows;
        }
    }
}
