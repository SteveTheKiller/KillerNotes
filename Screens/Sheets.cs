using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The cards for a note, a group, tags, the outline, the themes and the languages.</summary>
    internal static class Sheets
    {
        internal static readonly string[] TitleColors = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#9A6AE8", "#E85CA8", "#9A9A9A"];

        private static string NameOf(AppView app, string title) => title.Length > 0 ? title : app.Kit.W["Untitled"];

        private static void Try(AppView app, string failed, Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W.Of(failed, ex.Message));
            }
        }

        // ---- A note ----

        internal static void Note(AppView app, NoteRecord row)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            // What is being typed belongs to the note before anything is done with it.
            if (app.Note.Current?.Id == row.Id && !app.Note.SaveNow()) return;
            if (NoteStore.GetNote<NoteRecord>(row.Id) is not { } note) return;
            string title = NameOf(app, note.Title);
            if (note.IsDeleted)
            {
                Dialogs.List(app, title,
                [
                    (w["Ctx_Restore"], "restore", false, () => { NoteStore.Restore(note.Id); if (app.Note.Current?.Id == note.Id) app.Note.Reload(); app.Side.Refresh(); app.Toast(w["St_NoteRestored"]); }),
                    (w["Ctx_DeleteForever"], "trash", false, () => app.Watch(DeleteForever(app, note))),
                ]);
                return;
            }

            Dialog dialog = null!;
            void Then(Action action) { app.Close(dialog); action(); }
            var head = new DockPanel();
            var delete = k.IconButton("trash", w["Ctx_DeleteNote"], () => Then(() => app.Watch(Delete(app, note))));
            delete.IsVisible = !NoteStore.IsReadOnly;
            DockPanel.SetDock(delete, Dock.Right);
            head.Children.Add(delete);
            var name = k.Text(title, 17.5);
            name.Foreground = Color.TryParse(note.TitleColor, out var own) ? new SolidColorBrush(own) : k.P.Flat("TextBrush");
            AutomationProperties.SetHeadingLevel(name, 1);
            head.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, Spacing = 3,
                Children = { name, k.Text($"{w.Of("Card_Edited", SidePanel.Date(note))}  ·  {w[note.IsMarkdown ? "Card_Markdown" : "Card_Rich"]}", 12.5, "MutedTextBrush") },
            });

            var colors = ColorPicker.Tiles(app, 5, (w["Card_NoColor"], "close"), TitleColors, Color.TryParse(note.TitleColor, out var now) ? now : null, color => Then(() =>
            {
                NoteStore.SetTitleColor(note.Id, color ?? "");
                if (app.Note.Current?.Id == note.Id) app.Note.ColorTitle(color ?? "");
                app.Side.Refresh();
            }));

            var tiles = new Avalonia.Controls.Primitives.UniformGrid { Columns = 4 };
            void Tile(string icon, string key, Action action)
            {
                var label = k.Text(w[key], 12.5, "MenuTextBrush");
                label.TextAlignment = TextAlignment.Center;
                label.HorizontalAlignment = HorizontalAlignment.Center;
                var tile = k.Button(new StackPanel { Spacing = 8, Children = { Centered(k.Icon(icon, 20, "MenuTextBrush")), label } }, w[key], () => Then(action));
                tile.MinHeight = 70;
                tile.HorizontalAlignment = HorizontalAlignment.Stretch;
                tiles.Children.Add(tile);
            }
            if (!NoteStore.IsReadOnly)
            {
                Tile(note.Pinned ? "unpin" : "pin", note.Pinned ? "Card_Unpin" : "Card_Pin", () => { NoteStore.SetPinned(note.Id, !note.Pinned); app.Side.Refresh(); });
                Tile("rename", "Card_Rename", () => app.Watch(Rename(app, note)));
            }
            if (app.Host.Share != null) Tile("share", "Card_Share", () => app.Watch(Share(app, note)));
            Tile("export", "Card_Export", () => app.Watch(Export(app, note)));
            Tile("history", "Card_History", () => History(app, note));
            if (!NoteStore.IsReadOnly)
            {
                Tile("duplicate", "Card_Duplicate", () => Duplicate(app, note));
                Tile("tag", "Card_Tags", () => Tags(app, note));
                Tile("group", "Card_Group", () => MoveToGroup(app, note));
            }

            var all = new StackPanel { Spacing = 10, Children = { head } };
            if (!NoteStore.IsReadOnly) all.Children.Add(colors);
            all.Children.Add(new Rectangle { Height = 1, Fill = k.P.Flat("MenuSeparatorBrush") });
            all.Children.Add(tiles);
            dialog = new Dialog(app, all);
            app.Show(dialog);
        }

        private static Control Centered(Control control) { control.HorizontalAlignment = HorizontalAlignment.Center; return control; }

        private static async Task Delete(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            int days = TrashRetention.Days;
            string body = days > 0 ? w.Of("Phone_DeleteBody", days) : w["Phone_DeleteBodyKept"];
            if (!await Dialogs.Ask(app, w.Of("Dlg_DeleteNoteHead", NameOf(app, note.Title)), body, "trash", w["Btn_Delete"])) return;
            NoteStore.Trash(note.Id);
            app.NoteGone(note.Id);
            app.Side.Refresh();
            app.Toast(w["St_NoteDeleted"]);
        }

        private static async Task DeleteForever(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            if (!await Dialogs.Ask(app, w.Of("Dlg_DeleteForeverHead", NameOf(app, note.Title)), w["Dlg_DeleteForeverBody"], "trash", w["Btn_Delete"])) return;
            app.NoteGone(note.Id);
            NoteStore.DeleteForever(note.Id);
            app.Side.Refresh();
            app.Toast(w["St_NoteGone"]);
        }

        internal static async Task EmptyTrash(AppView app)
        {
            var w = app.Kit.W;
            // Only what the question counted goes, also when a note reaches the trash meanwhile.
            var ids = NoteStore.ListTrash<NoteRecord>().Select(n => n.Id).ToList();
            if (ids.Count == 0 || NoteStore.IsReadOnly || !await Dialogs.Ask(app, w["Dlg_EmptyTrashHead"], w.Of("Dlg_EmptyTrashBody", ids.Count), "trash", w["Ctx_EmptyTrash"])) return;
            foreach (long id in ids) app.NoteGone(id);
            int gone = NoteStore.EmptyTrash(ids);
            app.Side.Refresh();
            app.Toast(w.Of("St_TrashEmptied", gone));
        }

        private static async Task Rename(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            if (await Dialogs.Line(app, w["Card_Rename"], note.Title, w["Btn_Rename"], placeholder: w["Untitled"]) is not { } title || title == note.Title) return;
            Try(app, "Phone_SaveFailed", () =>
            {
                if (app.Note.Current is { } current && current.Id == note.Id)
                {
                    if (!current.CanEdit) { app.Toast(w.Reason(current)); return; }
                    app.Note.Retitle(title);
                }
                else if (OpenNote.Load(note.Id) is { } open && !open.Save(title, open.Note) && !open.CanEdit) app.Toast(w.Reason(open));
                app.Side.Refresh();
            });
        }

        private static void Duplicate(AppView app, NoteRecord note) => Try(app, "Phone_SaveFailed", () =>
        {
            if (NoteStore.LoadContent(note.Id) is not { } content) return;
            string plain = NoteStore.LoadPlain(note.Id);
            string links = note.IsMarkdown ? plain : NoteText.Of(NotePackage.Read(content));
            long id = NoteStore.AddCopy(note, app.Kit.W.Of("Card_CopyTitle", NameOf(app, note.Title)), note.Notebook.Length > 0 ? note.Notebook : null, DateTime.Now, content, plain, links);
            app.Side.Refresh();
            app.ShowNote(id);
        });

        /// <summary>A file name that every system takes.</summary>
        internal static string FileName(string title)
        {
            string name = new string([.. title.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '-' : c)]).Trim().TrimEnd('.');
            return name.Length == 0 ? "note" : name.Length > 80 ? name[..80].TrimEnd() : name;
        }

        private static async Task Share(AppView app, NoteRecord note)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var done = new TaskCompletionSource<string?>();
            string? password = null;
            var (field, box) = k.Password(w["A11y_Password"]);
            var (again, second) = k.Password(w["A11y_ConfirmPassword"]);
            var wrong = k.Text("", 13.5, "WarnBrush");
            Dialog dialog = null!;
            var share = k.Primary("share", w["Btn_Share"], () =>
            {
                if ((box.Text ?? "") != (second.Text ?? "")) { wrong.Text = w["St_NothingShared"]; return; }
                password = box.Text ?? "";
                app.Close(dialog);
            });
            dialog = Dialogs.Custom(app, w["Pw_ShareHead"], new StackPanel { Spacing = 10, Children = { field, again, wrong, share } }, w["Pw_ShareBody"], () => done.TrySetResult(password));
            if (await done.Task is not { } chosen) return;
            Try(app, "St_ShareFailed", () =>
            {
                string path = ToShare(app, NameOf(app, note.Title) + ".knote");
                NoteStore.ExportNote(note.Id, path, chosen.Length > 0 ? chosen : null);
                app.Host.Share!(path, "application/octet-stream");
            });
        }

        private static string SharedFolder(AppView app) => System.IO.Path.Combine(app.Host.CacheFolder, "shared");

        /// <summary>Removes what another app was given, which is no longer behind the password of the notes.
        /// That app may still be reading it when this one is left or locked, so it goes when the app starts,
        /// and when somebody is back some minutes later.</summary>
        internal static void ForgetShared(AppView app, bool atOnce)
        {
            if (!atOnce && (_sharedAt is not { } at || app.Host.SinceStart - at < TimeSpan.FromMinutes(10))) return;
            _sharedAt = null;
            try
            {
                if (Directory.Exists(SharedFolder(app))) Directory.Delete(SharedFolder(app), recursive: true);
                if (atOnce) PhoneBackup.ClearStaging(app.Host.CacheFolder, DateTime.Now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { app.Host.Log(ex); }
        }

        private static TimeSpan? _sharedAt;

        // Where a file goes that another app is given.
        private static string ToShare(AppView app, string name)
        {
            string folder = SharedFolder(app);
            // What was shared before has been read by the other app long ago.
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.CreateDirectory(folder);
            _sharedAt = app.Host.SinceStart;
            string ending = System.IO.Path.GetExtension(name);
            return System.IO.Path.Combine(folder, FileName(name[..^ending.Length]) + ending);
        }

        /// <summary>Hands a recording to another app, as it is stored.</summary>
        internal static void Share(AppView app, Attachment recording) => Try(app, "St_ShareFailed", () =>
        {
            string ending = AudioCodec.ExtensionFor(recording.Payload);
            string path = ToShare(app, (app.Note.Title?.Text is { Length: > 0 } title ? title : app.Kit.W["Dict_Chip"]) + ending);
            File.WriteAllBytes(path, recording.Payload);
            app.Host.Share!(path, ending == ".flac" ? "audio/flac" : "audio/wav");
        });

        private static async Task Export(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            if (TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return;
            string ending = note.IsMarkdown ? "md" : "txt";
            var type = new FilePickerFileType(ending) { Patterns = ["*." + ending], MimeTypes = [note.IsMarkdown ? "text/markdown" : "text/plain"] };
            try
            {
                if (NoteStore.LoadContent(note.Id) is not { } content) return;
                string text = note.IsMarkdown ? MarkdownNote.Decode(content) : NoteText.Of(NotePackage.Read(content));
                var file = await app.Pick(() => files.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = FileName(NameOf(app, note.Title)), DefaultExtension = ending, FileTypeChoices = [type] }));
                if (file == null) return;
                await using (var to = await file.OpenWriteAsync())
                    await to.WriteAsync(Encoding.UTF8.GetBytes(text));
                app.Toast(w.Of("St_ExportedTo", file.Name));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w.Of("St_ExportFailed", ex.Message));
            }
        }

        private static void History(AppView app, NoteRecord note)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var versions = NoteStore.ListHistory(note.Id);
            if (versions.Count == 0) { app.Toast(w["Hist_Empty"]); return; }
            Dialogs.List(app, w["Hist_Title"], versions.Select(v => (v.Saved.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), (string?)"history", false, (Action)(() =>
            {
                if (NoteStore.LoadVersion(v.Id) is not { } version) return;
                Dialog dialog = null!;
                var text = new StackPanel { Spacing = 12, Children = { k.Text(version.Plain.Length > 1500 ? version.Plain[..1500] + "…" : version.Plain, 14.5) } };
                if (!NoteStore.IsReadOnly)
                    text.Children.Add(k.Primary("restore", w["Btn_RestoreVersion"], () =>
                    {
                        app.Close(dialog);
                        Try(app, "Phone_SaveFailed", () =>
                        {
                            NoteStore.RestoreVersion(note.Id, v.Id);
                            if (app.Note.Current?.Id == note.Id) app.Note.Reload();
                            app.Side.Refresh();
                            app.Toast(w.Of("St_VersionRestored", v.Saved.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
                        });
                    }));
                dialog = Dialogs.Custom(app, NameOf(app, version.Title), text);
            }))));
        }

        private static void Tags(AppView app, NoteRecord note)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var mine = NoteStore.SplitTags(note.Tags).ToList();
            var choices = NoteStore.ListTags().Select(t => t.Name).Union(mine, StringComparer.OrdinalIgnoreCase).Select(tag =>
            {
                bool has = mine.Contains(tag, StringComparer.OrdinalIgnoreCase);
                return (tag, (string?)"tag", has, (Action)(() =>
                {
                    if (has) mine.RemoveAll(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)); else mine.Add(tag);
                    Set();
                }));
            }).ToList();
            void Set()
            {
                NoteStore.SetNoteTags(note.Id, string.Join(", ", mine));
                app.Side.Refresh();
            }
            async Task Add()
            {
                string? tag = await Dialogs.Line(app, w["Phone_NewTag"], "", w["Btn_Add"], text => text.Length == 0 ? w["Tags_NeedName"] : text.Contains(',') ? w["Phone_NoComma"] : null);
                if (tag == null) return;
                if (!NoteStore.ListTags().Any(t => string.Equals(t.Name, tag, StringComparison.OrdinalIgnoreCase)))
                    NoteStore.AddTag(tag, TitleColors[NoteStore.ListTags().Count % TitleColors.Length]);
                if (!mine.Contains(tag, StringComparer.OrdinalIgnoreCase)) mine.Add(tag);
                Set();
            }
            choices.Add((w["Phone_NewTag"], "plus", false, () => app.Watch(Add())));
            Dialogs.List(app, w["Card_Tags"], choices);
        }

        // ---- Groups ----

        private static void MoveToGroup(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            void Move(string to) { NoteStore.SetNoteGroup(note.Id, to); app.Side.Refresh(); }
            var choices = new List<(string, string?, bool, Action)> { (w["Card_NoGroup"], "close", note.Notebook.Length == 0, () => Move("")) };
            choices.AddRange(NoteStore.ListGroupTree().OrderBy(g => g.Path, StringComparer.CurrentCultureIgnoreCase).Select(g =>
                (Spoken(g.Path), (string?)"group", string.Equals(g.Path, note.Notebook, StringComparison.OrdinalIgnoreCase), (Action)(() => Move(g.Path)))));
            async Task MoveToNew() { if (await NewGroup(app, "") is { } made) Move(made); }
            choices.Add((w["Ctx_NewGroup"], "plus", false, () => app.Watch(MoveToNew())));
            Dialogs.List(app, w["Card_Group"], choices);
        }

        private static string Spoken(string path)
        {
            string name = NoteStore.GroupNameOf(path), parent = NoteStore.GroupParentOf(path);
            return parent.Length == 0 ? name : Spoken(parent) + " / " + name;
        }

        internal static async Task<string?> NewGroup(AppView app, string parent)
        {
            var w = app.Kit.W;
            if (NoteStore.IsReadOnly) return null;
            string? name = await Dialogs.Line(app, w[parent.Length == 0 ? "Dlg_NewGroupHead" : "Dlg_NewSubgroupHead"], "", w["Btn_Create"], text => text.Length == 0 ? w["Phone_NeedName"] : Taken(app, parent, text));
            if (name == null) return null;
            string path = NoteStore.GroupPath(parent, name);
            NoteStore.AddGroup(path, parent);
            app.Side.Refresh();
            return path;
        }

        private static string? Taken(AppView app, string parent, string name) =>
            NoteStore.ListGroupTree().Any(g => string.Equals(g.Path, NoteStore.GroupPath(parent, name), StringComparison.OrdinalIgnoreCase)) ? app.Kit.W.Of("Db_Exists", name) : null;

        internal static void Group(AppView app, GroupRow group)
        {
            var w = app.Kit.W;
            if (NoteStore.IsReadOnly) return;
            Dialogs.List(app, group.Name,
            [
                (w["Ctx_NewNoteInGroup"], "plus", false, () => app.NewNote(group: group.Path)),
                (w["Ctx_NewSubgroup"], "group", false, () => app.Watch(NewGroup(app, group.Path))),
                (w["Ctx_RenameGroup"], "rename", false, () => app.Watch(RenameGroup(app, group))),
                (w["Ctx_GroupColor"], "theme", false, () => ColorGroup(app, group)),
                (w["Ctx_DeleteGroup"], "trash", false, () => app.Watch(DeleteGroup(app, group))),
            ]);
        }

        private static async Task RenameGroup(AppView app, GroupRow group)
        {
            var w = app.Kit.W;
            string parent = NoteStore.GroupParentOf(group.Path);
            string? name = await Dialogs.Line(app, w["Dlg_RenameGroupHead"], group.Name, w["Btn_Rename"], text =>
                text.Length == 0 ? w["Phone_NeedName"] : string.Equals(text, group.Name, StringComparison.OrdinalIgnoreCase) ? null : Taken(app, parent, text));
            if (name == null || name == group.Name) return;
            NoteStore.RenameGroup(group.Path, name);
            app.Side.Refresh();
        }

        private static async Task DeleteGroup(AppView app, GroupRow group)
        {
            var w = app.Kit.W;
            if (!await Dialogs.Ask(app, w.Of("Dlg_DeleteGroupHead", group.Name), w["Dlg_DeleteGroupBody"], "trash", w["Btn_Delete"])) return;
            NoteStore.DeleteGroup(group.Path);
            app.Side.Refresh();
        }

        private static void ColorGroup(AppView app, GroupRow group)
        {
            Dialog dialog = null!;
            dialog = Dialogs.Custom(app, group.Name, ColorPicker.Tiles(app, 5, (app.Kit.W["Card_NoColor"], "close"), TitleColors, Color.TryParse(group.Color, out var now) ? now : null,
                color => { NoteStore.SetGroupColor(group.Path, color ?? ""); app.Close(dialog); app.Side.Refresh(); }));
        }

        // ---- The rail ----

        internal static List<(int Level, string Text, int Block)> Headings(NoteEditor editor, bool isMarkdown)
        {
            var found = new List<(int, string, int)>();
            bool code = false;
            for (int i = 0; i < editor.Blocks.Count; i++)
            {
                if (!editor.Blocks[i].IsParagraph) continue;
                string text = NoteInlines.Text(editor.Blocks[i].Node).Trim();
                int level = isMarkdown ? text.TakeWhile(c => c == '#').Count() : editor.HeadingAt(i);
                if (isMarkdown)
                {
                    if (text.StartsWith("```", StringComparison.Ordinal)) code = !code;
                    if (code || level is 0 or > 6 || text.Length <= level || text[level] != ' ') continue;
                    text = text[level..].Trim();
                }
                if (level > 0 && text.Length > 0) found.Add((level, text, i));
            }
            return found;
        }

        internal static void Outline(AppView app)
        {
            if (app.Note.Editor is not { } editor || app.Note.Current is not { } note) return;
            var (k, w) = (app.Kit, app.Kit.W);
            var headings = Headings(editor, note.IsMarkdown);
            if (headings.Count == 0) { app.Toast(w["Phone_NoHeadings"]); return; }
            var rows = new StackPanel();
            Dialog dialog = null!;
            foreach (var (level, text, block) in headings)
            {
                var label = k.Text(text, level == 1 ? 16.5 : 15.5, level == 1 ? "TextBrush" : "MutedTextBrush", TextWrapping.NoWrap);
                label.Margin = new(6 + (Math.Min(level, 4) - 1) * 18, 0, 6, 0);
                var row = k.Button(label, text, () => { app.Close(dialog); app.Note.Show(rendered: false); editor.MoveTo(new(block, 0)); });
                row.HorizontalAlignment = HorizontalAlignment.Stretch;
                row.HorizontalContentAlignment = HorizontalAlignment.Left;
                rows.Children.Add(row);
            }
            dialog = Dialogs.Custom(app, w.Name("TT_Outline"), rows);
        }

        internal static void Language(AppView app)
        {
            var k = app.Kit;
            Dialog dialog = null!;
            var all = new StackPanel();
            foreach (var (name, file) in Words.Languages)
            {
                var row = k.Row(Words.NameOf(file), () => { app.Close(dialog); app.Settings["Locale"] = name; app.Restyle(); }, isChosen: name == k.W.Language, after: new Flag(k, name, 28));
                if (name == k.W.Language) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            dialog = Dialogs.Custom(app, k.W["TT_Language"], all);
        }

        /// <summary>The themes by name and, for those that have them, the accents as pills below each other
        /// at the end, as in the Windows app.</summary>
        internal static void Theme(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Dialog dialog = null!;
            void Again(string theme, string? accent)
            {
                app.Settings["Theme"] = theme;
                if (accent != null) app.Settings[Palette.AccentSetting(theme)] = accent;
                app.Close(dialog);
                app.Restyle();
                if (accent != null || Palette.HasAccents(theme)) Theme(app);
            }
            var all = new StackPanel();
            UniformGrid? pills = null;
            if (Palette.HasAccents(k.P.Theme))
            {
                pills = new UniformGrid { Columns = 1, RowSpacing = 8, Width = 42 };
                foreach (string accent in Palette.Accents)
                {
                    bool chosen = accent == k.P.Accent;
                    // Each shows its accent the way a selection does.
                    var face = new Palette(k.P.Theme, accent)["SelectionBg"];
                    var pill = k.Button(new Control(), w["Swatch_" + accent], () => Again(k.P.Theme, accent), 42);
                    (pill.HorizontalAlignment, pill.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
                    (pill.CornerRadius, pill.BorderThickness) = (new(k.P.Theme == "98SE" ? 0 : 14), new(3));
                    pill.BorderBrush = chosen ? k.P.Flat("TextBrush") : Brushes.Transparent;
                    pill.Colors(face, face);
                    if (chosen)
                    {
                        AutomationProperties.SetItemStatus(pill, w["Db_FlagActive"]);
                        pill.Loaded += (_, _) => pill.BringIntoView();
                    }
                    pills.Children.Add(pill);
                }
                // They fill the height of the card, and scroll where that is too low for them.
                pills.Loaded += (_, _) =>
                {
                    if (pills.FindAncestorOfType<Scroller>() is not { } scroll) return;
                    void Fit() => pills.MinHeight = Math.Max(0, scroll.Viewport.Height - scroll.Room);
                    scroll.SizeChanged += (_, _) => Fit();
                    Fit();
                };
            }
            foreach (string theme in Palette.Themes)
            {
                var colors = new Palette(theme, app.Settings[Palette.AccentSetting(theme)] ?? Palette.FirstAccent(theme));
                var sample = new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = colors.Flat("PaneBrush"), BorderBrush = k.P.Flat("DimTextBrush"), BorderThickness = new(1), Child = new Ellipse { Width = 12, Height = 12, Fill = colors.Fill } };
                var row = k.Row(w["Theme_" + (theme == "98SE" ? "SE98" : theme)], () => Again(theme, null), isChosen: theme == k.P.Theme, before: sample);
                row.Padding = new(8, 4, 28, 4);   // a little room between the names and the accents
                if (theme == k.P.Theme) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            string name = w["Theme_FilmGrain"];
            var grain = k.Switch(Grain.IsOn, name, on => { app.Settings.Set(Grain.Setting, on); Grain.Turn(app, on); });
            Grid.SetColumn(grain, 1);
            var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(8, 0, 4, 0), Children = { k.Text(name), grain } };
            dialog = Dialogs.Custom(app, w["TT_Theme"], all, beside: pills, below: line);
            // Only as wide as the names and accents need, with no empty middle.
            dialog.Card.HorizontalAlignment = HorizontalAlignment.Center;
        }
    }
}
