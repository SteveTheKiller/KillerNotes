using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // The right-click Group submenu and group assignment.
    public partial class MainWindow
    {
        // ---- Right-click > Group submenu (built from NotesContextMenu_Opened, like Tags) ----

        private void BuildGroupMenu(List<Note> selected)
        {
            GroupMenu.Items.Clear();
            GroupMenu.IsEnabled = selected.Count > 0;
            if (selected.Count == 0) return;

            var rows = new StackPanel();
            foreach (var g in NoteStore.ListGroupTree())
            {
                bool all = selected.All(n =>
                    string.Equals(n.Notebook, g.Path, StringComparison.OrdinalIgnoreCase));
                var check = new TextBlock { Text = all ? "✓" : "", VerticalAlignment = VerticalAlignment.Center };
                check.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
                // Full path (Parent / Child) so a nested group reads unambiguously in the flat menu.
                string label = g.Path.Replace(NoteStore.GroupSep, " / ");
                var item = new MenuItem
                {
                    Header = BuildMenuRow(check, null, label, null),   // Tags.cs (shared row layout); groups have no row keys
                    Padding = new Thickness(6, 5, 14, 5),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                };
                string path = g.Path;
                bool allIn = all;
                item.Click += (_, _) => AssignGroup(SelectedOrSame(selected), allIn ? "" : path);
                rows.Children.Add(item);
            }
            if (rows.Children.Count > 0) GroupMenu.Items.Add(ScrollingGroupList(rows));

            // Under the list, one row of three tiles: Remove from group (kept in its spot, dimmed, when no note is in a
            // group), New group, and the group manager last, the way Manage tags closes the Tags list. The manager
            // opens on the notes' group when they share one.
            // The kit's QuickStrip closes the list a tile sits in; the tile then closes the note card and acts.
            KillerFamily.Controls.CardAction Tile(string glyph, string key, string? keys, Action act, bool enabled = true)
            {
                string caption = Loc(key).TrimEnd('.', '\u2026').TrimEnd();
                return new KillerFamily.Controls.CardAction(glyph, caption, caption, keys, () => { NoteCard.IsOpen = false; act(); }, enabled);
            }
            GroupMenu.Items.Add(KillerFamily.Controls.CardBuilder.QuickStrip(Loc("Str_Card_Group"), new[]
            {
                Tile("\uE738", "Str_Ctx_RemoveFromGroup", null, () => AssignGroup(SelectedOrSame(selected), ""),
                    selected.Any(n => n.Notebook.Length > 0)) with { Icon = "folder-out" },
                Tile("\uE8F4", "Str_Ctx_NewGroup", "Ctrl+G", () => NewGroupForNotes(SelectedOrSame(selected))),
                Tile("\uEC50", "Str_Ctx_ManageGroups", "Alt+Shift+O", () =>
                {
                    var groups = SelectedOrSame(selected).Select(n => n.Notebook)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    OpenGroupManager(groups.Count == 1 && groups[0].Length > 0 ? groups[0] : null);   // GroupManager.cs
                }) with { Drawing = KillerFamily.Controls.IconDrawing.GroupsEdit },
            }));
        }

        // The group rows scroll on their own, so the tile row under them stays in view however many groups there
        // are. The list is capped at the work area less the rest of the flyout, measured once it is laid out.
        // While there is more past an edge, that edge carries the family scroll fade (OverlayScrollViewer's
        // gradients), ramped over the fade's own height so it never pops (KillerShell TreePanel.SyncTreeEdgeFades)
        // and scaled by EdgeFadeOpacity, which is 0 on 98SE.
        private static MenuItem ScrollingGroupList(StackPanel rows)
        {
            var scroll = new ScrollViewer
            {
                Name = "GroupList", Content = rows, Focusable = false, CanContentScroll = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            static Border Fade(string name, bool top)
            {
                var stops = top
                    ? new GradientStopCollection { new(Color.FromArgb(0x50, 0, 0, 0), 0), new(Color.FromArgb(0x22, 0, 0, 0), 0.35), new(Colors.Transparent, 1) }
                    : new GradientStopCollection { new(Colors.Transparent, 0), new(Color.FromArgb(0x22, 0, 0, 0), 0.65), new(Color.FromArgb(0x50, 0, 0, 0), 1) };
                var fade = new Border
                {
                    Name = name, Height = top ? 24 : 28, Opacity = 0, IsHitTestVisible = false,
                    VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                    Background = new LinearGradientBrush { GradientStops = stops, StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(0, 1) },
                };
                if (top)
                {
                    fade.BorderThickness = new Thickness(0, 1, 0, 0);
                    fade.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
                }
                return fade;
            }
            var fadeTop = Fade("GroupFadeTop", true);
            var fadeBottom = Fade("GroupFadeBottom", false);
            var host = new Grid();
            host.Children.Add(scroll);
            host.Children.Add(fadeTop);
            host.Children.Add(fadeBottom);

            void Sync()
            {
                double strength = scroll.TryFindResource("EdgeFadeOpacity") is double s ? s : 1;
                fadeTop.Opacity = Math.Min(1, Math.Max(0, scroll.VerticalOffset) / fadeTop.Height) * strength;
                fadeBottom.Opacity = Math.Min(1, Math.Max(0, scroll.ScrollableHeight - scroll.VerticalOffset) / fadeBottom.Height) * strength;
            }
            scroll.ScrollChanged += (_, _) => Sync();
            // The flyout's own scroller is capped at the work area; whatever it would have to scroll is taken off the
            // group list instead, so the flyout itself never scrolls and the tiles stay in view.
            ScrollViewer? outer = null;
            void Fit(object? sender, ScrollChangedEventArgs? e)
            {
                if (outer == null || (e != null && e.OriginalSource != outer)) return;
                // ScrollChanged is raised inside a layout pass, so the cap is set once that pass is done.
                scroll.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                {
                    if (outer.ScrollableHeight <= 0.5 || scroll.ActualHeight <= 0) return;
                    scroll.MaxHeight = Math.Max(120, scroll.ActualHeight - outer.ScrollableHeight);
                    scroll.InvalidateMeasure();
                });
            }
            scroll.Loaded += (_, _) =>
            {
                if (outer != null) { Fit(null, null); Sync(); return; }
                for (DependencyObject? at = VisualTreeHelper.GetParent(host); at != null; at = VisualTreeHelper.GetParent(at))
                    if (at is ScrollViewer sv) { outer = sv; break; }
                if (outer == null) return;
                outer.ScrollChanged += Fit;
                Fit(null, null);
                Sync();
            };
            return KillerFamily.Controls.CardBuilder.Slot(host, new Thickness(0));
        }

        // The snapshot from menu-open is normally right, but re-read the live selection
        // in case it changed while the submenu stayed open.
        private List<Note> SelectedOrSame(List<Note> fallback)
        {
            var live = SidebarSelection();   // NoteCard.cs
            return live.Count > 0 ? live : fallback;
        }

        private void AssignGroup(List<Note> notes, string group)
        {
            if (RefuseReadOnly()) return;   // Notes.Document.cs
            // Snapshot the prior membership of only the notes that actually move, by id, so
            // Ctrl+Z files them back where they were (the Note instances are stale post-refresh).
            var snap = notes
                .Where(n => !string.Equals(n.Notebook, group, StringComparison.OrdinalIgnoreCase))
                .Select(n => (n.Id, n.Notebook)).ToList();
            foreach (var n in notes)
            {
                if (string.Equals(n.Notebook, group, StringComparison.OrdinalIgnoreCase)) continue;
                NoteStore.SetNoteGroup(n.Id, group);
                n.Notebook = group;
            }
            if (snap.Count > 0)
                PushUndo(() =>
                {
                    foreach (var (id, notebook) in snap) NoteStore.SetNoteGroup(id, notebook);
                    RefreshList(preserveScroll: true);
                    GroupsChanged?.Invoke();   // GroupManager.cs
                });
            RefreshList(preserveScroll: true);
            GroupsChanged?.Invoke();
            FlashStatus(group.Length == 0
                ? Loc("Str_St_RemovedFromGroup")
                : string.Format(Loc("Str_St_MovedToGroup"), group));
        }

        // Ctrl+G (Shortcuts.cs): new top-level group. Files the selected notes into it;
        // with nothing selected it just creates the empty group.
        private void NewGroupShortcut()
        {
            if (!NoteStore.IsOpen || RefuseReadOnly()) return;   // Notes.Document.cs
            var notes = (NotesList.SelectedItems?.OfType<Note>() ?? []).ToList();
            if (notes.Count > 0) { NewGroupForNotes(notes); return; }
            var dlg = new InputDialog(Loc("Str_Dlg_NewGroupHead"), "", Loc("Str_Btn_Create")) { Owner = this };
            dlg.ShowDialog();
            string name = dlg.Value.Trim().Replace(NoteStore.GroupSep, "");
            if (!dlg.Confirmed || name.Length == 0) return;
            NoteStore.AddGroup(name);   // an existing name just resolves to that group
            RefreshList();
        }

        private void NewGroupForNotes(List<Note> notes)
        {
            var dlg = new InputDialog(Loc("Str_Dlg_NewGroupHead"), "", Loc("Str_Btn_Create")) { Owner = GroupDialogOwner };
            dlg.ShowDialog();
            string name = dlg.Value.Trim();
            if (!dlg.Confirmed || name.Length == 0) return;
            NoteStore.AddGroup(name);   // an existing name just gets the notes filed into it
            AssignGroup(notes, name);
        }

    }
}
