// ═══════════════════════════════════════════════════════════
//  BACKLINKS  -  "linked from", under the editor
// ═══════════════════════════════════════════════════════════
//
// The half of a wikilink the author never typed. Forward links you already know about, because
// you wrote them; the value of a second brain is arriving at a note and being told what else in
// the notebook points at it.
//
// A strip under the editor rather than a panel you open: a backlink you have to go looking for
// does not get looked at. It hides itself entirely when a note has none, so a notebook with no
// links yet looks exactly as it did before this existed.
//
// Rebuilt on note open and after each save, both of which are the only moments the answer can
// change. It is one indexed query over note_links, so this is cheap enough to do bluntly.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>Alt+M / the strip's own right-click menu. Remembered across restarts: someone
        /// who does not want the strip does not want to dismiss it once per launch.</summary>
        private bool _backlinkBarHidden;

        private void InitBacklinkBar()
        {
            _backlinkBarHidden = App.GetSetting("HideBacklinkBar") == "1";
            _backlinkCollapsed = App.GetSetting("CollapseBacklinkBar") == "1";
            BacklinkRowClip.Width = _backlinkCollapsed ? 0 : double.NaN;
            BacklinkRow.Opacity = _backlinkCollapsed ? 0 : 1;
        }

        /// <summary>Folded down to its chevron and count, from the chevron at the strip's left
        /// end. Unlike Alt+M this leaves something on screen to bring it back with, so it is the
        /// everyday way to get the strip out of the note's corner. Remembered across restarts.
        /// </summary>
        private bool _backlinkCollapsed;

        private void BacklinkCollapse_Click(object sender, RoutedEventArgs e)
        {
            _backlinkCollapsed = !_backlinkCollapsed;
            App.SetSetting("CollapseBacklinkBar", _backlinkCollapsed ? "1" : "0");
            UpdateBacklinkCollapseChrome();

            // Slide the names in or out of the corner. The base value is set FIRST and the
            // animation runs over it with FillBehavior.Stop, so when it ends the row is left on
            // its real state: 0 when folded, Auto (NaN) when open so later re-layouts still size
            // it to its chips.
            BacklinkRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double full = BacklinkRow.DesiredSize.Width;
            double from = BacklinkRowClip.ActualWidth;
            double to = _backlinkCollapsed ? 0 : full;
            BacklinkRowClip.Width = _backlinkCollapsed ? 0 : double.NaN;
            BacklinkRow.Opacity = _backlinkCollapsed ? 0 : 1;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(200);
            BacklinkRowClip.BeginAnimation(WidthProperty,
                new DoubleAnimation(from, to, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            BacklinkRow.BeginAnimation(OpacityProperty,
                new DoubleAnimation(_backlinkCollapsed ? 1 : 0, _backlinkCollapsed ? 0 : 1, dur)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        /// <summary>The chevron's direction and tooltip, and the count shown while folded.</summary>
        private void UpdateBacklinkCollapseChrome()
        {
            // The strip folds into the pane's right corner, the left one in a right-to-left window.
            bool pointRight = _backlinkCollapsed == (FlowDirection == FlowDirection.RightToLeft);
            BacklinkCollapseBtn.Content = pointRight ? "\uE76C" : "\uE76B";
            BacklinkCollapseBtn.ToolTip = Loc(_backlinkCollapsed ? "Str_TT_ExpandMentions" : "Str_TT_CollapseMentions") + " (Alt+Z)";
            BacklinkCount.Text = _strip.Count.ToString();
            BacklinkCount.Visibility = _backlinkCollapsed ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ToggleBacklinkBar()
        {
            _backlinkBarHidden = !_backlinkBarHidden;
            App.SetSetting("HideBacklinkBar", _backlinkBarHidden ? "1" : "0");
            RefreshBacklinks();
            // Hiding something from its own menu leaves nothing on screen to undo it with, so the
            // status line names the key that brings it back.
            FlashStatus(Loc(_backlinkBarHidden ? "Str_St_MentionsHidden" : "Str_St_MentionsShown"));
        }

        /// <summary>One entry in the strip. Cached so a window resize can re-lay-out the row
        /// without going back to the database - the contents have not changed, only the space.
        /// </summary>
        private sealed record StripItem(long Id, string Title, bool Mention, bool Outgoing = false);

        private readonly List<StripItem> _strip = [];

        // Finding them takes a look into the text of every note, so they stay until somebody writes. A save of the
        // open note, which is never one of them, moves the mark along (ListStillHolds in Notes.Document.cs).
        private List<(long Id, string Title)> _mentions = [];
        private string _mentionsOf = "";
        private NoteStore.ListMark _mentionsMark;

        private void RefreshBacklinks()
        {
            if (BacklinkBar == null || BacklinkRow == null) return;
            _strip.Clear();

            string title = TitleBox.Text ?? "";
            if (_backlinkBarHidden || _currentId < 0 || string.IsNullOrWhiteSpace(title) || !NoteStore.IsOpen)
            {
                BacklinkRow.Children.Clear();
                BacklinkBar.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (var (id, t) in NoteStore.Backlinks(title))
                _strip.Add(new StripItem(id, string.IsNullOrWhiteSpace(t) ? Loc("Str_Untitled") : t, false));
            foreach (var (id, t) in NoteStore.OutgoingLinks(_currentId))
                _strip.Add(new StripItem(id, t, false, true));
            var mark = NoteStore.ListMarkNow();
            if (_mentionsOf != title || _mentionsMark != mark)
                (_mentions, _mentionsOf, _mentionsMark) = (NoteStore.UnlinkedMentions(title), title, mark);
            foreach (var (id, t) in _mentions)
                _strip.Add(new StripItem(id, string.IsNullOrWhiteSpace(t) ? Loc("Str_Untitled") : t, true));

            LayoutStrip();
        }

        // ── Laying the row out ───────────────────────────────────────────────────────────
        //
        // Fills the row from the cache, fitting what it can and rolling the rest into one
        // "And N more" button. Called on every refresh AND on every resize of the content pane,
        // so widening the window promotes names out of the menu and narrowing it puts them back.

        /// <summary>The widest the strip may be: the 60% star column it lives in, less its own
        /// 10px padding either side. Returns 0 before the host has been laid out, which tells the
        /// caller to try again once it has.</summary>
        private double StripBudget()
        {
            double host = BacklinkHost?.ActualWidth ?? 0;
            return host <= 0 ? 0 : host * 0.6 - 50;   // 16 padding plus the 26px chevron
        }

        /// <summary>Re-lays the row out when the pane resizes, so widening the window promotes
        /// names out of the overflow menu and narrowing it puts them back. Works from the cache,
        /// so this never touches the database.</summary>
        private void BacklinkHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged) LayoutStrip();
        }

        private void LayoutStrip()
        {
            if (BacklinkBar == null || BacklinkRow == null) return;
            BacklinkRow.Children.Clear();

            if (_backlinkBarHidden || _strip.Count == 0)
            {
                BacklinkBar.Visibility = Visibility.Collapsed;
                return;
            }
            BacklinkBar.Visibility = Visibility.Visible;
            UpdateBacklinkCollapseChrome();

            double budget = StripBudget();
            if (budget <= 0)
            {
                // The pane has no width yet (first paint). Show everything for this pass and come
                // back at Loaded priority, by which point ActualWidth is real.
                foreach (var it in _strip) BacklinkRow.Children.Add(BuildChip(it));
                Dispatcher.BeginInvoke(new Action(LayoutStrip), DispatcherPriority.Loaded);
                return;
            }

            // Labels first, and they are never dropped - a row of bare names with no idea which
            // are links and which are mentions is worse than showing fewer names.
            double used = 0;
            int shown = 0;
            int previousGroup = -1;
            // Reserve room for the overflow button up front when there is any real chance of
            // needing it. Measuring the row twice to find out exactly would cost a second pass
            // for a button whose width barely varies.
            double reserve = _strip.Count > 1 ? 96 : 0;

            foreach (var it in _strip)
            {
                int group = it.Mention ? 2 : it.Outgoing ? 1 : 0;
                var chip = BuildChip(it);
                double w = Measured(chip);
                string label = group == 2 ? "Str_Lbl_Mentions" : group == 1 ? "Str_Lbl_OutgoingLinks" : "Str_Lbl_Backlinks";
                string tip = group == 2 ? "Str_TT_Mentions" : group == 1 ? "Str_Lbl_OutgoingLinks" : "Str_TT_Backlinks";
                var groupLabel = MakeLabel(label, tip);
                double groupWidth = group != previousGroup ? Measured(groupLabel) + (shown > 0 ? Measured(MakeDivider()) : 0) : 0;
                if (shown > 0 && used + groupWidth + w > budget - reserve) break;
                if (group != previousGroup)
                {
                    if (shown > 0) used += AddFixed(MakeDivider());
                    used += AddFixed(groupLabel);
                    previousGroup = group;
                }

                BacklinkRow.Children.Add(chip);
                used += w;
                shown++;
            }

            int hidden = _strip.Count - shown;
            if (hidden > 0) BacklinkRow.Children.Add(BuildOverflow([.. _strip.Skip(shown)], hidden));
        }

        private double AddFixed(FrameworkElement e)
        {
            BacklinkRow.Children.Add(e);
            return Measured(e);
        }

        /// <summary>An element's width in the row. Avalonia styles an element only once it is in the window, so one
        /// that is not in the row yet joins it for the measurement.</summary>
        private double Measured(FrameworkElement e)
        {
            bool visiting = e.Parent == null;
            if (visiting) BacklinkRow.Children.Add(e);
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = e.DesiredSize.Width;
            if (visiting) BacklinkRow.Children.Remove(e);
            return width;
        }

        private TextBlock MakeLabel(string textKey, string tipKey)
        {
            var label = new TextBlock
            {
                Text = Loc(textKey),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = Loc(tipKey),
            };
            // SetResourceReference, NEVER a TryFindResource snapshot. A snapshot is whatever the
            // theme happened to be when this strip was first built, and it never changes again -
            // so the label stayed one theme's color while every chip next to it followed the
            // switch. That is what made "Linked from" read as near-black on Decay (2026-08-25).
            label.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            return label;
        }

        private Border MakeDivider()
        {
            var divider = new Border
            {
                Width = 1,
                Margin = new Thickness(6, 3, 10, 3),
            };
            // Live, for the same reason as the label above: a snapshot froze the divider at one
            // theme's edge color and it then read as a dark smear on the dark themes.
            divider.SetResourceReference(Border.BackgroundProperty, "BarEdgeBrush");
            return divider;
        }

        /// <summary>One name in the row. A backlink opens the note; a mention LINKS it, because
        /// being told a link is missing makes "add it" the obvious action - Ctrl+Click still just
        /// goes there.</summary>
        private Button BuildChip(StripItem it)
        {
            var chip = new Button
            {
                Content = it.Title,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = Cursors.Hand,
                FontSize = 11,
                Tag = it.Id,
                ToolTip = it.Mention ? Loc("Str_TT_MentionChip") : null,
            };
            if (Application.Current?.TryFindResource("SurfaceButton") is Style s) chip.Style = s;
            Controls.DialogShortcuts.Describe(chip, "Space / Ctrl+Space");
            chip.Click += (_, _) => ChipActivated(it);
            return chip;
        }

        private void ChipActivated(StripItem it)
        {
            if (it.Outgoing)
            {
                FollowWikiLink(it.Title);
                return;
            }
            if (!it.Mention || (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                if (!SaveCurrentNote(refreshList: false)) return;
                OpenNote(it.Id);
                SelectNoteInList(it.Id);   // WikiLinkNav.cs
                return;
            }
            LinkMention(it.Id, TitleBox.Text ?? "");
        }

        /// <summary>The overflow button. Opens a plain ContextMenu, which picks up the app's menu
        /// theme implicitly, so the list looks like every other menu in the window rather than
        /// like a second kind of popup.</summary>
        private Button BuildOverflow(List<StripItem> rest, int count)
        {
            var more = new Button
            {
                Content = string.Format(Loc("Str_Lbl_AndMore"), count),
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = Cursors.Hand,
                FontSize = 11,
                ToolTip = Loc("Str_TT_AndMore"),
            };
            if (Application.Current?.TryFindResource("SurfaceButton") is Style s) more.Style = s;
            Controls.DialogShortcuts.Describe(more, "Space");
            var menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Top };
            Controls.FlyoutPlacement.CloseOnSecondClick(menu, more);
            more.Click += (_, _) =>
            {
                menu.Items.Clear();
                int previousGroup = -1;
                foreach (var it in rest)
                {
                    // One separator where the links end and the mentions begin, so the menu keeps
                    // the distinction the row's two labels were making.
                    int group = it.Mention ? 2 : it.Outgoing ? 1 : 0;
                    if (group != previousGroup)
                    {
                        if (previousGroup >= 0) menu.Items.Add(new Separator());
                        menu.Items.Add(new MenuItem { Header = Loc(group == 2 ? "Str_Lbl_Mentions" : group == 1 ? "Str_Lbl_OutgoingLinks" : "Str_Lbl_Backlinks"), IsEnabled = false });
                        previousGroup = group;
                    }
                    var mi = new MenuItem
                    {
                        Header = it.Title,
                        InputGestureText = "Enter",
                        ToolTip = it.Mention ? Loc("Str_TT_MentionChip") : null,
                    };
                    var captured = it;
                    mi.Click += (_, _) => ChipActivated(captured);
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
            return more;
        }

        // ── Unlinked mentions ────────────────────────────────────────────────────────────
        //
        // Notes that already say this note's title without linking it. The connection is in the
        // text; all that is missing is the two pairs of brackets, so the useful thing is not to
        // report it but to offer to make it.

        /// <summary>Wraps the first occurrence of <paramref name="title"/> in another note with
        /// [[brackets]], turning a mention into a real link.
        ///
        /// Uses the SAME machinery as cross-note replace (NoteBody.cs): load the note off screen,
        /// apply the edit there, and write it back with the stored plain rebuilt the same way
        /// SaveCurrentNote does.
        /// Nothing new is invented for it, so it inherits the sketch-label handling and the
        /// single-transaction, single-undo behavior.</summary>
        private void LinkMention(long noteId, string title)
        {
            if (NoteStore.IsReadOnly)
            {
                FlashStatus(string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner));
                return;
            }
            byte[]? blob = NoteStore.LoadContent(noteId);
            if (blob == null) return;

            NoteBody body;
            try { body = NoteBody.Load(blob); }
            catch { return; }   // an unreadable note is left alone, never half-rewritten

            var hits = LiteralHits(body.Plain, title);
            if (hits.Count == 0) { FlashStatus(Loc("Str_St_MentionGone")); RefreshBacklinks(); return; }

            // FIRST occurrence only. Linking every mention in a note is noise - one link is what
            // makes the connection, and the rest are just the word appearing again.
            var before = NoteStore.CaptureRow(noteId);
            body.Replace([hits[0]], WikiLinks.Wrap(title));

            string text = body.Text, stored = text;
            string labels = SketchLabelTextFor(noteId);
            if (labels.Length > 0) stored = stored + "\n" + labels;

            byte[] linked = body.Package();
            NoteStore.UpdateContents([(noteId, linked, stored)]);
            NoteStore.SetLinks(noteId, WikiLinks.Parse(text));

            if (before != null)
                PushUndo(() =>
                {
                    // A note edited since keeps its new text; the undo is dropped instead.
                    if (!NoteStore.RestoreContentsIfUnchanged([before], [(noteId, linked)])) throw new ActionUndoStaleException();
                    NoteStore.SetLinks(before.Id, WikiLinks.Parse(before.Plain));
                    RefreshList();
                    if (_currentId == before.Id) OpenNote(before.Id);
                    RefreshBacklinks();
                });

            RefreshList();
            RefreshBacklinks();
            FlashStatus(Loc("Str_St_Linked"));
        }

        /// <summary>Opens the link graph. Read-only and self-contained, so it needs nothing from
        /// the editor except a note to center on and a way to open what you double-click.</summary>
        private void Graph_Click(object sender, RoutedEventArgs e) => ShowGraph(null);

        /// <summary>Graphs one group, from its right-click menu.</summary>
        private void GroupGraph_Click(object sender, RoutedEventArgs e)
        {
            if (_ctxGroup is not Models.GroupHeader g) return;
            ShowGraph(g.Path, g.Name);
        }

        /// <summary>Ctrl+Shift+B. Graphs the group whose header is selected in the sidebar, or the
        /// whole notebook when the selection is a note or nothing. One binding rather than two,
        /// because "graph what I am looking at" is the same intent either way - and the overlay
        /// says so rather than leaving it to be discovered.</summary>
        private void GraphShortcut()
        {
            if (NotesList?.SelectedItem is Models.GroupHeader g) ShowGraph(g.Path, g.Name);
            else ShowGraph(null);
        }

        private void ShowGraph(string? groupPath, string? groupName = null)
        {
            if (!NoteStore.IsOpen) return;
            if (!SaveCurrentNote(refreshList: false)) return;

            var win = new Controls.GraphWindow(
                id =>
                {
                    OpenNote(id);
                    SelectNoteInList(id);
                    Activate();
                },
                // A ghost node names a note nobody has written. Opening one creates it, the same
                // as following a dead wikilink in the editor - the dead end IS the moment the
                // note should get made.
                title => { FollowWikiLink(title); Activate(); },
                _currentId,
                // The caption names the group, so two graph windows open side by side say which
                // is which - which is the whole reason to allow more than one.
                groupName is string gn ? Loc("Str_Lbl_Graph") + ": " + gn : Loc("Str_Lbl_Graph"),
                groupPath);

            if (win.IsEmpty)
            {
                FlashStatus(Loc(groupPath == null ? "Str_St_GraphEmpty" : "Str_St_GraphGroupEmpty"));
                return;
            }
            FlashStatus(win.Summary);
            win.Show();   // modeless: the point is to keep it open beside the notes
        }
    }
}
