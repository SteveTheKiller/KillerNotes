// ═══════════════════════════════════════════════════════════
//  FOLDER IMPORTER  -  a folder of Markdown files as notes
// ═══════════════════════════════════════════════════════════
//
// The way in (1.6.0, KN-P03), the counterpart of VaultExporter: an Obsidian vault, a KillerNotes
// export, or the Markdown export of another app. Three stages, so nothing changes until the
// user has seen what will happen and said yes:
//
//   Plan     (any thread)  reads the folder: each .md file's front matter, its group from its
//                          folders, the pictures and audio it links to, and what cannot come in -
//                          other file types, ![[embeds]], files over the size limit, missing files.
//                          Files imported before with the same content are counted, not planned,
//                          so importing a folder twice never makes duplicates.
//   Prepare  (STA thread)  turns each planned file into a note: Markdown as written when it has no
//                          pictures or audio, otherwise rich text with the pictures embedded and
//                          WAV/FLAC audio as recording chips. Links are rewritten to point at the
//                          imported notes by title. Cancelable; writes nothing.
//   Apply    (UI thread)   NoteStore.ImportBatch: every note, group, tag, payload and link in one
//                          transaction, so a failure or a closed app leaves the notepad as it was.
//
// Web pictures are never downloaded: they stay links. #tags written in the text stay text; only
// front matter tags become KillerNotes tags.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
#if NET48
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
#else
using KillerNotes.Documents;
#endif

namespace KillerNotes.Services
{
    internal sealed class ImportCandidate
    {
        public string FullPath = "";
        public string File = "";                 // relative to the imported folder, '/' separated
        public string Title = "";
        public List<string> Group = [];
        public List<string> Tags = [];
        public DateTime? Created, Modified;
        public bool Pinned;
        public string Color = "";
        public string Body = "";
        public string Hash = "";
        public string SourceKey = "";
        public bool PlainText;                  // a .txt: its text exactly, nothing rewritten
    }

    /// <summary>A file or folder, or part of one, that will not come in. Reason: type, large, embed,
    /// missing, audio, unlinked, link or unreadable.</summary>
    internal sealed record ImportSkip(string File, string Reason);

    internal sealed class ImportPlan
    {
        public string Folder = "";
        public List<ImportCandidate> Notes = [];
        public List<ImportSkip> Skipped = [];
        public List<string> NewGroups = [];
        public List<string> Clashes = [];
        public int AlreadyImported;
        public long MaxBytes = FolderImporter.DefaultMaxBytes;   // the limit the preview applied; Prepare applies it too
    }

    internal static class FolderImporter
    {
        public const long DefaultMaxBytes = 50L * 1024 * 1024;

        private static readonly HashSet<string> NoteExts = new(StringComparer.OrdinalIgnoreCase) { ".md", ".markdown" };
        private static readonly HashSet<string> PictureExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff" };
        private static readonly HashSet<string> RecordingExts = new(StringComparer.OrdinalIgnoreCase) { ".wav", ".flac" };
        private static readonly HashSet<string> OtherAudioExts = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".m4a", ".ogg", ".opus", ".aac", ".webm" };

        // [text](destination) and ![alt](destination); the destination bracketed or bare.
        private static readonly Regex LinkRx = new(@"(!?)\[([^\]\r\n]*)\]\((?:<([^>\r\n]+)>|([^)\s]+))\)", RegexOptions.Compiled);
        private static readonly Regex EmbedRx = new(@"!\[\[[^\]\r\n]+\]\]", RegexOptions.Compiled);
        private static readonly Regex WikiRx = new(@"\[\[([^\[\]\r\n|\\]{1,200})(?:(\\?\|)([^\[\]\r\n]{0,200}))?\]\]", RegexOptions.Compiled);

        // ---- Plan ----

        public static ImportPlan Plan(string folder, ImportState state, CancellationToken token, long maxBytes = DefaultMaxBytes)
        {
            string root = Path.GetFullPath(folder).TrimEnd('\\', '/');
            var plan = new ImportPlan { Folder = root, MaxBytes = maxBytes };
            string Rel(string full) => full.Substring(root.Length + 1).Replace('\\', '/');
            // A KillerNotes export carries its own report and manifest; neither is a note.
            bool ownExport = File.Exists(Path.Combine(root, VaultExporter.ManifestName));
            var others = new List<string>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in Files(root, plan))
            {
                token.ThrowIfCancellationRequested();
                string rel = Rel(path);
                if (ownExport && (rel == VaultExporter.ReportName || rel == VaultExporter.ManifestName)) continue;
                if (!NoteExts.Contains(Path.GetExtension(path))) { others.Add(path); continue; }
                PlanNote(path, rel, plainText: false, state, plan, maxBytes, used);
            }

            foreach (string path in others)
            {
                if (used.Contains(path)) continue;
                string ext = Path.GetExtension(path);
                bool media = PictureExts.Contains(ext) || RecordingExts.Contains(ext) || OtherAudioExts.Contains(ext);
                plan.Skipped.Add(new ImportSkip(Rel(path), media ? "unlinked" : "type"));
            }

            return Finish(plan, state);
        }

        /// <summary>One file opened from Explorer or Ctrl+O (Shell/Sharing.cs, ImportExport.cs):
        /// the same rules as a folder, with the file's own folder as the root, so it lands
        /// ungrouped. Anything but Markdown is plain text: no front matter, no links to files.</summary>
        public static ImportPlan PlanFile(string path, ImportState state, long maxBytes = DefaultMaxBytes)
        {
            string full = Path.GetFullPath(path);
            var plan = new ImportPlan { Folder = Path.GetDirectoryName(full)!, MaxBytes = maxBytes };
            bool plainText = !NoteExts.Contains(Path.GetExtension(full));
            PlanNote(full, Path.GetFileName(full), plainText, state, plan, maxBytes, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return Finish(plan, state);
        }

        /// <summary>The key and content hash a file is remembered by (NoteStore.ImportedNoteFor).</summary>
        public static (string Key, string Hash) SourceOf(string path)
        {
            string full = Path.GetFullPath(path);
            return (KeyOf(full), Hex(File.ReadAllBytes(full)));
        }

        // On Linux, Note.md and note.md are two files, and Notes and notes two folders.
#if NET48
        private const StringComparison PathCase = StringComparison.OrdinalIgnoreCase;
        private static string KeyOf(string path) => path.ToLowerInvariant();
#else
        private const StringComparison PathCase = StringComparison.Ordinal;
        private static string KeyOf(string path) => path;

        /// <summary>The path with every link on the way to it followed, whether or not the file is there.</summary>
        private static string RealPath(string path)
        {
            var rest = new Stack<string>(path.Split(Path.DirectorySeparatorChar).Reverse());
            string at = Path.GetPathRoot(path)!;
            if (OperatingSystem.IsWindows()) rest.Pop();   // the drive
            for (int links = 0; rest.Count > 0;)
            {
                string name = rest.Pop();
                if (name is "" or ".") continue;
                if (name == "..") { at = Path.GetDirectoryName(at) ?? at; continue; }
                string next = Path.Combine(at, name);
                if (new FileInfo(next).LinkTarget is not { } target) { at = next; continue; }
                if (++links > 40) throw new IOException("Too many links: " + path);
                if (Path.IsPathRooted(target)) { at = Path.GetPathRoot(target)!; target = target.Substring(at.Length); }
                foreach (string part in target.Split(Path.DirectorySeparatorChar).Reverse()) rest.Push(part);
            }
            return at;
        }
#endif

        /// <summary>A file's text by its byte order mark: UTF-16 and UTF-32 files (Notepad's
        /// Unicode, PowerShell 5's Out-File) decode as such, anything without a mark as UTF-8.</summary>
        private static string Decode(byte[] bytes)
        {
            using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        private static void PlanNote(string path, string rel, bool plainText, ImportState state, ImportPlan plan, long maxBytes, HashSet<string> used)
        {
            if (new FileInfo(path).Length > maxBytes) { plan.Skipped.Add(new ImportSkip(rel, "large")); return; }

            byte[] bytes = File.ReadAllBytes(path);
            string text = Decode(bytes).TrimStart('﻿').Replace("\r\n", "\n");
            string hash = Hex(bytes);
            string key = KeyOf(path);
            var (front, body) = plainText ? (new Dictionary<string, object>(), text) : SplitFrontMatter(text);
            bool already = state.Sources.Contains(key + "|" + hash);
            // An already-imported note's files still count as used, so they are not listed as
            // unlinked; only a note that is coming in reports what it cannot bring.
            if (!plainText)
                foreach (string media in MediaIn(body, Path.GetDirectoryName(path)!, rel, plan, maxBytes, report: !already))
                    used.Add(media);
            if (already) { plan.AlreadyImported++; return; }

            var note = new ImportCandidate
            {
                FullPath = path, File = rel, Body = body, Hash = hash, SourceKey = key,
                Title = Path.GetFileNameWithoutExtension(path),
                Group = rel.Split('/').Take(rel.Count(c => c == '/')).ToList(),
                PlainText = plainText,
            };
            ApplyFrontMatter(note, front);
            if (!plainText && EmbedRx.IsMatch(body)) plan.Skipped.Add(new ImportSkip(rel, "embed"));
            plan.Notes.Add(note);
        }

        /// <summary>Sorts the plan and works out the clashes and new groups for the preview.</summary>
        private static ImportPlan Finish(ImportPlan plan, ImportState state)
        {
            plan.Notes = [.. plan.Notes.OrderBy(n => n.File, StringComparer.OrdinalIgnoreCase)];
            plan.Clashes = [.. plan.Notes.Where(n => state.Titles.Contains(TextFold.Fold(n.Title.Trim()))).Select(n => n.Title)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase)];
            var groups = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var note in plan.Notes)
                for (int depth = 1; depth <= note.Group.Count; depth++)
                {
                    string path = string.Join(NoteStore.GroupSep, note.Group.Take(depth));
                    if (!state.Groups.Contains(path)) groups.Add(string.Join(" / ", note.Group.Take(depth)));
                }
            plan.NewGroups = [.. groups];
            plan.Skipped = [.. plan.Skipped.Distinct().OrderBy(s => s.File, StringComparer.OrdinalIgnoreCase)];
            return plan;
        }

        /// <summary>Every file under root, skipping dot folders (.obsidian, .git, .trash): app
        /// settings and version control, not notes. A junction or link is listed and not followed,
        /// since one pointing back up the tree would never end, and a folder that will not open is
        /// listed rather than ending the import of everything else. Only root itself may throw.</summary>
        private static IEnumerable<string> Files(string root, ImportPlan plan)
        {
            string Rel(string full) => full.Substring(root.Length + 1).Replace('\\', '/');
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                string[] files, folders;
                try
                {
                    files = Directory.GetFiles(dir);
                    folders = Directory.GetDirectories(dir);
                }
                catch (Exception ex) when (dir != root && ex is IOException or UnauthorizedAccessException)
                {
                    plan.Skipped.Add(new ImportSkip(Rel(dir), "unreadable"));
                    continue;
                }
                foreach (string file in files)
                {
#if !NET48
                    // One that points at another file of this folder comes in like any other.
                    if (new FileInfo(file).LinkTarget != null && !(File.Exists(file) && Inside(file, root))) { plan.Skipped.Add(new ImportSkip(Rel(file), "link")); continue; }
#endif
                    yield return file;
                }
                foreach (string sub in folders)
                {
                    if (Path.GetFileName(sub).StartsWith(".", StringComparison.Ordinal)) continue;
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(sub); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        plan.Skipped.Add(new ImportSkip(Rel(sub), "unreadable"));
                        continue;
                    }
                    if ((attributes & FileAttributes.ReparsePoint) != 0 && LinkFolder.IsLink(sub)) plan.Skipped.Add(new ImportSkip(Rel(sub), "link"));
                    else pending.Push(sub);
                }
            }
        }

        /// <summary>The local pictures and WAV/FLAC files a note links to, as full paths. With
        /// report set, what cannot come in is added to the plan's skipped list.</summary>
        private static IEnumerable<string> MediaIn(string body, string dir, string rel, ImportPlan plan, long maxBytes, bool report)
        {
            foreach (var link in Links(body))
            {
                string? local = LocalPath(link.Destination, dir);
                if (local == null) continue;
                string ext = Path.GetExtension(local);
                if (NoteExts.Contains(ext)) continue;
                bool picture = link.Image && PictureExts.Contains(ext);
                bool recording = RecordingExts.Contains(ext);
                if (!picture && !recording)
                {
                    if (report && OtherAudioExts.Contains(ext)) plan.Skipped.Add(new ImportSkip(rel + ": " + link.Destination, "audio"));
                    continue;
                }
                // Checked before the file is touched: a UNC link must never reach the network.
                if (!Inside(local, plan.Folder)) { if (report) plan.Skipped.Add(new ImportSkip(rel + ": " + link.Destination, "outside")); continue; }
                if (!File.Exists(local)) { if (report) plan.Skipped.Add(new ImportSkip(rel + ": " + link.Destination, "missing")); continue; }
                if (new FileInfo(local).Length > maxBytes) { if (report) plan.Skipped.Add(new ImportSkip(rel + ": " + link.Destination, "large")); continue; }
                yield return local;
            }
        }

        private sealed record MdLink(Match Match, bool Image, string Text, string Destination);

        private static IEnumerable<MdLink> Links(string body)
        {
            bool fenced = false;
            foreach (string line in body.Split('\n'))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)) fenced = !fenced;
                else if (!fenced)
                    foreach (Match m in LinkRx.Matches(line))
                        yield return new MdLink(m, m.Groups[1].Value == "!", m.Groups[2].Value,
                            m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
            }
        }

        /// <summary>A link destination as a local file path, or null for a web or mail address.</summary>
        private static string? LocalPath(string destination, string dir)
        {
            if (destination.Contains("://") || destination.StartsWith("#", StringComparison.Ordinal) ||
                destination.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return null;
            int hash = destination.IndexOf('#');
            if (hash > 0) destination = destination.Substring(0, hash);
            try
            {
                string path = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(destination).Replace('/', Path.DirectorySeparatorChar)));
#if !NET48
                // Written on Windows, where a backslash parts folders. Here it can also be in a file's name, so that one goes first.
                if (destination.Contains('\\') && !File.Exists(path))
                    path = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(destination).Replace('\\', Path.DirectorySeparatorChar)));
#endif
                return path;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        }

        /// <summary>True when a resolved path sits under the imported folder. A note can only bring
        /// in files from the folder the user chose, never from elsewhere on the disk or a share,
        /// and on Linux, where they are common, not through a link either.</summary>
        private static bool Inside(string local, string root)
        {
            if (local.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            if (!Under(local, root)) return false;
#if NET48
            return true;
#else
            try { return Under(RealPath(local), RealPath(root)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
#endif
        }

        private static bool Under(string path, string folder) =>
            path.StartsWith(folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, PathCase);

        // ---- Front matter ----

        private static (Dictionary<string, object> Front, string Body) SplitFrontMatter(string text)
        {
            var front = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (!text.StartsWith("---\n", StringComparison.Ordinal)) return (front, text);
            int end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            if (end < 0) return (front, text);
            int bodyStart = text.IndexOf('\n', end + 4);
            string body = bodyStart < 0 ? "" : text.Substring(bodyStart + 1);
            string? listKey = null;
            foreach (string raw in text.Substring(4, end - 3).Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.Length == 0) continue;
                if (listKey != null && line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
                {
                    ((List<string>)front[listKey]).Add(Unquote(line.TrimStart().Substring(2)));
                    continue;
                }
                listKey = null;
                int colon = line.IndexOf(':');
                if (colon <= 0 || char.IsWhiteSpace(line[0])) continue;
                string key = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1).Trim();
                if (value.Length == 0) { front[key] = new List<string>(); listKey = key; }
                else if (value.StartsWith("[", StringComparison.Ordinal) && value.EndsWith("]", StringComparison.Ordinal))
                    front[key] = SplitInline(value.Substring(1, value.Length - 2)).Select(Unquote).Where(v => v.Length > 0).ToList();
                else front[key] = Unquote(value);
            }
            return (front, body.TrimStart('\n'));
        }

        /// <summary>Splits a YAML flow list on commas outside quotes.</summary>
        private static IEnumerable<string> SplitInline(string items)
        {
            var sb = new StringBuilder();
            char quote = '\0';
            for (int i = 0; i < items.Length; i++)
            {
                char c = items[i];
                if (quote != '\0')
                {
                    if (c == '\\' && quote == '"' && i + 1 < items.Length) { sb.Append(c).Append(items[++i]); continue; }
                    if (c == quote) quote = '\0';
                    sb.Append(c);
                }
                else if (c is '"' or '\'') { quote = c; sb.Append(c); }
                else if (c == ',') { yield return sb.ToString(); sb.Clear(); }
                else sb.Append(c);
            }
            if (sb.Length > 0) yield return sb.ToString();
        }

        private static string Unquote(string value)
        {
            value = value.Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                return value.Substring(1, value.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'')
                return value.Substring(1, value.Length - 2).Replace("''", "'");
            return value;
        }

        private static void ApplyFrontMatter(ImportCandidate note, Dictionary<string, object> front)
        {
            string? Text(params string[] keys) => keys.Select(k => front.TryGetValue(k, out var v) ? v as string : null).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (Text("title") is string title) note.Title = title.Trim();
            if (front.TryGetValue("tags", out var tags))
                note.Tags = (tags as List<string> ?? SplitInline((string)tags).Select(Unquote).ToList())
                    .Select(t => t.Trim().TrimStart('#').Replace(",", "")).Where(t => t.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            note.Created = Date(Text("created", "date"));
            note.Modified = Date(Text("modified", "updated"));
            note.Pinned = string.Equals(Text("pinned"), "true", StringComparison.OrdinalIgnoreCase);
            if (Text("color") is string color && Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$")) note.Color = color.ToUpperInvariant();
        }

        /// <summary>A front matter date. One with a zone (2025-01-02T03:04:00Z) comes back as local
        /// time; one without is taken as already local, which is how KillerNotes writes them.</summary>
        private static DateTime? Date(string? text) =>
            text != null && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var when)
                ? when : null;

        private static string Hex(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        // ---- Prepare ----

        /// <summary>Builds every planned note's body. Needs an STA thread for the rich ones; writes
        /// nothing, so canceling here leaves the notepad untouched.</summary>
        public static List<PreparedImport> Prepare(ImportPlan plan, IProgress<int>? progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // Link targets: a note's path without .md, and its file name when that is unique.
            var byPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Two notes can differ only in case on Linux, so the exact path goes first.
            var byExactPath = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var note in plan.Notes) byPath[StripExt(note.File)] = byExactPath[StripExt(note.File)] = note.Title;
            var byName = plan.Notes.GroupBy(n => Path.GetFileNameWithoutExtension(n.File), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Title, StringComparer.OrdinalIgnoreCase);
            string? TitleFor(string target)
            {
                target = target.Trim().Replace('\\', '/');
                if (byExactPath.TryGetValue(StripExt(target), out var t) || byPath.TryGetValue(StripExt(target), out t)) return t;
                return byName.TryGetValue(Path.GetFileNameWithoutExtension(target), out t) ? t : null;
            }

            var prepared = new List<PreparedImport>();
            int done = 0;
            foreach (var note in plan.Notes)
            {
                token.ThrowIfCancellationRequested();
                string dir = Path.GetDirectoryName(note.FullPath)!;
                var media = new Dictionary<string, string>();   // token -> full path
                string body = note.PlainText ? note.Body : TokenizeMedia(RewriteLinks(note.Body, dir, plan.Folder, TitleFor), dir, plan.Folder, media, plan.MaxBytes);
                var item = new PreparedImport
                {
                    Title = note.Title,
                    Group = string.Join(NoteStore.GroupSep, note.Group),
                    Tags = note.Tags,
                    Created = note.Created ?? File.GetCreationTime(note.FullPath),
                    Modified = note.Modified ?? File.GetLastWriteTime(note.FullPath),
                    Pinned = note.Pinned,
                    Color = note.Color,
                    SourceKey = note.SourceKey,
                    SourceHash = note.Hash,
                };
                if (media.Count == 0)
                {
                    item.Format = 1;
                    item.Content = MarkdownBlob.Encode(body);
                    item.Plain = body;
                }
                else
                {
#if NET48
                    var doc = MarkdownConvert.ToDocument(body, 13, tables: true);
                    PlaceMedia(doc.Blocks, media, item.Attachments);
                    doc.FontFamily = new FontFamily("Segoe UI");
                    doc.FontSize = 13;
                    var range = new TextRange(doc.ContentStart, doc.ContentEnd);
                    using var ms = new MemoryStream();
                    range.Save(ms, DataFormats.XamlPackage);
                    item.Content = ms.ToArray();
                    item.Plain = range.Text;
#else
                    var doc = PlaceMedia(Screens.MarkdownView.ToNote(body, toKeep: true), media, item.Attachments).With("FontFamily", "Segoe UI").With("FontSize", "13");
                    item.Content = NotePackage.Write(doc);
                    item.Plain = NoteText.Of(doc);
#endif
                }
                item.Links = WikiLinks.Parse(item.Plain);
                prepared.Add(item);
                progress?.Report(++done);
            }
            return prepared;
        }

        private static string StripExt(string path) =>
            NoteExts.Contains(Path.GetExtension(path)) ? path.Substring(0, path.Length - Path.GetExtension(path).Length) : path;

        /// <summary>[[path|label]] and [text](other.md) become [[Title|label]] links to the imported
        /// notes; anything that does not name one of them is left as written. Code fences are left
        /// alone, and a table row keeps its pipe escaped.</summary>
        internal static string RewriteLinks(string body, string dir, string root, Func<string, string?> titleFor)
        {
            var lines = body.Split('\n');
            bool fenced = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)) { fenced = !fenced; continue; }
                if (fenced) continue;
                string pipe = trimmed.StartsWith("|", StringComparison.Ordinal) ? "\\|" : "|";
                string Link(string title, string label) => label == title ? "[[" + title + "]]" : "[[" + title + pipe + label + "]]";
                lines[i] = WikiRx.Replace(lines[i], m =>
                {
                    if (titleFor(m.Groups[1].Value) is not string title) return m.Value;
                    return Link(title, m.Groups[3].Success ? m.Groups[3].Value : m.Groups[1].Value.Trim());
                });
                lines[i] = LinkRx.Replace(lines[i], m =>
                {
                    if (m.Groups[1].Value == "!") return m.Value;
                    string dest = m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
                    if (LocalPath(dest, dir) is not string local || !NoteExts.Contains(Path.GetExtension(local))) return m.Value;
                    if (!local.StartsWith(root + Path.DirectorySeparatorChar, PathCase)) return m.Value;
                    if (titleFor(local.Substring(root.Length + 1)) is not string title) return m.Value;
                    string text = m.Groups[2].Value;
                    return Link(title, text.Length == 0 ? title : text);
                });
            }
            return string.Join("\n", lines);
        }

        /// <summary>Swaps each local picture and recording link for a private-use token the
        /// Markdown converter carries through as text, so PlaceMedia can put the real thing there.</summary>
        private static string TokenizeMedia(string body, string dir, string root, Dictionary<string, string> media, long maxBytes)
        {
            var lines = body.Split('\n');
            bool fenced = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)) { fenced = !fenced; continue; }
                if (fenced) continue;
                lines[i] = LinkRx.Replace(lines[i], m =>
                {
                    string dest = m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
                    if (LocalPath(dest, dir) is not string local || !Inside(local, root) || !File.Exists(local)) return m.Value;
                    string ext = Path.GetExtension(local);
                    bool picture = m.Groups[1].Value == "!" && PictureExts.Contains(ext);
                    if (!picture && !RecordingExts.Contains(ext)) return m.Value;
                    if (new FileInfo(local).Length > maxBytes) return m.Value;   // the preview listed it as too large
                    string token = "" + media.Count.ToString(CultureInfo.InvariantCulture) + "";
                    media[token] = local;
                    return token;
                });
            }
            return string.Join("\n", lines);
        }

        private static readonly Regex TokenRx = new("(\\d+)", RegexOptions.Compiled);

#if !NET48
        /// <summary>The note with pictures and recordings where its media tokens were.</summary>
        private static NoteNode PlaceMedia(NoteNode node, Dictionary<string, string> media, List<Attachment> attachments) =>
            node.Children.Count == 0 ? node : node.WithChildren([.. node.Children.SelectMany(child =>
                child.Kind == NodeKind.Run && TokenRx.IsMatch(child.Text) ? Pieces(child, media, attachments) : [PlaceMedia(child, media, attachments)])]);

        private static IEnumerable<NoteNode> Pieces(NoteNode run, Dictionary<string, string> media, List<Attachment> attachments)
        {
            int last = 0;
            foreach (Match m in TokenRx.Matches(run.Text))
            {
                if (m.Index > last) yield return run.WithText(run.Text.Substring(last, m.Index - last));
                if (media.TryGetValue(m.Value, out var path))
                    // A file named like a picture that does not decode keeps its name in the text.
                    yield return Embed(path, attachments) is { } picture ? NoteNode.Create(NodeKind.InlineUIContainer, picture) : run.WithText("[" + Path.GetFileName(path) + "]");
                last = m.Index + m.Length;
            }
            if (last < run.Text.Length) yield return run.WithText(run.Text.Substring(last));
        }

        private static NoteNode? Embed(string path, List<Attachment> attachments)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (RecordingExts.Contains(Path.GetExtension(path)))
            {
                var recording = new Attachment(AttachmentKind.Recording, bytes, AudioCodec.DurationMs(bytes));
                if (!attachments.Any(a => a.Hash == recording.Hash)) attachments.Add(recording);
                return PictureFile.Recording(recording.Hash);
            }
            try { return PictureFile.ToNode(bytes, Path.GetExtension(path)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        }
#else
        /// <summary>Replaces media tokens in the converted document with pictures and recording
        /// markers (the chip comes back from the marker when the note opens).</summary>
        private static void PlaceMedia(BlockCollection blocks, Dictionary<string, string> media, List<Attachment> attachments)
        {
            foreach (var block in blocks.ToList())
            {
                switch (block)
                {
                    case Paragraph p: PlaceMedia(p.Inlines, media, attachments); break;
                    case Section s: PlaceMedia(s.Blocks, media, attachments); break;
                    case List l: foreach (var item in l.ListItems) PlaceMedia(item.Blocks, media, attachments); break;
                    case Table t:
                        foreach (var group in t.RowGroups)
                            foreach (var row in group.Rows)
                                foreach (var cell in row.Cells) PlaceMedia(cell.Blocks, media, attachments);
                        break;
                }
            }
        }

        private static void PlaceMedia(InlineCollection inlines, Dictionary<string, string> media, List<Attachment> attachments)
        {
            foreach (var inline in inlines.ToList())
            {
                if (inline is Span span) { PlaceMedia(span.Inlines, media, attachments); continue; }
                if (inline is not Run run || run.Text.IndexOf('') < 0) continue;
                string text = run.Text;
                Inline after = run;
                int last = 0;
                var pieces = new List<Inline>();
                foreach (Match m in TokenRx.Matches(text))
                {
                    if (m.Index > last) pieces.Add(new Run(text.Substring(last, m.Index - last)));
                    if (media.TryGetValue(m.Value, out var path))
                        // A file named like a picture that does not decode keeps its name in the text.
                        pieces.Add(Embed(path, attachments) is Image image
                            ? new InlineUIContainer(image)
                            : new Run("[" + Path.GetFileName(path) + "]"));
                    last = m.Index + m.Length;
                }
                if (last < text.Length) pieces.Add(new Run(text.Substring(last)));
                foreach (var piece in pieces)
                {
                    inlines.InsertAfter(after, piece);
                    after = piece;
                }
                inlines.Remove(run);
            }
        }

        private static Image? Embed(string path, List<Attachment> attachments)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (RecordingExts.Contains(Path.GetExtension(path)))
            {
                var recording = new Attachment(AttachmentKind.Recording, bytes, AudioCodec.DurationMs(bytes));
                if (!attachments.Any(a => a.Hash == recording.Hash)) attachments.Add(recording);
                var marker = new Image
                {
                    Source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4),
                    Stretch = Stretch.None,
                };
                Sketch.MarkImage(marker, Attachments.Marker(AttachmentKind.Recording, recording.Hash));
                return marker;
            }
            try
            {
                // Decoded, frozen, re-encoded as PNG: the shape the XamlPackage writer keeps, as
                // ImportImage does for a dropped picture.
                var raw = new BitmapImage();
                raw.BeginInit();
                raw.CacheOption = BitmapCacheOption.OnLoad;
                raw.StreamSource = new MemoryStream(bytes);
                raw.EndInit();
                raw.Freeze();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(raw));
                using var png = new MemoryStream();
                encoder.Save(png);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = new MemoryStream(png.ToArray());
                bitmap.EndInit();
                bitmap.Freeze();
                return new Image { Source = bitmap, MaxWidth = 640, Stretch = Stretch.Uniform };
            }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
            {
                return null;   // not a picture after all
            }
        }
#endif
    }
}
