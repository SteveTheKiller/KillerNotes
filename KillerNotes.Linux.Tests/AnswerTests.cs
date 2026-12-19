using System.Text;
using KillerNotes.Cli;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;
using Framework = System.Runtime.Serialization.Json.DataContractJsonSerializer;

namespace KillerNotes.Linux.Tests
{
    /// <summary>What the command line answers and the export manifest, which a native build cannot leave to .NET's own
    /// data contracts. Windows still writes both with those, so each side has to read the other.</summary>
    public sealed class AnswerTests
    {
        private static readonly NoteSummary Summary = new()
        {
            Id = 7, Title = "Größe + \"plan\" </b>", Group = "Work", Tags = "red, blue", Snippet = "a\nb\\c",
            Created = "2026-12-19 06:55:27", Modified = "2026-12-19 07:00:00", Format = "markdown", Pinned = true,
        };

        public static TheoryData<object> Answers() =>
        [
            new McpRequest { Arguments = ["create", "--title", "línea\nnueva"] },
            new McpResponse { Success = true, Json = "{\"id\":1}", Error = "" },
            new List<NoteSummary> { Summary, new() },
            new Cli.NoteContent { Id = 7, Title = "T", Content = "Hello **world** 😀", Truncated = true },
            new List<NamedItem> { new() { Name = "red", Color = "#FF0000", Count = 3 } },
            new List<NoteLink> { new() { Id = -1, Title = "Nowhere" }, new() { Id = 2, Title = "There", Resolved = true } },
            new List<NoteVersion> { new() { Id = 4, Saved = "2026-12-19", Title = "T", Size = 5_000_000_000 } },
            new VaultStats { Notes = 1, HistoryVersions = 2, TrashedNotes = 3, PinnedNotes = 4, MarkdownNotes = 5 },
            new McpActionResult { Id = 1, Title = "T", Output = "/home/someone/a.html", Count = 2 },
            new McpCommandResult { Id = 1, Title = "T" },
            new McpCommandResult { Name = "Work", Color = "" },
            new VaultManifest
            {
                FormatVersion = 1, App = "KillerNotes 2.0.0", Exported = "2026-12-19", Notepad = "notes",
                Notes = [new VaultManifestNote { Id = 7, File = "Work/T.md", Title = "T", Group = ["Work", "Home"], Tags = ["red"], Pinned = true, Assets = ["a.png"], MediaLost = 1, Losses = ["color"] }],
            },
        ];

        private static string ByFramework(object value)
        {
            using var stream = new MemoryStream();
            new Framework(value.GetType()).WriteObject(stream, value);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static byte[] ByApp(object value)
        {
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(value.GetType()).WriteObject(stream, value);
            return stream.ToArray();
        }

        [Theory, MemberData(nameof(Answers), DisableDiscoveryEnumeration = true)]
        public void WindowsReadsWhatLinuxWrites(object value)
        {
            using var written = new MemoryStream(ByApp(value));
            Assert.Equal(ByFramework(value), ByFramework(new Framework(value.GetType()).ReadObject(written)!));
        }

        [Theory, MemberData(nameof(Answers), DisableDiscoveryEnumeration = true)]
        public void LinuxReadsWhatWindowsWrites(object value)
        {
            using var written = new MemoryStream(Encoding.UTF8.GetBytes(ByFramework(value)));
            Assert.Equal(ByFramework(value), ByFramework(new DataContractJsonSerializer(value.GetType()).ReadObject(written)!));
        }

        [Fact]
        public void AnAnswerLeavesOutWhatItDoesNotHave() =>
            Assert.Equal("{\"id\":1,\"title\":\"T\"}", Program.SerializeJson(new McpCommandResult { Id = 1, Title = "T" }));

        [Fact]
        public void TextIsPrintedAsItIs() => Assert.Contains("Größe + \\\"plan\\\" </b>", Program.SerializeJson(Summary));
    }
}
