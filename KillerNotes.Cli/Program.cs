using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Runtime.InteropServices;
using System.IO.Pipes;
using System.Diagnostics;
using System.Text;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;

#pragma warning disable IDE0130
namespace KillerNotes.Cli
{
    [DataContract]
    public sealed class McpRequest
    {
        [DataMember(Name = "arguments")] public string[] Arguments { get; set; } = [];
    }

    [DataContract]
    public sealed class McpResponse
    {
        [DataMember(Name = "success")] public bool Success { get; set; }
        [DataMember(Name = "json")] public string Json { get; set; } = "";
        [DataMember(Name = "error")] public string Error { get; set; } = "";
    }

    [DataContract]
    public sealed class NoteSummary
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; } = "";
        [DataMember(Name = "group")] public string Group { get; set; } = "";
        [DataMember(Name = "tags")] public string Tags { get; set; } = "";
        [DataMember(Name = "snippet", EmitDefaultValue = false)] public string? Snippet { get; set; } = "";
        [DataMember(Name = "created")] public string Created { get; set; } = "";
        [DataMember(Name = "modified")] public string Modified { get; set; } = "";
        [DataMember(Name = "format")] public string Format { get; set; } = "rich";
        [DataMember(Name = "pinned")] public bool Pinned { get; set; }
    }

    [DataContract]
    public sealed class NoteContent
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; } = "";
        [DataMember(Name = "group")] public string Group { get; set; } = "";
        [DataMember(Name = "tags")] public string Tags { get; set; } = "";
        [DataMember(Name = "created")] public string Created { get; set; } = "";
        [DataMember(Name = "modified")] public string Modified { get; set; } = "";
        [DataMember(Name = "format")] public string Format { get; set; } = "rich";
        [DataMember(Name = "pinned")] public bool Pinned { get; set; }
        [DataMember(Name = "content")] public string Content { get; set; } = "";
        [DataMember(Name = "truncated")] public bool Truncated { get; set; }
    }

    [DataContract]
    public sealed class NamedItem
    {
        [DataMember(Name = "name")] public string Name { get; set; } = "";
        [DataMember(Name = "color")] public string Color { get; set; } = "";
        [DataMember(Name = "count")] public int Count { get; set; }
    }

    [DataContract]
    public sealed class NoteLink
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; } = "";
        [DataMember(Name = "resolved")] public bool Resolved { get; set; }
    }

    [DataContract]
    public sealed class NoteVersion
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "saved")] public string Saved { get; set; } = "";
        [DataMember(Name = "title")] public string Title { get; set; } = "";
        [DataMember(Name = "format")] public string Format { get; set; } = "rich";
        [DataMember(Name = "size")] public long Size { get; set; }
    }

    [DataContract]
    public sealed class VaultStats
    {
        [DataMember(Name = "notes")] public int Notes { get; set; }
        [DataMember(Name = "groups")] public int Groups { get; set; }
        [DataMember(Name = "tags")] public int Tags { get; set; }
        [DataMember(Name = "links")] public int Links { get; set; }
        [DataMember(Name = "historyVersions")] public int HistoryVersions { get; set; }
        [DataMember(Name = "trashedNotes")] public int TrashedNotes { get; set; }
        [DataMember(Name = "pinnedNotes")] public int PinnedNotes { get; set; }
        [DataMember(Name = "markdownNotes")] public int MarkdownNotes { get; set; }
    }

    public static class Program
    {
        private const int DefaultLimit = 20;
        private const int MaximumLimit = 50;
        private const int DefaultContentLimit = 12000;
        private const int MaximumContentLimit = 50000;
        private const string SummarySelect = "SELECT id, title, notebook, tags, substr(plain, 1, 240), created, modified, format, pinned FROM notes";

        public static int Main(string[] args) => Run(args);

        internal static int Run(string[] args, string? pipeName = null)
        {
            args = StripJsonSwitch(args);
            if (args.Length >= 1 && args[0] == "--help") { PrintHelp(); return 0; }
            try
            {
                var values = args.ToList();
                string? explicitDatabase = TakeDatabase(values);
                if (values.Count == 0) return UsageError();
                string command = values[0].ToLowerInvariant();
                if (IsWriteCommand(command)) return ForwardWrite(args, pipeName);
                if (IsReadCommand(command) && explicitDatabase == null) return ForwardWrite(args, pipeName);
                string database = explicitDatabase ?? NoteStore.DbPath;
                values.RemoveAt(0);
                switch (command)
                {
                    case "search":
                        int searchLimit = TakeLimit(values, 1); RequireCount(values, 1);
                        WriteJson(Search(database, values[0], searchLimit)); break;
                    case "list":
                        string? group = TakeStringOption(values, "--group");
                        string? tag = TakeStringOption(values, "--tag");
                        int listLimit = TakeLimit(values); RequireCount(values, 0);
                        WriteJson(List(database, group, tag, listLimit)); break;
                    case "get":
                        int maxChars = TakeIntOption(values, "--max-chars", DefaultContentLimit, 1, MaximumContentLimit, 1);
                        RequireCount(values, 1); WriteJson(Get(database, ParsePositiveId(values[0]), maxChars)); break;
                    case "groups": RequireCount(values, 0); WriteJson(Groups(database)); break;
                    case "tags": RequireCount(values, 0); WriteJson(Tags(database)); break;
                    case "backlinks":
                        int backlinksLimit = TakeLimit(values, 1); RequireCount(values, 1);
                        WriteJson(Backlinks(database, ParsePositiveId(values[0]), backlinksLimit)); break;
                    case "links":
                        int linksLimit = TakeLimit(values, 1); RequireCount(values, 1);
                        WriteJson(Links(database, ParsePositiveId(values[0]), linksLimit)); break;
                    case "history":
                        int historyLimit = TakeLimit(values, 1); RequireCount(values, 1);
                        WriteJson(History(database, ParsePositiveId(values[0]), historyLimit)); break;
                    case "stats": RequireCount(values, 0); WriteJson(Stats(database)); break;
                    default: return UsageError();
                }
                return 0;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 26 || ex.SqliteExtendedErrorCode == 26)
            {
                Console.Error.WriteLine("KillerNotes cannot open an encrypted or unreadable database. Unlock support is not available yet.");
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("KillerNotes command failed: " + ex.Message);
                return 1;
            }
        }

        // The optional trailing --json is read in option position, so a value that is named --json
        // (note content, say) stays with its option.
        internal static string[] StripJsonSwitch(string[] args)
        {
            if (args.Length > 1 && OptionIndex(args, "--json") == args.Length - 1)
                args = args.Take(args.Length - 1).ToArray();
            return args;
        }

        internal static string? TakeDatabase(List<string> values) => TakeStringOption(values, "--database", inOptionPosition: true);

        private static void PrintHelp()
        {
            Console.WriteLine("Output is JSON by default; an optional trailing --json is accepted.");
            Console.WriteLine("KillerNotes CLI commands:");
            Console.WriteLine("Active-vault reads use the open, unlocked app (app-pipe-v1).");
            Console.WriteLine("Usage: killernotes <command> [options]");
            Console.WriteLine("  search <query> [--limit 1..50] [--database absolute.db]");
            Console.WriteLine("  list [--group name] [--tag name] [--limit 1..50] [--database absolute.db]");
            Console.WriteLine("  get <id> [--max-chars 1..50000] [--database absolute.db]");
            Console.WriteLine("  groups|tags|stats [--database absolute.db]");
            Console.WriteLine("  backlinks|links|history <id> [--limit 1..50] [--database absolute.db]");
            Console.WriteLine("  create --title title (--content markdown | --content-file absolute.md) [--group name] [--tags names] [--title-color color]");
            Console.WriteLine("  update --id id [--title title] [--content markdown | --content-file absolute.md] [--group name] [--tags names] [--title-color color]");
            Console.WriteLine("  create-group --name name [--parent path] [--color color]");
            Console.WriteLine("  set-group-color --name path --color color");
            Console.WriteLine("  set-title-color --id id --color color");
            Console.WriteLine("  import-image --path absolute-image [--group name]");
            Console.WriteLine("  export --id id --output new-absolute-path.(txt|md|html|rtf|knote) [--recordings sound|text]");
            Console.WriteLine("  share --id id --output new-absolute-path.knote [--password password]");
            Console.WriteLine("  export-all --output new-absolute-folder");
            Console.WriteLine("  import-folder --path absolute-folder [--dry-run]");
            Console.WriteLine("  detect-markdown [--value on|off]");
            Console.WriteLine("  convert --id id --format markdown|rich [--allow-loss]");
            Console.WriteLine("  templates | create-from-template --template-id id [--title title] [--group name]");
            Console.WriteLine("  today | trash-list | trash|restore|pin|unpin --id id");
            Console.WriteLine("  version-get|version-restore --id id --version-id id");
            Console.WriteLine("  rename-group --name path --new-name leaf | delete-group --name path --confirm");
            Console.WriteLine("  tag-definitions | create-tag --name name [--color color]");
            Console.WriteLine("  rename-tag --name name --new-name name | delete-tag --name name --confirm");
            Console.WriteLine("  set-tag-color --name name --color color");
            Console.WriteLine("  template-group|daily-group [--name path-or-empty]");
            Console.WriteLine("  backup-now --output new-absolute-path.kndb");
            Console.WriteLine("  permanent-delete --id trashed-id --confirm | empty-trash --confirm");
        }

        private static bool IsWriteCommand(string command) => command is "create" or "update" or "create-group" or "set-group-color" or "set-title-color" or "import-image" or "export" or "share" or "export-all" or "import-folder" or "detect-markdown" or "convert" or "templates" or "create-from-template" or "today" or "trash-list" or "trash" or "restore" or "pin" or "unpin" or "version-get" or "version-restore" or "rename-group" or "delete-group" or "tag-definitions" or "create-tag" or "rename-tag" or "delete-tag" or "set-tag-color" or "template-group" or "daily-group" or "backup-now" or "permanent-delete" or "empty-trash";

        /// <summary>How long a write waits for KillerNotes' answer once the request is sent.</summary>
        private static readonly TimeSpan ResponseDeadline = TimeSpan.FromSeconds(30);

        /// <summary>Exporting or importing a whole notepad runs as long as the notepad is big, so a
        /// timeout there would report an unknown outcome for a job that is simply still going.</summary>
        private static readonly TimeSpan WholeNotepadDeadline = TimeSpan.FromMinutes(10);

        internal static TimeSpan DeadlineFor(string[] args) =>
            args.Length > 0 && args[0] is "export-all" or "import-folder" ? WholeNotepadDeadline : ResponseDeadline;

        /// <summary>Exit code when the answer did not arrive in time: the outcome is unknown,
        /// which a script must not treat like an ordinary failure and blindly retry.</summary>
        internal const int UnknownOutcomeExitCode = 3;

        /// <summary>The largest frame, in bytes, either end of the bridge sends or accepts.</summary>
        internal const int MaxFrameBytes = 2_000_000;

        /// <summary>The most characters of content a note command accepts.</summary>
        internal const int MaxContentCharacters = 500_000;

        internal enum ResponseOutcome { Complete, TimedOut, Invalid }

        /// <summary>Reads one length-prefixed answer within the deadline. An oversized length is
        /// refused before anything is allocated for it; a stream that ends early is invalid.</summary>
        internal static (byte[]? Body, ResponseOutcome Outcome) ReadResponseFrame(Stream stream, TimeSpan deadline)
        {
            var due = DateTime.UtcNow + deadline;
            var prefix = ReadExactly(stream, 4, due, out var outcome);
            if (prefix == null) return (null, outcome);
            int length = BitConverter.ToInt32(prefix, 0);
            if (length < 1 || length > MaxFrameBytes) return (null, ResponseOutcome.Invalid);
            var body = ReadExactly(stream, length, due, out outcome);
            return (body, body == null ? outcome : ResponseOutcome.Complete);
        }

        private static byte[]? ReadExactly(Stream stream, int count, DateTime due, out ResponseOutcome outcome)
        {
            var buffer = new byte[count];
            int have = 0;
            while (have < count)
            {
                var remaining = due - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) { outcome = ResponseOutcome.TimedOut; return null; }
                var read = stream.ReadAsync(buffer, have, count - have);
                try
                {
                    if (!read.Wait(remaining)) { outcome = ResponseOutcome.TimedOut; return null; }
                }
                catch (AggregateException) { outcome = ResponseOutcome.Invalid; return null; }
                if (read.Result == 0) { outcome = ResponseOutcome.Invalid; return null; }   // cut off
                have += read.Result;
            }
            outcome = ResponseOutcome.Complete;
            return buffer;
        }

        /// <summary>The commands the app's own exe also answers to.</summary>
        internal static readonly string[] Commands =
            ["search", "list", "get", "groups", "tags", "backlinks", "links", "history", "stats",
             "create", "update", "create-group", "set-group-color", "set-title-color", "import-image",
             "export", "share", "export-all", "import-folder", "detect-markdown", "convert", "templates", "create-from-template",
             "today", "trash-list", "trash", "restore", "pin", "unpin", "version-get", "version-restore",
             "rename-group", "delete-group", "tag-definitions", "create-tag", "rename-tag", "delete-tag",
             "set-tag-color", "template-group", "daily-group", "backup-now", "permanent-delete", "empty-trash"];

        /// <summary>The name of the pipe the running app answers these commands on.</summary>
        internal static string BridgeName =>
#if NET48
            $"KillerNotes-MCP-{Process.GetCurrentProcess().SessionId}";
#else
            // A terminal and the desktop are two sessions on Linux, so the settings folder names it instead.
            "KillerNotes-MCP-" + App.FolderId;
#endif

        private static int ForwardWrite(string[] args, string? pipeName)
        {
            try
            {
                string name = pipeName ?? BridgeName;
#if NET48
                if (!WaitNamedPipe(@"\\.\pipe\" + name, 1) && Marshal.GetLastWin32Error() == 2)
                    throw new TimeoutException("KillerNotes is not running");
                args = InlineContentFile(args);
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                pipe.Connect(3000);
                bool mine = ServerRunsAsCurrentUser(pipe);
#else
                args = InlineContentFile(args);
                // .NET refuses the connection itself when another account holds the other end.
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                bool mine = true;
                try { pipe.Connect(3000); }
                catch (UnauthorizedAccessException) { mine = false; }
#endif
                if (!mine)
                {
                    Console.Error.WriteLine("The KillerNotes bridge is not running as you. Nothing was sent.");
                    return 1;
                }
                byte[] request = Serialize(new McpRequest { Arguments = args });
                // Escaping can grow the text past what the app reads, so a request the app would drop is refused here.
                if (request.Length > MaxFrameBytes) throw new ArgumentException("--content-file is larger than a note can hold");
                var writer = new BinaryWriter(pipe, Encoding.UTF8, true);
                writer.Write(request.Length); writer.Write(request); writer.Flush();
                return ReadAnswer(pipe, DeadlineFor(args));
            }
            catch (TimeoutException) { Console.Error.WriteLine("Open and unlock KillerNotes before using active-vault commands"); return 1; }
            catch (IOException ex) { Console.Error.WriteLine("KillerNotes bridge failed: " + ex.Message); return 1; }
        }

#if NET48
        /// <summary>True when the process runs as the signed-in user.</summary>
        /// Fails closed: a process that cannot be opened or read is not trusted.
        internal static bool ProcessRunsAsCurrentUser(uint pid)
        {
            if (pid == 0) return false;
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                if (!OpenProcessToken(process, TokenQuery, out IntPtr token)) return false;
                try
                {
                    using var server = new System.Security.Principal.WindowsIdentity(token);
                    using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
                    return server.User != null && server.User == me.User;
                }
                finally { CloseHandle(token); }
            }
            catch (Exception) { return false; }
            finally { CloseHandle(process); }
        }

        /// <summary>True when the server end of a connected pipe runs as the signed-in user, so the CLI
        /// never hands note content to a process another account started under KillerNotes' pipe name.</summary>
        internal static bool ServerRunsAsCurrentUser(PipeStream pipe) =>
            GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint pid) && ProcessRunsAsCurrentUser(pid);

        private const uint ProcessQueryLimitedInformation = 0x1000, TokenQuery = 0x0008;

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", CharSet = CharSet.Unicode, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WaitNamedPipe(string name, uint timeout);
#endif

        /// <summary>Reads KillerNotes' answer once the request has been written.</summary>
        internal static int ReadAnswer(Stream pipe, TimeSpan deadline)
        {
            var (body, outcome) = ReadResponseFrame(pipe, deadline);
            if (outcome == ResponseOutcome.TimedOut)
            {
                // The request was delivered, so the change may already have been made.
                Console.Error.WriteLine("KillerNotes did not answer within " + (int)deadline.TotalSeconds +
                    " seconds. The command may or may not have run; check the note before trying again.");
                return UnknownOutcomeExitCode;
            }
            // An answer that is cut off or unreadable also leaves the outcome unknown: the request was already sent.
            McpResponse? response = null;
            if (body != null)
            {
                try { response = Deserialize<McpResponse>(body); }
                catch (Exception ex) when (ex is SerializationException || ex is System.Xml.XmlException ||
                                           ex is InvalidDataException || ex is ArgumentException) { }
            }
            if (response == null)
            {
                Console.Error.WriteLine("KillerNotes returned an invalid response");
                return UnknownOutcomeExitCode;
            }
            if (!response.Success) { Console.Error.WriteLine(response.Error); return 1; }
            Console.WriteLine(response.Json); return 0;
        }

        // A command line holds about 32,000 characters, so longer Markdown can come from a file.
        // The file is read here and sent to KillerNotes as ordinary --content.
        internal static string[] InlineContentFile(string[] args)
        {
            int index = OptionIndex(args, "--content-file");
            if (index < 0) return args;
            if (index + 1 >= args.Length) throw new ArgumentException("--content-file needs a path");
            if (OptionIndex(args, "--content") >= 0) throw new ArgumentException("Use --content or --content-file, not both");
            string path = args[index + 1];
            if (!Path.IsPathRooted(path) || !File.Exists(path)) throw new ArgumentException("--content-file must name an existing file by its absolute path");
            if (new FileInfo(path).Length > MaxFrameBytes) throw new ArgumentException("--content-file is larger than a note can hold");
            string content = File.ReadAllText(path, Encoding.UTF8);
            if (content.Length > MaxContentCharacters) throw new ArgumentException("--content-file is larger than a note can hold");
            string[] inlined = [.. args];
            inlined[index] = "--content";
            inlined[index + 1] = content;
            return inlined;
        }

        // Where an option name sits after the command. Every write option but a flag takes a value,
        // so the token after a name is its value and is never read as a name, even when it starts
        // with --. The flags are the same three McpCommands knows.
        private static int OptionIndex(string[] args, string name)
        {
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == name) return i;
                if (args[i].StartsWith("--", StringComparison.Ordinal) && args[i] is not ("--allow-loss" or "--confirm" or "--dry-run")) i++;
            }
            return -1;
        }

        private static int UsageError()
        {
            Console.Error.WriteLine("Run killernotes --help for supported commands.");
            return 2;
        }

        internal static bool IsReadCommand(string command) => command is "search" or "list" or "get" or "groups" or "tags" or "backlinks" or "links" or "history" or "stats";

        internal static string ReadActive(string[] args, SqliteConnection connection)
        {
            var values = args.Skip(1).ToList();
            switch (args[0].ToLowerInvariant())
            {
                case "search":
                    int searchLimit = TakeLimit(values, 1); RequireCount(values, 1);
                    return SerializeJson(Search("", values[0], searchLimit, connection));
                case "list":
                    string? group = TakeStringOption(values, "--group"), tag = TakeStringOption(values, "--tag");
                    int listLimit = TakeLimit(values); RequireCount(values, 0);
                    return SerializeJson(List("", group, tag, listLimit, connection));
                case "get":
                    int max = TakeIntOption(values, "--max-chars", DefaultContentLimit, 1, MaximumContentLimit, 1);
                    RequireCount(values, 1); return SerializeJson(Get("", ParsePositiveId(values[0]), max, connection));
                case "groups": RequireCount(values, 0); return SerializeJson(Groups("", connection));
                case "tags": RequireCount(values, 0); return SerializeJson(Tags("", connection));
                case "backlinks":
                    int backLimit = TakeLimit(values, 1); RequireCount(values, 1);
                    return SerializeJson(Backlinks("", ParsePositiveId(values[0]), backLimit, connection));
                case "links":
                    int linkLimit = TakeLimit(values, 1); RequireCount(values, 1);
                    return SerializeJson(Links("", ParsePositiveId(values[0]), linkLimit, connection));
                case "history":
                    int historyLimit = TakeLimit(values, 1); RequireCount(values, 1);
                    return SerializeJson(History("", ParsePositiveId(values[0]), historyLimit, connection));
                case "stats": RequireCount(values, 0); return SerializeJson(Stats("", connection));
                default: throw new ArgumentException("Unknown read command");
            }
        }

        public static List<NoteSummary> Search(string database, string query, int limit, SqliteConnection? liveConnection = null)
        {
            if (string.IsNullOrWhiteSpace(query) || query.Length > 200) throw new ArgumentException("Invalid search query");
            var parsed = KillerNotes.Services.SearchQuery.Parse(query);
            if (parsed.IsEmpty) throw new ArgumentException("Invalid search query");
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!;
            // The app's matching rule and filters (Services/SearchQuery.cs), not LIKE, whose
            // case-insensitivity covers ASCII only: the CLI finds what the sidebar finds.
            connection.CreateFunction("kn_fold", (string? text) => KillerNotes.Services.TextFold.Fold(text), isDeterministic: true);
            bool noteFold;
            using (var probe = connection.CreateCommand())
            {
                probe.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'note_fold'";
                noteFold = (long)probe.ExecuteScalar()! > 0;
            }
            using var command = connection.CreateCommand();
            command.CommandText = SummarySelect + " WHERE " + parsed.BuildWhere(command, noteFold) + " ORDER BY modified DESC, id DESC LIMIT $limit";
            command.Parameters.AddWithValue("$limit", ValidateLimit(limit));
            return ReadSummaries(command);
        }

        public static List<NoteSummary> List(string database, string? group, string? tag, int limit, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!;
            using var command = connection.CreateCommand();
            var clauses = new List<string> { "deleted = ''" };
            if (!string.IsNullOrWhiteSpace(group)) { clauses.Add("notebook = $group COLLATE NOCASE"); command.Parameters.AddWithValue("$group", GroupPath(group!.Trim(), GroupPaths(connection))); }
            if (!string.IsNullOrWhiteSpace(tag))
            {
                clauses.Add("(',' || replace(tags, ', ', ',') || ',') LIKE $tag ESCAPE '\\' COLLATE NOCASE");
                command.Parameters.AddWithValue("$tag", "%," + EscapeLike(tag!.Trim()) + ",%");
            }
            command.CommandText = SummarySelect + " WHERE " + string.Join(" AND ", clauses) + " ORDER BY pinned DESC, modified DESC, id DESC LIMIT $limit";
            command.Parameters.AddWithValue("$limit", ValidateLimit(limit));
            return ReadSummaries(command);
        }

        /// <summary>These notes in this order, the trashed ones too, without what they say.</summary>
        internal static List<NoteSummary> Summaries(SqliteConnection connection, IReadOnlyList<long> ids)
        {
            if (ids.Count == 0) return [];
            using var command = connection.CreateCommand();
            command.CommandText = SummarySelect + " WHERE id IN (" + string.Join(",", ids) + ")";
            var found = ReadSummaries(command).ToDictionary(n => n.Id);
            foreach (var note in found.Values) note.Snippet = null;
            return ids.Where(found.ContainsKey).Select(id => found[id]).ToList();
        }

        /// <summary>A nested group's path the way the app shows it, "Work / Home".</summary>
        internal static string ShowGroup(string path) => path.Replace(NoteStore.GroupSep, " / ");

        /// <summary>The path in the database for a group a command names, "Work / Home" or as it is stored. A group that
        /// isn't there yet goes under the ones of its path that are.</summary>
        internal static string GroupPath(string text, List<string> known)
        {
            if (text.Contains(NoteStore.GroupSep)) return text;
            var same = known.Where(p => string.Equals(ShowGroup(p), text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (same.Count > 1) throw new ArgumentException("More than one group reads \"" + text + "\". Rename one of them in KillerNotes first");
            if (same.Count == 1) return same[0];
            string path = "";
            foreach (string leaf in text.Split([" / "], StringSplitOptions.None).Select(p => p.Trim()).Where(p => p.Length > 0))
            {
                string next = NoteStore.GroupPath(path, leaf);
                path = known.FirstOrDefault(p => string.Equals(p, next, StringComparison.OrdinalIgnoreCase)) ?? next;
            }
            return path;
        }

        private static List<string> GroupPaths(SqliteConnection connection)
        {
            using var command = connection.CreateCommand(); command.CommandText = "SELECT name FROM groups";
            var paths = new List<string>(); using var rows = command.ExecuteReader();
            while (rows.Read()) paths.Add(rows.GetString(0));
            return paths;
        }

        public static NoteContent Get(string database, long id, int maximumCharacters, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!;
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT id, title, notebook, tags, created, modified, format, pinned, plain FROM notes WHERE id = $id AND deleted = ''";
            command.Parameters.AddWithValue("$id", id);
            using var row = command.ExecuteReader();
            if (!row.Read()) throw new InvalidOperationException("The note was not found");
            string content = row.IsDBNull(8) ? "" : row.GetString(8);
            int cap = ValidateContentLimit(maximumCharacters);
            return new NoteContent
            {
                Id = row.GetInt64(0), Title = row.GetString(1), Group = ShowGroup(row.GetString(2)), Tags = row.GetString(3),
                Created = row.GetString(4), Modified = row.GetString(5), Format = FormatName(row.GetInt64(6)),
                Pinned = row.GetInt64(7) != 0, Content = content.Length <= cap ? content : content[..CutBefore(content, cap)], Truncated = content.Length > cap,
            };
        }

        // A cut that lands between the two halves of a surrogate pair steps back, so the text never ends on half a character.
        private static int CutBefore(string text, int cap) => char.IsHighSurrogate(text[cap - 1]) ? cap - 1 : cap;

        public static List<NamedItem> Groups(string database, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!; using var command = connection.CreateCommand();
            command.CommandText = "SELECT g.name, g.color, count(n.id) FROM groups g LEFT JOIN notes n ON n.notebook = g.name COLLATE NOCASE AND n.deleted = '' GROUP BY g.name, g.color ORDER BY g.sort_order, g.name COLLATE NOCASE";
            var groups = ReadNamedItems(command);
            foreach (var item in groups) item.Name = ShowGroup(item.Name);
            return groups;
        }

        public static List<NamedItem> Tags(string database, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!; using var command = connection.CreateCommand();
            command.CommandText = "SELECT t.name, t.color, count(n.id) FROM tags t LEFT JOIN notes n ON n.deleted = '' AND (',' || replace(n.tags, ', ', ',') || ',') LIKE '%,' || replace(replace(replace(t.name, '\\', '\\\\'), '%', '\\%'), '_', '\\_') || ',%' ESCAPE '\\' COLLATE NOCASE GROUP BY t.name, t.color ORDER BY t.name COLLATE NOCASE";
            return ReadNamedItems(command);
        }

        public static List<NoteLink> Backlinks(string database, long id, int limit, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!; using var command = connection.CreateCommand();
            command.CommandText = "SELECT n.id, n.title FROM notes target JOIN note_links l ON l.target = target.title COLLATE KNFOLD JOIN notes n ON n.id = l.src AND n.deleted = '' WHERE target.id = $id AND target.deleted = '' ORDER BY n.modified DESC LIMIT $limit";
            command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$limit", ValidateLimit(limit));
            return ReadLinks(command, true);
        }

        public static List<NoteLink> Links(string database, long id, int limit, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!; using var command = connection.CreateCommand();
            command.CommandText = "SELECT COALESCE(dst.id, -1), l.target FROM note_links l JOIN notes src ON src.id = l.src AND src.deleted = '' LEFT JOIN notes dst ON dst.title = l.target COLLATE KNFOLD AND dst.deleted = '' WHERE l.src = $id ORDER BY l.target COLLATE NOCASE LIMIT $limit";
            command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$limit", ValidateLimit(limit));
            return ReadLinks(command, null);
        }

        public static List<NoteVersion> History(string database, long id, int limit, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!; using var command = connection.CreateCommand();
            command.CommandText = "SELECT h.id, h.saved, h.title, h.format, length(h.content) FROM note_history h JOIN notes n ON n.id = h.note_id AND n.deleted = '' WHERE h.note_id = $id ORDER BY h.saved DESC, h.id DESC LIMIT $limit";
            command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$limit", ValidateLimit(limit));
            var result = new List<NoteVersion>(); using var rows = command.ExecuteReader();
            while (rows.Read()) result.Add(new NoteVersion { Id = rows.GetInt64(0), Saved = rows.GetString(1), Title = rows.GetString(2), Format = FormatName(rows.GetInt64(3)), Size = rows.IsDBNull(4) ? 0 : rows.GetInt64(4) });
            return result;
        }

        public static VaultStats Stats(string database, SqliteConnection? liveConnection = null)
        {
            using var ownedConnection = liveConnection == null ? OpenReadOnly(database) : null;
            var connection = liveConnection ?? ownedConnection!;
            return new VaultStats
            {
                Notes = Scalar(connection, "SELECT count(*) FROM notes WHERE deleted = ''"), Groups = Scalar(connection, "SELECT count(*) FROM groups"),
                Tags = Scalar(connection, "SELECT count(*) FROM tags"), Links = Scalar(connection, "SELECT count(*) FROM note_links l JOIN notes n ON n.id = l.src AND n.deleted = ''"),
                HistoryVersions = Scalar(connection, "SELECT count(*) FROM note_history h JOIN notes n ON n.id = h.note_id AND n.deleted = ''"),
                TrashedNotes = Scalar(connection, "SELECT count(*) FROM notes WHERE deleted <> ''"), PinnedNotes = Scalar(connection, "SELECT count(*) FROM notes WHERE deleted = '' AND pinned <> 0"),
                MarkdownNotes = Scalar(connection, "SELECT count(*) FROM notes WHERE deleted = '' AND format = 1"),
            };
        }

        private static SqliteConnection OpenReadOnly(string database)
        {
            if (!Path.IsPathRooted(database) || !File.Exists(database)) throw new FileNotFoundException("The notes database was not found");
            _ = NoteStore.DefaultDbDir;
            var builder = new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
            var connection = new SqliteConnection(builder.ConnectionString); connection.Open();
            // Link titles match across case in every script, as in the app; SQLite's NOCASE folds ASCII only.
            connection.CreateCollation("KNFOLD", (a, b) => string.CompareOrdinal(KillerNotes.Services.TextFold.Fold(a), KillerNotes.Services.TextFold.Fold(b)));
            using var command = connection.CreateCommand(); command.CommandText = "PRAGMA query_only = ON"; command.ExecuteNonQuery();
            return connection;
        }

        private static List<NoteSummary> ReadSummaries(SqliteCommand command)
        {
            var result = new List<NoteSummary>(); using var rows = command.ExecuteReader();
            while (rows.Read()) result.Add(new NoteSummary
            {
                Id = rows.GetInt64(0), Title = rows.GetString(1), Group = ShowGroup(rows.GetString(2)), Tags = rows.GetString(3), Snippet = rows.IsDBNull(4) ? "" : rows.GetString(4),
                Created = rows.GetString(5), Modified = rows.GetString(6), Format = FormatName(rows.GetInt64(7)), Pinned = rows.GetInt64(8) != 0,
            });
            return result;
        }

        private static List<NamedItem> ReadNamedItems(SqliteCommand command)
        {
            var result = new List<NamedItem>(); using var rows = command.ExecuteReader();
            while (rows.Read()) result.Add(new NamedItem { Name = rows.GetString(0), Color = rows.GetString(1), Count = rows.GetInt32(2) });
            return result;
        }

        private static List<NoteLink> ReadLinks(SqliteCommand command, bool? resolved)
        {
            var result = new List<NoteLink>(); using var rows = command.ExecuteReader();
            while (rows.Read()) { long id = rows.GetInt64(0); result.Add(new NoteLink { Id = id, Title = rows.GetString(1), Resolved = resolved ?? id >= 0 }); }
            return result;
        }

        private static int Scalar(SqliteConnection connection, string sql)
        {
            using var command = connection.CreateCommand(); command.CommandText = sql;
            return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private static void WriteJson<T>(T value)
        {
            Console.WriteLine(SerializeJson(value));
        }

        internal static string SerializeJson<T>(T value)
        {
            var serializer = new DataContractJsonSerializer(typeof(T)); using var stream = new MemoryStream();
            serializer.WriteObject(stream, value); return Encoding.UTF8.GetString(stream.ToArray());
        }

        internal static byte[] Serialize<T>(T value)
        {
            var serializer = new DataContractJsonSerializer(typeof(T)); using var stream = new MemoryStream();
            serializer.WriteObject(stream, value); return stream.ToArray();
        }

        internal static T Deserialize<T>(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            return (T)(new DataContractJsonSerializer(typeof(T)).ReadObject(stream) ?? throw new InvalidDataException("Invalid bridge message"));
        }

        private static int TakeLimit(List<string> values, int positionalCount = 0) => TakeIntOption(values, "--limit", DefaultLimit, 1, MaximumLimit, positionalCount);
        private static int TakeIntOption(List<string> values, string name, int fallback, int minimum, int maximum, int positionalCount = 0)
        {
            int index = values.IndexOf(name); if (index < 0) return fallback;
            if (index < positionalCount || index + 1 >= values.Count || !int.TryParse(values[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) || parsed < minimum || parsed > maximum)
                throw new ArgumentException("Invalid " + name + " value");
            values.RemoveRange(index, 2); return parsed;
        }

        private static string? TakeStringOption(List<string> values, string name, bool inOptionPosition = false)
        {
            int index = inOptionPosition ? OptionIndex(values.ToArray(), name) : values.IndexOf(name); if (index < 0) return null;
            if (index + 1 >= values.Count || string.IsNullOrWhiteSpace(values[index + 1])) throw new ArgumentException("Invalid " + name + " value");
            string value = values[index + 1]; values.RemoveRange(index, 2); return value;
        }

        private static void RequireCount(List<string> values, int count) { if (values.Count != count) throw new ArgumentException("Invalid command arguments"); }
        private static long ParsePositiveId(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : throw new ArgumentException("Invalid note id");
        private static int ValidateLimit(int value) => value is >= 1 and <= MaximumLimit ? value : throw new ArgumentException("Invalid result limit");
        private static int ValidateContentLimit(int value) => value is >= 1 and <= MaximumContentLimit ? value : throw new ArgumentException("Invalid content limit");
        private static string FormatName(long value) => value == 1 ? "markdown" : "rich";
        private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    }
}
#pragma warning restore IDE0130
