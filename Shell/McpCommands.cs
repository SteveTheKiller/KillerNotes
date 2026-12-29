using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.Serialization;
using System.Windows.Media;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    [DataContract]
    internal sealed class McpCommandResult
    {
        [DataMember(Name = "id", EmitDefaultValue = false)] public long Id { get; set; }
        [DataMember(Name = "title", EmitDefaultValue = false)] public string? Title { get; set; }
        [DataMember(Name = "name", EmitDefaultValue = false)] public string? Name { get; set; }
        [DataMember(Name = "color", EmitDefaultValue = false)] public string? Color { get; set; }
        [DataMember(Name = "output", EmitDefaultValue = false)] public string? Output { get; set; }
        [DataMember(Name = "warning", EmitDefaultValue = false)] public string? Warning { get; set; }
    }

    public partial class MainWindow
    {
        internal string ExecuteMcpCommand(string[] args)
        {
            if (!NoteStore.IsOpen) throw new InvalidOperationException("Open and unlock KillerNotes first");
            if (args.Length == 0) throw new ArgumentException("A command is required");
            string command = args[0].ToLowerInvariant();
            var values = args.Skip(1).ToList();
            if (KillerNotes.Cli.Program.IsReadCommand(command)) return NoteStore.ReadMcpCommand(args);
            if (TryExecuteMcpAction(command, values, out string actionJson)) return actionJson;
            if (NoteStore.IsReadOnly && command != "export") throw new InvalidOperationException("The database is read-only");
            if (!SaveCurrentNote(refreshList: false)) throw new IOException(StatusText.Text);
            McpCommandResult result;
            switch (command)
            {
                case "create":
                    {
                        string title = Take(values, "--title", required: true)!;
                        string content = Take(values, "--content", required: true)!;
                        string group = Take(values, "--group") ?? "";
                        string tags = Take(values, "--tags") ?? "";
                        string color = Take(values, "--title-color") ?? "";
                        RequireEmpty(values);
                        ValidateText(title, "title", 240);
                        ValidateOptionalText(content, "content", KillerNotes.Cli.Program.MaxContentCharacters);
                        ValidateOptionalText(tags, "tags", 1000);
                        if (color.Length > 0) ValidateColor(color);
                        group = TakeGroup(group);
                        long id = NoteStore.Create(ValidateText(title, "title", 240), Note.FormatMarkdown);
                        try { SaveMarkdown(id, title, ValidateOptionalText(content, "content", KillerNotes.Cli.Program.MaxContentCharacters)); }
                        catch
                        {
                            // The row exists before its text does. A failed save must not leave it empty, or a retry stacks another.
                            try { NoteStore.Delete(id); } catch { /* the save failure is the one to report */ }
                            throw;
                        }
                        if (group.Length > 0) NoteStore.SetNoteGroup(id, group);
                        if (tags.Length > 0) NoteStore.SetNoteTags(id, ValidateText(tags, "tags", 1000));
                        if (color.Length > 0) NoteStore.SetTitleColor(id, ValidateColor(color));
                        RefreshList();
                        result = new McpCommandResult { Id = id, Title = title };
                        break;
                    }
                case "update":
                    {
                        long id = TakeId(values);
                        var note = RequireNote(id);
                        string title = Take(values, "--title") ?? note.Title;
                        string? content = Take(values, "--content");
                        string? group = Take(values, "--group");
                        string? tags = Take(values, "--tags");
                        string? color = Take(values, "--title-color");
                        RequireEmpty(values);
                        ValidateText(title, "title", 240);
                        if (content != null) ValidateOptionalText(content, "content", KillerNotes.Cli.Program.MaxContentCharacters);
                        if (tags != null) ValidateOptionalText(tags, "tags", 1000);
                        if (!string.IsNullOrEmpty(color)) ValidateColor(color!);
                        if (group != null) group = TakeGroup(group);
                        if (content != null) SaveMarkdown(id, ValidateText(title, "title", 240), ValidateOptionalText(content, "content", KillerNotes.Cli.Program.MaxContentCharacters));
                        else if (!string.Equals(title, note.Title, StringComparison.Ordinal))
                        {
                            byte[] blob = NoteStore.LoadContent(id) ?? [];
                            string plain = note.Format == Note.FormatMarkdown ? MarkdownBlob.Decode(blob) : DocumentText(LoadNoteDocument(id));
                            NoteStore.Save(id, ValidateText(title, "title", 240), blob, plain);
                        }
                        if (group != null) NoteStore.SetNoteGroup(id, group);
                        if (tags != null) NoteStore.SetNoteTags(id, ValidateOptionalText(tags, "tags", 1000));
                        if (color != null) NoteStore.SetTitleColor(id, color.Length == 0 ? "" : ValidateColor(color));
                        RefreshList();
                        if (_currentId == id) OpenNote(id);
                        result = new McpCommandResult { Id = id, Title = title };
                        break;
                    }
                case "create-group":
                    {
                        string name = ValidateText(Take(values, "--name", true)!, "group", 240);
                        string parent = Take(values, "--parent") ?? "";
                        string? color = Take(values, "--color");
                        RequireEmpty(values);
                        if (!string.IsNullOrEmpty(color)) color = ValidateColor(color!);
                        var known = GroupPaths();
                        string shown = parent.Length == 0 ? name : KillerNotes.Cli.Program.ShowGroup(KillerNotes.Cli.Program.GroupPath(parent, known)) + " / " + name;
                        string path = KillerNotes.Cli.Program.GroupPath(shown, known);
                        if (path.Length == 0) throw new ArgumentException("Invalid group");
                        AddGroupPath(path);
                        if (!string.IsNullOrEmpty(color)) NoteStore.SetGroupColor(path, color!);
                        RefreshList(); result = new McpCommandResult { Name = KillerNotes.Cli.Program.ShowGroup(path) }; break;
                    }
                case "set-group-color":
                    {
                        string name = ValidateText(Take(values, "--name", true)!, "group", 240);
                        string color = Take(values, "--color", true)!;
                        RequireEmpty(values); name = RequireGroup(name); NoteStore.SetGroupColor(name, color.Length == 0 ? "" : ValidateColor(color));
                        RefreshList(); result = new McpCommandResult { Name = KillerNotes.Cli.Program.ShowGroup(name), Color = color }; break;
                    }
                case "set-title-color":
                    {
                        long id = TakeId(values); RequireNote(id);
                        string color = Take(values, "--color", true)!; RequireEmpty(values);
                        NoteStore.SetTitleColor(id, color.Length == 0 ? "" : ValidateColor(color));
                        RefreshList(); result = new McpCommandResult { Id = id, Color = color }; break;
                    }
                case "import-image":
                    {
                        string path = ValidateInputFile(Take(values, "--path", true)!, [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff"], 32 * 1024 * 1024);
                        string group = Take(values, "--group") ?? ""; RequireEmpty(values);
                        if (group.Length > 0) ValidateText(group, "group", 240);
                        long id = ImportImage(path);
                        if (group.Length > 0)
                        {
                            try { NoteStore.SetNoteGroup(id, TakeGroup(group)); }
                            catch
                            {
                                // The picture is already a note. A failed group must not leave it behind, or a retry stacks another.
                                try { NoteStore.Delete(id); } catch { /* the group failure is the one to report */ }
                                throw;
                            }
                        }
                        RefreshList(); result = new McpCommandResult { Id = id, Title = Path.GetFileNameWithoutExtension(path) }; break;
                    }
                case "export":
                    {
                        long id = TakeId(values); Note note = RequireNote(id);
                        string output = ValidateOutputPath(Take(values, "--output", true)!), kind = Path.GetExtension(output).ToLowerInvariant();
                        string? recordings = Take(values, "--recordings"); RequireEmpty(values);
                        if (recordings is not (null or "sound" or "text")) throw new ArgumentException("--recordings must be sound or text");
                        if (recordings != null && kind == ".knote") throw new ArgumentException("A .knote file always has the recordings and their transcriptions, so --recordings doesn't apply");
                        if (recordings == "sound" && !CanCarrySound(kind)) throw new ArgumentException("Only .html and .md can have recordings as sound");
                        bool leftOut = ExportForMcp(note, output, asSound: recordings != "text" && CanCarrySound(kind), out int notTranscribed);
                        string warning = (leftOut ? "Some pictures or recordings could not be written. " : "") +
                            (notTranscribed > 0 ? $"Recordings without a transcription, of which the file has only the length: {notTranscribed}." : "");
                        result = new McpCommandResult { Id = id, Output = output, Warning = warning.Length > 0 ? warning.TrimEnd() : null }; break;
                    }
                default: throw new ArgumentException("Unsupported write command");
            }
            return KillerNotes.Cli.Program.SerializeJson(result);
        }

        private static void SaveMarkdown(long id, string title, string content)
        {
            byte[] blob = MarkdownBlob.Encode(content);
            NoteStore.SaveMarkdown(id, title, blob, content);
        }

        /// <summary>Writes the export the way the app's own Export does: a failure leaves nothing
        /// half written, so a retry is not refused for a file that already exists. Returns true
        /// when something embedded was left out.</summary>
        private bool ExportForMcp(Note note, string output, bool asSound, out int notTranscribed)
        {
            notTranscribed = 0;
            if (_currentId == note.Id && !SaveCurrentNote(false)) throw new IOException(StatusText.Text);
            byte[] blob = NoteStore.LoadContent(note.Id) ?? [];
            if (note.Format != Note.FormatMarkdown && Path.GetExtension(output).ToLowerInvariant() is ".txt" or ".md" or ".html" or ".rtf"
                && RecordingText.In(blob, NoteStore.GetAttachment) is { Count: > 0 } recordings && AsNodes(blob) is { } tree)
            {
                if (!asSound) notTranscribed = recordings.Count(r => r.Transcript == null);
                return WriteWithRecordings(tree, output, note.Title, asSound, NoteStore.GetAttachment);
            }
            var doc = note.Format == Note.FormatMarkdown ? RenderedMarkdown(MarkdownBlob.Decode(blob)) : LoadNoteDocument(note.Id);
            switch (Path.GetExtension(output).ToLowerInvariant())
            {
                case ".rtf":
                    AtomicFile.Write(output, staged =>
                    {
                        using var stream = new FileStream(staged, FileMode.CreateNew);
#if NET48
                        WriteRtf(note.Id, doc, stream);
#else
                        WriteRtf(doc, stream);
#endif
                    });
                    break;
                case ".html":
                    string html = DocumentToHtml(doc, note.Title);
                    AtomicFile.Write(output, staged => File.WriteAllText(staged, html, Encoding.UTF8));
                    break;
                case ".md":
                    if (note.Format != Note.FormatMarkdown) return MarkdownExport.Write(doc, output, NoteStore.GetAttachment);
                    string source = MarkdownBlob.Decode(blob);
                    AtomicFile.Write(output, staged => File.WriteAllText(staged, source, Encoding.UTF8));
                    break;
                case ".knote": NoteStore.ExportNote(note.Id, output, null); break;
                case ".txt":
                    string text = DocumentText(doc);
                    AtomicFile.Write(output, staged => File.WriteAllText(staged, text, Encoding.UTF8));
                    break;
                default: throw new ArgumentException("Output must end in .txt, .md, .html, .rtf, or .knote");
            }
            return false;
        }

        // One row by id, not the whole list: a live note is one that is not in the trash, the
        // same rule List() applies with no search.
        private static Note RequireNote(long id) => NoteStore.GetNote(id) is { Deleted: null } note ? note : throw new InvalidOperationException("The note was not found");
        private static long TakeId(List<string> values) => long.TryParse(Take(values, "--id", true), NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : throw new ArgumentException("Invalid note id");
        /// <summary>Removes one option and its value. Arguments are read as option/value pairs
        /// from the start, so a value that happens to look like an option ("--title" as note
        /// content) is never mistaken for one; a repeated option is refused.</summary>
        private static string? Take(List<string> values, string name, bool required = false)
        {
            var at = OptionPositions(values, name);
            if (at.Count > 1) throw new ArgumentException("Duplicate " + name);
            if (at.Count == 0) { if (required) throw new ArgumentException("Missing " + name); return null; }
            int i = at[0];
            if (i + 1 >= values.Count) throw new ArgumentException("Missing value for " + name);
            string value = values[i + 1];
            values.RemoveRange(i, 2);
            return value;
        }

        /// <summary>Removes a value-less flag such as --confirm, read the same pairwise way.</summary>
        internal static bool TakeFlag(List<string> values, string name)
        {
            var at = OptionPositions(values, name);
            if (at.Count > 1) throw new ArgumentException("Duplicate " + name);
            if (at.Count == 0) return false;
            values.RemoveAt(at[0]);
            return true;
        }

        private static readonly HashSet<string> Flags = new(StringComparer.Ordinal) { "--allow-loss", "--confirm", "--dry-run" };

        /// <summary>Where an option name stands in OPTION position: walking from the start, every
        /// option other than a flag owns the next token as its value.</summary>
        private static List<int> OptionPositions(List<string> values, string name)
        {
            var found = new List<int>();
            for (int i = 0; i < values.Count; i += Flags.Contains(values[i]) ? 1 : 2)
                if (values[i] == name) found.Add(i);
            return found;
        }
        private static void RequireEmpty(List<string> values) { if (values.Count != 0) throw new ArgumentException("Invalid command arguments"); }
        private static string ValidateText(string value, string name, int maximum) => !string.IsNullOrWhiteSpace(value) && value.Length <= maximum ? value : throw new ArgumentException("Invalid " + name);
        private static string ValidateOptionalText(string value, string name, int maximum) => value.Length <= maximum ? value : throw new ArgumentException("Invalid " + name);
        private static string ValidateColor(string color) { try { _ = ColorConverter.ConvertFromString(color); return color; } catch { throw new ArgumentException("Color must be a named color or #RRGGBB value"); } }
        // The drive is checked before the file is looked at: even asking whether \\host\share\x
        // exists opens the SMB session that hands over the hash.
        private static string ValidateInputFile(string path, string[] extensions, long maximum) { string full = Path.GetFullPath(path); if (!Path.IsPathRooted(path) || !IsLocalDisk(full)) throw new ArgumentException("Invalid input file"); var info = new FileInfo(full); if (!info.Exists || info.Length > maximum || !extensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Invalid input file"); return full; }
        /// <summary>An import folder: absolute, on this machine's own drives, and existing.</summary>
        internal static string ValidateInputFolder(string path) { string full = Path.GetFullPath(path); if (!Path.IsPathRooted(path) || !IsLocalDisk(full) || !Directory.Exists(full)) throw new ArgumentException("Path must be an existing absolute folder on a local drive"); return full; }
        /// <summary>Command outputs stay on this machine's own drives. A text an agent read could
        /// otherwise aim an export at \\host\share, sending the notes and the user's NTLM hash
        /// off the machine. Every \\ form (UNC, \\?\, \\.\) and mapped network drives are refused.</summary>
        private static bool IsLocalDisk(string full)
        {
            if (full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            string? disk = Path.GetPathRoot(full);
#if !NET48
            // Everything is under one root here and a share is mounted somewhere below it, so it is the folder that
            // gets asked: the nearest one there is, for an output that has yet to be made.
            for (disk = full; disk != null && !Path.Exists(disk); disk = Path.GetDirectoryName(disk)) { }
#endif
            try { return new DriveInfo(disk!).DriveType != DriveType.Network; }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return false; }
        }
        /// <summary>An export folder: new, or an existing folder with nothing in it. The exporter writes the names it planned, so a folder with files would have them overwritten.</summary>
        private static string ValidateOutputFolder(string path) { string full = Path.GetFullPath(path); if (!Path.IsPathRooted(path) || !IsLocalDisk(full) || File.Exists(full) || !Directory.Exists(Path.GetDirectoryName(full)) || (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())) throw new ArgumentException("Export output must be a new or empty folder"); return full; }
        private static string ValidateOutputPath(string path) { string full = Path.GetFullPath(path); if (!Path.IsPathRooted(path) || !IsLocalDisk(full) || File.Exists(full) || Directory.Exists(full) || !Directory.Exists(Path.GetDirectoryName(full))) throw new ArgumentException("Output must be a new file in an existing folder"); return full; }
    }
}
