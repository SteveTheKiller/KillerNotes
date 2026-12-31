using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The cards for a note, a group, tags, the outline and the languages.</summary>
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
            name.Foreground = Color.TryParse(note.TitleColor, out var own) ? new SolidColorBrush(NameStroke.Has(k.P) ? k.P.Readable(own, "MenuBackgroundBrush") : own) : k.P.Flat("TextBrush");
            AutomationProperties.SetHeadingLevel(name, 1);
            head.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, Spacing = 3,
                Children = { name, k.Text($"{w.Of("Card_Edited", w.InOrder(SidePanel.Date(note)))}  ·  {w[note.IsMarkdown ? "Card_Markdown" : "Card_Rich"]}", 12.5, "MutedTextBrush") },
            });

            var colors = ColorPicker.Tiles(app, 5, (w["Card_NoColor"], "close"), TitleColors, Color.TryParse(note.TitleColor, out var now) ? now : null, color => Then(() =>
            {
                NoteStore.SetTitleColor(note.Id, color ?? "");
                if (app.Note.Current?.Id == note.Id) app.Note.ColorTitle(color ?? "");
                app.Side.Refresh();
            }));

            // One that can't be changed has only two.
            var tiles = new Grid { ColumnDefinitions = new(NoteStore.IsReadOnly ? "*,*" : "*,*,*,*"), RowDefinitions = new("Auto,Auto") };
            var captions = new List<TextBlock>();
            void Tile(string icon, string key, Action action, string? name = null)
            {
                var label = k.Text(w[key], 12.5, "MenuTextBrush");
                label.TextAlignment = TextAlignment.Center;
                label.HorizontalAlignment = HorizontalAlignment.Center;
                var picture = icon is "torich" or "tomarkdown" && k.P.Theme == "98SE" ? k.WideIcon(icon, 20, "MenuTextBrush") : k.Icon(icon, 20, "MenuTextBrush");
                var tile = k.Button(new StackPanel { Spacing = 8, Children = { Centered(picture), label } }, name ?? w[key], () => Then(action));
                tile.MinHeight = 70;
                tile.HorizontalAlignment = HorizontalAlignment.Stretch;
                // The icons of a row stand in one line, also beside a caption of two.
                (tile.VerticalAlignment, tile.VerticalContentAlignment, tile.Padding) = (VerticalAlignment.Stretch, VerticalAlignment.Top, new(0, 12, 0, 8));
                Grid.SetColumn(tile, captions.Count % tiles.ColumnDefinitions.Count);
                Grid.SetRow(tile, captions.Count / tiles.ColumnDefinitions.Count);
                tiles.Children.Add(tile);
                captions.Add(label);
            }
            // No word is broken in two: all captions get a little smaller where one is too long.
            tiles.SizeChanged += (_, _) =>
            {
                double room = tiles.Bounds.Width / tiles.ColumnDefinitions.Count - 4, size = 12.5;
                foreach (string word in captions.SelectMany(c => c.Text!.Split(' ')))
                {
                    var alone = k.Text(word, 12.5);
                    alone.Measure(Avalonia.Size.Infinity);
                    size = Math.Min(size, 12.5 * room / Math.Max(1, alone.DesiredSize.Width));
                }
                foreach (var caption in captions) caption.FontSize = Math.Max(11, size);
            };
            if (!NoteStore.IsReadOnly)
            {
                Tile(note.Pinned ? "unpin" : "pin", note.Pinned ? "Card_Unpin" : "Card_Pin", () => { NoteStore.SetPinned(note.Id, !note.Pinned); app.Side.Refresh(); });
                Tile("rename", "Card_Rename", () => app.Watch(Rename(app, note)));
            }
            // The files are behind it too.
            Tile(app.Host.Share == null ? "out" : "share", app.Host.Share == null ? "Card_Export" : "Card_Share", () => SendOut(app, note));
            if (!NoteStore.IsReadOnly)
                Tile(note.IsMarkdown ? "torich" : "tomarkdown", note.IsMarkdown ? "Phone_CardRich" : "Card_Markdown", () => app.Watch(Convert(app, note)),
                    name: w[note.IsMarkdown ? "Ctx_ConvertToRich" : "Ctx_ConvertToMarkdown"]);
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

        /// <summary>Changes a rich note to Markdown or back, by the desktop's code. The note as it was goes into its history.</summary>
        private static async Task Convert(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            while (OpenNote.Load(note.Id) is { } open)
            {
                if (!open.CanEdit) { app.Toast(w.Reason(open)); return; }
                bool toRich = open.IsMarkdown;
                string body = w[toRich ? "Dlg_ToRichBody" : "Dlg_ToMarkdownBody"];
                if (!toRich && NoteMarkdown.Losses(open.Note) is { Count: > 0 } losses) body += "\n\n" + string.Join("\n", losses.Select(key => "- " + w.Whole(key)));
                if (!await Dialogs.Ask(app, w.Of(toRich ? "Dlg_ToRichHead" : "Dlg_ToMarkdownHead", NameOf(app, open.Title)), body, "tick", w["Btn_Convert"])) return;
                // Another device changed it while the question was open, so that was about another text.
                if (NoteStore.StampNow(note.Id) != open.Stamp) continue;
                Try(app, "Phone_SaveFailed", () =>
                {
                    if (toRich)
                    {
                        var made = MarkdownView.ToNote(MarkdownNote.TextOf(open.Note), toKeep: true);
                        NoteStore.SetFormat(note.Id, NoteRecord.FormatRich, NotePackage.Write(made), NoteText.Of(made));
                    }
                    else
                    {
                        string made = NoteMarkdown.Converted(open.Note, detects: app.Settings["DetectMarkdown"] != "off");
                        NoteStore.SetFormat(note.Id, NoteRecord.FormatMarkdown, MarkdownNote.Encode(made), made);
                    }
                    if (app.Note.Current?.Id == note.Id) app.Note.Reload();
                    app.Side.Refresh();
                    app.Toast(w[toRich ? "St_ConvertedToRich" : "St_ConvertedToMarkdown"]);
                });
                return;
            }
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

        private static readonly (string Ending, string Icon, string Mime)[] Files =
            [("txt", "text", "text/plain"), ("rtf", "rich-text", "application/rtf"), ("html", "code", "text/html"), ("md", "markdown", "text/markdown")];

        /// <summary>The ways out of the app: another app, or a file of a kind the desktop apps write too.</summary>
        private static void SendOut(AppView app, NoteRecord note)
        {
            var w = app.Kit.W;
            // "Text file (*.txt)|*.txt|Rich text (*.rtf)|*.rtf|..." is the desktop's list, in every language.
            string[] names = w["Filter_Save"].Split('|');
            var choices = new List<(string, string?, bool, Action)>();
            if (app.Host.Share != null) choices.Add((w["Card_Share"], "share", false, () => app.Watch(Share(app, note))));
            foreach (var (ending, icon, mime) in Files)
                choices.Add((names[Array.IndexOf(names, "*." + ending) - 1], icon, false, () => app.Watch(Export(app, note, ending, mime))));
            Dialogs.List(app, NameOf(app, note.Title), choices);
        }

        private static async Task Export(AppView app, NoteRecord note, string ending, string mime)
        {
            var w = app.Kit.W;
            if (TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return;
            string name = FileName(NameOf(app, note.Title));
            try
            {
                if (NoteStore.LoadContent(note.Id) is not { } content) return;
                bool asSound = false;
                Func<string, Attachment?> stored = NoteStore.GetAttachment;
                if (!note.IsMarkdown && RecordingText.In(content, NoteStore.GetAttachment) is { Count: > 0 } recordings)
                {
                    if (await RecordingChoice.AsSound(app, recordings, ending) is not { } chosen) return;
                    asSound = chosen;
                    stored = RecordingText.Knowing(recordings, stored);
                }
                if (!NoteStore.IsOpen) return;   // locked meanwhile, and this would write the note without its password
                var type = new FilePickerFileType(ending) { Patterns = ["*." + ending], MimeTypes = [mime] };
                Task<Stream?> Pick() => app.Pick(() => app.Host.NewFile(files, new FilePickerSaveOptions { SuggestedFileName = name, DefaultExtension = ending, FileTypeChoices = [type] }));
                if (asSound)
                {
                    if (await Pick() is not { } page) return;
                    await using (page) await WritePage(app, note, content, stored, page);
                    if (NoteStore.IsOpen) app.Toast(w.Of("St_ExportedTo", name + "." + ending));
                    return;
                }
                var (file, isWhole) = AsFile(app, note, content, ending, stored);
                if (await Pick() is not { } to) return;
                await using (to) await to.WriteAsync(file);
                app.Toast(w.Of(isWhole ? "St_ExportedTo" : "St_ExportedToImgSkip", name + "." + ending));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w.Of("St_ExportFailed", ex.Message));
            }
        }

        private static (string Ground, string Text, string Accent, string Border) PageColors(Kit k)
        {
            string Hex(string brush) => k.P.Flat(brush) is ISolidColorBrush { Color: var c } ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "#808080";
            return (Hex("PaneBrush"), Hex("TextBrush"), Hex("PrimaryBrush"), Hex("CardBorderBrush"));
        }

        // A web page with an hour of sound is far more than a phone writes in a moment, or holds in one piece. So it goes
        // straight into the file, off the screen's own thread.
        private static async Task WritePage(AppView app, NoteRecord note, byte[] content, Func<string, Attachment?> stored, Stream to)
        {
            var (ground, text, accent, border) = PageColors(app.Kit);
            string title = NameOf(app, note.Title);
            Exception? problem = null;
            await app.Work(() =>
            {
                try { NoteHtmlFile.Write(to, NotePackage.Read(content), stored, title, ground, text, accent, border); }
                // Work leaves this one alone, and then the app would stay covered and never lock.
                catch (OutOfMemoryException ex) { throw new IOException(ex.Message, ex); }
            }, () => { }, ex => problem = ex);
            if (problem != null) throw problem;
        }

        // What the desktop's ExportNoteAs writes. A phone gives one file and no folder beside it, so a Markdown file goes
        // without its pictures and says so.
        private static (byte[] File, bool IsWhole) AsFile(AppView app, NoteRecord note, byte[] content, string ending, Func<string, Attachment?> stored)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            string source = note.IsMarkdown ? MarkdownNote.Decode(content) : "";
            if (ending is "txt" or "md" && note.IsMarkdown) return (Encoding.UTF8.GetBytes(source), true);
            var whole = note.IsMarkdown ? MarkdownView.ToNote(source, toKeep: true) : NotePackage.Read(content);
            whole = RecordingChoice.WordsOf(w, stored).InPlaceOf(whole);
            if (ending == "txt") return (Encoding.UTF8.GetBytes(NoteText.Of(whole)), true);
            if (ending == "md")
            {
                var (text, lost) = NoteMarkdownFile.Of(whole, "note.md", NoteStore.GetAttachment);
                return (Encoding.UTF8.GetBytes(text), lost == 0);
            }
            if (ending == "rtf")
            {
                using var file = new MemoryStream();
                NoteRtf.Write(whole, file, Png);
                return (file.ToArray(), true);
            }
            var (ground, ink, accent, border) = PageColors(k);
            return (Encoding.UTF8.GetBytes(NoteHtmlFile.Page(NoteHtmlFile.Of(whole, colors: true, NoteStore.GetAttachment), NameOf(app, note.Title), ground, ink, accent, border)), true);
        }

        // Rich Text knows PNG and JPEG. A picture that can't be drawn is left out.
        private static byte[]? Png(byte[] picture)
        {
            try
            {
                using var drawn = KillerNotes.Surface.PictureBitmap.Open(picture);
                using var file = new MemoryStream();
                drawn.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                return file.ToArray();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        }

        private static void History(AppView app, NoteRecord note)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var versions = NoteStore.ListHistory(note.Id);
            if (versions.Count == 0) { app.Toast(w["Hist_Empty"]); return; }
            Dialogs.List(app, w["Hist_Title"], versions.Select(v => (w.InOrder(v.Saved.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)), (string?)"history", false, (Action)(() =>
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
                            app.Toast(w.Of("St_VersionRestored", w.InOrder(v.Saved.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture))));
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

        /// <param name="isMarkdown">It is stored as Markdown, where only the # makes a heading.</param>
        /// <param name="readsMarkdown">A rich note with Markdown in it has headings of both kinds, as on the desktop.</param>
        internal static List<(int Level, string Text, int Block)> Headings(NoteEditor editor, bool isMarkdown, bool readsMarkdown)
        {
            var found = new List<(int, string, int)>();
            bool code = false;
            for (int i = 0; i < editor.Blocks.Count; i++)
            {
                if (!editor.Blocks[i].IsParagraph) continue;
                string text = NoteInlines.Text(editor.Blocks[i].Node).Trim();
                if (readsMarkdown && text.StartsWith("```", StringComparison.Ordinal)) code = !code;
                int marks = readsMarkdown && !code ? Services.Headings.LevelOfMarkdown(text) : 0, level = marks > 0 ? marks : isMarkdown ? 0 : editor.HeadingAt(i);
                if (marks > 0) text = text[marks..].Trim();
                if (level > 0 && text.Length > 0) found.Add((level, text, i));
            }
            return found;
        }

        internal static void Outline(AppView app)
        {
            if (app.Note.Editor is not { } editor || app.Note.Current is not { } note) return;
            var (k, w) = (app.Kit, app.Kit.W);
            var headings = Headings(editor, note.IsMarkdown, app.Note.Kind == NotePane.Reads.Markdown);
            if (headings.Count == 0) { app.Toast(w["Phone_NoHeadings"]); return; }
            var rows = new StackPanel();
            Dialog dialog = null!;
            foreach (var (level, text, block) in headings)
            {
                var label = k.Text(text, level == 1 ? 16.5 : 15.5, level == 1 ? "TextBrush" : "MutedTextBrush", TextWrapping.NoWrap);
                label.Margin = new(6 + (Math.Min(level, 4) - 1) * 18, 0, 6, 0);
                var row = k.Button(label, text, () => { app.Close(dialog); app.Note.GoTo(block); });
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
    }
}
