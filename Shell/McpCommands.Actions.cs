using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    /// <summary>An answer with only the parts its command filled in.</summary>
    [DataContract]
    internal sealed class McpActionResult
    {
        [DataMember(Name = "id", EmitDefaultValue = false)] public long Id { get; set; }
        [DataMember(Name = "title", EmitDefaultValue = false)] public string? Title { get; set; }
        [DataMember(Name = "format", EmitDefaultValue = false)] public string? Format { get; set; }
        [DataMember(Name = "content", EmitDefaultValue = false)] public string? Content { get; set; }
        [DataMember(Name = "output", EmitDefaultValue = false)] public string? Output { get; set; }
        [DataMember(Name = "count", EmitDefaultValue = false)] public int? Count { get; set; }
    }

    public partial class MainWindow
    {
        private bool TryExecuteMcpAction(string command, List<string> values, out string json)
        {
            json = "";
            if (TryExecuteMcpManagement(command, values, out json)) return true;
            if (command is not ("share" or "export-all" or "import-folder" or "detect-markdown" or "convert" or "templates" or "create-from-template" or "today" or "trash-list" or "trash" or "restore" or "pin" or "unpin" or "version-get" or "version-restore")) return false;
            if (NoteStore.IsReadOnly && command is not ("share" or "export-all" or "templates" or "trash-list" or "version-get" or "detect-markdown"))
                throw new InvalidOperationException("The database is read-only");
            if (command is not ("templates" or "trash-list" or "version-get") && !SaveCurrentNote(refreshList: false)) throw new IOException(StatusText.Text);
            var result = new McpActionResult();
            switch (command)
            {
                case "templates":
                    RequireEmpty(values);
                    json = SummariesOf(TemplateNotes());
                    return true;
                case "trash-list":
                    RequireEmpty(values);
                    json = SummariesOf(NoteStore.ListTrash());
                    return true;
                case "detect-markdown":
                    string? value = Take(values, "--value"); RequireEmpty(values);
                    if (value != null)
                    {
                        if (value is not ("on" or "off")) throw new ArgumentException("Value must be on or off");
                        App.SetSetting("DetectMarkdown", value);
                        RefreshList(preserveScroll: true);
                        UpdatePreviewState();
                    }
                    result.Content = DetectMarkdownGlobally ? "on" : "off";
                    break;
                case "share":
                    result.Id = TakeId(values); RequireNote(result.Id);
                    result.Output = ValidateOutputPath(Take(values, "--output", true)!);
                    string? password = Take(values, "--password"); RequireEmpty(values);
                    if (!string.Equals(Path.GetExtension(result.Output), ".knote", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Share output must end in .knote");
                    NoteStore.ExportNote(result.Id, result.Output, password);
                    break;
                case "export-all":
                    result.Output = ValidateOutputFolder(Take(values, "--output", true)!); RequireEmpty(values);
                    using (var vaultSource = NoteStore.OpenVaultSource())
                    {
                        var export = VaultExporter.Export(result.Output, NoteStore.List(), vaultSource, VaultExportText.From(Loc), null,
                            System.Threading.CancellationToken.None);
                        if (export.Failed > 0) throw new IOException($"{export.Failed} notes could not be exported; see export-report.md");
                        result.Count = export.Written;
                    }
                    break;
                case "import-folder":
                    {
                        // The same three stages as the menu, run inline: plan, then (unless --dry-run)
                        // prepare and write in one transaction. --dry-run is the preview.
                        string folder = ValidateInputFolder(Take(values, "--path", true)!); bool dryRun = TakeFlag(values, "--dry-run"); RequireEmpty(values);
                        var plan = FolderImporter.Plan(folder, NoteStore.ImportState(), System.Threading.CancellationToken.None);
                        result.Content = KillerNotes.Cli.Program.ShowGroup(PreviewText(plan, dialog: false));
                        result.Count = plan.Notes.Count;
                        if (dryRun || plan.Notes.Count == 0) break;
                        var ids = NoteStore.ImportBatch(FolderImporter.Prepare(plan, null, System.Threading.CancellationToken.None));
                        RefreshList();
                        result.Count = ids.Count;
                        result.Id = ids.FirstOrDefault();
                        break;
                    }
                case "create-from-template":
                    long templateId = TakeNamedId(values, "--template-id"); RequireNote(templateId);
                    string? title = Take(values, "--title"); string? group = Take(values, "--group"); RequireEmpty(values);
                    if (title != null) ValidateText(title, "title", 240);
                    if (group != null) group = TakeGroup(group);
                    result.Id = CreateFromTemplate(templateId, title, group, open: false);
                    if (result.Id < 0) throw new InvalidOperationException("The template could not be copied");
                    RefreshList(); result.Title = RequireNote(result.Id).Title;
                    break;
                case "today":
                    RequireEmpty(values); OpenTodayNote();
                    result.Id = NoteStore.ResolveTitle(TodayTitle());
                    if (result.Id < 0) throw new InvalidOperationException("Today's note could not be created");
                    result.Title = TodayTitle();
                    break;
                case "version-get":
                case "version-restore":
                    result.Id = TakeId(values); RequireNote(result.Id);
                    long versionId = TakeNamedId(values, "--version-id"); RequireEmpty(values);
                    if (!NoteStore.ListHistory(result.Id).Any(v => v.Id == versionId)) throw new InvalidOperationException("The version was not found for this note");
                    if (command == "version-get")
                    {
                        var version = NoteStore.LoadVersion(versionId) ?? throw new InvalidOperationException("The version was not found");
                        result.Title = version.Title; result.Content = version.Plain; result.Format = version.Format == Note.FormatMarkdown ? "markdown" : "rich";
                    }
                    else
                    {
                        if (!NoteStore.RestoreVersion(result.Id, versionId)) throw new InvalidOperationException("The version could not be restored");
                        NoteStore.ReindexLinks(result.Id);
                        RefreshList(); if (_currentId == result.Id) OpenNote(result.Id);
                    }
                    break;
                case "convert":
                    result.Id = TakeId(values); var source = RequireNote(result.Id);
                    string format = Take(values, "--format", true)!;
                    bool allowLoss = TakeFlag(values, "--allow-loss"); RequireEmpty(values);
                    if (format is not ("markdown" or "rich")) throw new ArgumentException("Format must be markdown or rich");
                    int target = format == "markdown" ? Note.FormatMarkdown : Note.FormatRich;
                    if (source.Format != target)
                    {
#if NET48
                        var document = source.IsMarkdown ? RichDocumentFromMarkdown(MarkdownBlob.Decode(NoteStore.LoadContent(result.Id)), 14) : LoadNoteDocument(result.Id);
                        var losses = target == Note.FormatMarkdown ? MarkdownConvert.Losses(document) : [];
#else
                        var document = source.IsMarkdown ? RenderedMarkdown(MarkdownBlob.Decode(NoteStore.LoadContent(result.Id))) : LoadNoteDocument(result.Id);
                        var losses = target == Note.FormatMarkdown ? NoteMarkdown.Losses(document) : [];
#endif
                        if (losses.Count > 0 && !allowLoss) throw new InvalidOperationException("Conversion loses formatting. Review these features and pass --allow-loss: " + string.Join("; ", losses.Select(Loc)));
                        NoteStore.Snapshot(result.Id, force: true);
                        string plain; byte[] blob;
#if NET48
                        if (target == Note.FormatMarkdown) { plain = AsMarkdown(document, NoteStore.LoadContent(result.Id)); blob = MarkdownBlob.Encode(plain); }
                        else { var range = new TextRange(document.ContentStart, document.ContentEnd); plain = range.Text; using var stream = new MemoryStream(); range.Save(stream, DataFormats.XamlPackage); blob = stream.ToArray(); }
#else
                        if (target == Note.FormatMarkdown) { plain = NoteMarkdown.Converted(document, DetectMarkdownGlobally); blob = MarkdownBlob.Encode(plain); }
                        else { plain = DocumentText(document); blob = Documents.NotePackage.Write(document); }
#endif
                        NoteStore.SetFormat(result.Id, target, blob, plain); NoteStore.SetLinks(result.Id, WikiLinks.Parse(plain));
                        RefreshList(); if (_currentId == result.Id) OpenNote(result.Id);
                    }
                    result.Format = format;
                    break;
                default:
                    result.Id = TakeId(values); RequireEmpty(values);
                    if (command == "restore")
                    {
                        if (!NoteStore.ListTrash().Any(n => n.Id == result.Id)) throw new InvalidOperationException("The trashed note was not found");
                        NoteStore.Restore(result.Id);
                    }
                    else
                    {
                        RequireNote(result.Id);
                        if (command == "trash") { NoteStore.Trash(result.Id); if (_currentId == result.Id) CloseCurrentNote(); }
                        else NoteStore.SetPinned(result.Id, command == "pin");
                    }
                    RefreshList();
                    break;
            }
            json = KillerNotes.Cli.Program.SerializeJson(result);
            return true;
        }

        private bool TryExecuteMcpManagement(string command, List<string> values, out string json)
        {
            json = "";
            if (command is not ("rename-group" or "delete-group" or "tag-definitions" or "create-tag" or "rename-tag" or "delete-tag" or "set-tag-color" or "template-group" or "daily-group" or "backup-now" or "permanent-delete" or "empty-trash")) return false;
            if (NoteStore.IsReadOnly && command is not ("tag-definitions" or "template-group" or "daily-group" or "backup-now")) throw new InvalidOperationException("The database is read-only");
            if (command is "delete-group" or "delete-tag" or "permanent-delete" or "empty-trash")
            {
                if (!TakeFlag(values, "--confirm")) throw new ArgumentException("This command requires --confirm");
            }
            if (command != "tag-definitions" && !SaveCurrentNote(refreshList: false)) throw new IOException(StatusText.Text);
            var result = new McpActionResult();
            bool refresh = false;
            switch (command)
            {
                case "tag-definitions":
                    RequireEmpty(values);
                    var tagOrder = NoteStore.ListTags().Select(t => t.Name).ToList();
                    json = KillerNotes.Cli.Program.SerializeJson(KillerNotes.Cli.Program.Tags("", (Microsoft.Data.Sqlite.SqliteConnection)NoteStore.OpenSession!).OrderBy(t => tagOrder.IndexOf(t.Name)).ToList());
                    return true;
                case "template-group":
                case "daily-group":
                    string setting = command == "template-group" ? TemplatesGroupSetting : DailyGroupSetting;
                    string? selection = Take(values, "--name"); RequireEmpty(values);
                    if (selection != null) { if (selection.Length > 0) selection = RequireGroup(selection); SetDbScopedSetting(setting, selection.Length == 0 ? null : selection); _sync?.Look(); }
                    result.Content = KillerNotes.Cli.Program.ShowGroup(DbScopedSetting(setting) ?? "");
                    break;
                case "backup-now":
                    result.Output = ValidateOutputPath(Take(values, "--output", true)!); RequireEmpty(values);
                    if (!string.Equals(Path.GetExtension(result.Output), ".kndb", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Backup output must end in .kndb");
                    NoteStore.BackupTo(result.Output);
                    break;
                case "rename-group":
                case "delete-group":
                    string path = RequireGroup(Take(values, "--name", true)!);
                    if (command == "rename-group")
                    {
                        string leaf = ValidateText(Take(values, "--new-name", true)!, "group", 240); RequireEmpty(values);
                        if (leaf.Contains(NoteStore.GroupSep)) throw new ArgumentException("A new group name must be a leaf name");
                        string renamed = NoteStore.GroupPath(NoteStore.GroupParentOf(path), leaf);
                        if (!string.Equals(path, renamed, StringComparison.OrdinalIgnoreCase) && NoteStore.ListGroupTree().Any(g => string.Equals(g.Path, renamed, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("A sibling group already has that name");
                        NoteStore.RenameGroup(path, leaf);
                        RepointGroupSettings(path, renamed);   // Templates.cs
                        result.Content = KillerNotes.Cli.Program.ShowGroup(renamed);
                    }
                    else
                    {
                        RequireEmpty(values); NoteStore.DeleteGroup(path);
                        RepointGroupSettings(path, null);   // Templates.cs
                    }
                    refresh = true;
                    break;
                case "create-tag":
                case "rename-tag":
                case "delete-tag":
                case "set-tag-color":
                    string tag = ValidateTagName(Take(values, "--name", true)!);
                    if (command != "create-tag") tag = NoteStore.ListTags().FirstOrDefault(t => string.Equals(t.Name, tag, StringComparison.OrdinalIgnoreCase)).Name ?? throw new InvalidOperationException("The tag was not found");
                    if (command == "rename-tag")
                    {
                        string renamed = ValidateTagName(Take(values, "--new-name", true)!); RequireEmpty(values);
                        if (!string.Equals(tag, renamed, StringComparison.OrdinalIgnoreCase) && NoteStore.ListTags().Any(t => string.Equals(t.Name, renamed, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("A tag already has that name");
                        NoteStore.RenameTag(tag, renamed); result.Content = renamed;
                    }
                    else if (command == "delete-tag") { RequireEmpty(values); NoteStore.DeleteTag(tag); }
                    else
                    {
                        string color = Take(values, "--color", command == "set-tag-color") ?? ""; RequireEmpty(values);
                        if (color.Length > 0) ValidateColor(color);
                        if (command == "create-tag") NoteStore.AddTag(tag, color); else NoteStore.SetTagColor(tag, color);
                        result.Content = tag;
                    }
                    refresh = true;
                    break;
                case "permanent-delete":
                    result.Id = TakeId(values); RequireEmpty(values);
                    if (!NoteStore.ListTrash().Any(n => n.Id == result.Id)) throw new InvalidOperationException("Only a trashed note can be permanently deleted");
                    if (_currentId == result.Id) CloseCurrentNote();
                    NoteStore.DeleteForever(result.Id); refresh = true;
                    break;
                case "empty-trash":
                    RequireEmpty(values);
                    if (NoteStore.ListTrash().Any(n => n.Id == _currentId)) CloseCurrentNote();
                    result.Count = NoteStore.EmptyTrash(); refresh = true;
                    break;
            }
            if (refresh) RefreshList();
            json = KillerNotes.Cli.Program.SerializeJson(result);
            return true;
        }

        private static string SummariesOf(IEnumerable<Note> notes) =>
            KillerNotes.Cli.Program.SerializeJson(KillerNotes.Cli.Program.Summaries((Microsoft.Data.Sqlite.SqliteConnection)NoteStore.OpenSession!, notes.Select(n => n.Id).ToList()));

        private static List<string> GroupPaths() => NoteStore.ListGroupTree().Select(g => g.Path).ToList();

        /// <summary>The group a command puts a note in, "Work / Home". A nested one is made if it isn't there, with the
        /// groups above it.</summary>
        private static string TakeGroup(string text)
        {
            string path = KillerNotes.Cli.Program.GroupPath(ValidateOptionalText(text, "group", 240), GroupPaths());
            if (path.Contains(NoteStore.GroupSep)) AddGroupPath(path);
            return path;
        }

        private static void AddGroupPath(string path)
        {
            string parent = "";
            foreach (string leaf in path.Split([NoteStore.GroupSep], StringSplitOptions.None))
            {
                string full = NoteStore.GroupPath(parent, leaf);
                NoteStore.AddGroup(full, parent);   // leaves one that is there as it is
                parent = full;
            }
        }

        private static string RequireGroup(string text)
        {
            var known = GroupPaths();
            string path = KillerNotes.Cli.Program.GroupPath(text, known);
            return known.FirstOrDefault(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("The group was not found");
        }
        private static string ValidateTagName(string name) { ValidateText(name, "tag", 240); if (name.Contains(',') || name.Trim() != name) throw new ArgumentException("Tag names cannot contain commas or surrounding spaces"); return name; }
        private static long TakeNamedId(List<string> values, string name) => long.TryParse(Take(values, name, true), NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : throw new ArgumentException("Invalid " + name);
    }
}
