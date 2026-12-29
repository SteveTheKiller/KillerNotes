using System.Runtime.Serialization.Json;
using System.Text;
using KillerNotes.Cli;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>What the open app answers to the command line.</summary>
    public sealed class CommandAnswerTests
    {
        [Fact]
        public Task TagDefinitionsSayHowManyNotesHaveTheTag() => RealWindow.Run(real =>
        {
            NoteStore.AddTag("counted", "#FF0000");
            NoteStore.AddTag("unused", "");
            foreach (string title in new[] { "one", "two" }) NoteStore.SetNoteTags(NoteStore.Create(title), "counted");

            string json = ((MainWindow)real.Window).ExecuteMcpCommand(["tag-definitions"]);
            using var written = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var tags = (List<NamedItem>)new DataContractJsonSerializer(typeof(List<NamedItem>)).ReadObject(written)!;

            var counted = tags.Single(t => t.Name == "counted");
            Assert.Equal((2, "#FF0000"), (counted.Count, counted.Color));
            Assert.Equal(0, tags.Single(t => t.Name == "unused").Count);
            return Task.CompletedTask;
        });

        private static string Ask(RealWindow real, params string[] command) => ((MainWindow)real.Window).ExecuteMcpCommand(command);
        private static string[] Names(System.Text.Json.JsonElement answer) => [.. answer.EnumerateObject().Select(p => p.Name).Order()];
        private static System.Text.Json.JsonElement Json(string answer) => System.Text.Json.JsonDocument.Parse(answer).RootElement;

        [Fact]
        public Task AnAnswerNamesOnlyWhatTheCommandGaveBack() => RealWindow.Run(real =>
        {
            long id = Json(Ask(real, "create", "--title", "Answer", "--content", "first")).GetProperty("id").GetInt64();
            string note = id.ToString();
            Ask(real, "update", "--id", note, "--content", "second");
            long version = Json(Ask(real, "history", note))[0].GetProperty("id").GetInt64();

            Assert.Equal(["id"], Names(Json(Ask(real, "pin", "--id", note))));
            Assert.Equal(["content", "format", "id", "title"], Names(Json(Ask(real, "version-get", "--id", note, "--version-id", version.ToString()))));
            Assert.Equal(["id"], Names(Json(Ask(real, "version-restore", "--id", note, "--version-id", version.ToString()))));
            Assert.Equal(["format", "id"], Names(Json(Ask(real, "convert", "--id", note, "--format", "rich"))));
            Assert.Equal(["id"], Names(Json(Ask(real, "trash", "--id", note))));
        });

        [Fact]
        public Task TheTrashListSaysWhenAndWhereANoteWas() => RealWindow.Run(real =>
        {
            string note = Json(Ask(real, "create", "--title", "Thrown away", "--content", "text", "--group", "Bench / Parts", "--tags", "old")).GetProperty("id").GetInt64().ToString();
            var listed = Json(Ask(real, "get", note));
            Ask(real, "trash", "--id", note);

            var trashed = Json(Ask(real, "trash-list")).EnumerateArray().Single(n => n.GetProperty("id").GetInt64().ToString() == note);
            foreach (string name in new[] { "title", "group", "tags", "created" }) Assert.Equal(listed.GetProperty(name).GetString(), trashed.GetProperty(name).GetString());
            Assert.NotEqual("", trashed.GetProperty("modified").GetString());
            Assert.False(trashed.TryGetProperty("snippet", out _));
        });

        [Fact]
        public Task ANestedGroupIsWrittenWithSlashesAndUnderstoodThatWay() => RealWindow.Run(real =>
        {
            const string path = "Shop / Tools";
            Ask(real, "create-group", "--name", "Shop");
            Assert.Equal(path, Json(Ask(real, "create-group", "--name", "Tools", "--parent", "Shop", "--color", "#FF0000")).GetProperty("name").GetString());
            string note = Json(Ask(real, "create", "--title", "Drill", "--content", "text", "--group", path)).GetProperty("id").GetInt64().ToString();

            var group = Json(Ask(real, "groups")).EnumerateArray().Single(g => g.GetProperty("name").GetString() == path);
            Assert.Equal(("#FF0000", 1), (group.GetProperty("color").GetString(), group.GetProperty("count").GetInt32()));
            Assert.Equal("Shop", NoteStore.ListGroupTree().Single(g => g.Path == "Shop" + NoteStore.GroupSep + "Tools").Parent);
            Assert.Equal(path, Json(Ask(real, "get", note)).GetProperty("group").GetString());
            Assert.Equal(path, Json(Ask(real, "list", "--group", "shop / tools"))[0].GetProperty("group").GetString());

            Ask(real, "set-group-color", "--name", path, "--color", "#00FF00");
            Assert.Equal("#00FF00", NoteStore.ListGroupTree().Single(g => g.Path == "Shop" + NoteStore.GroupSep + "Tools").Color);
            Ask(real, "update", "--id", note, "--group", "Shop / Garage / Bikes");
            Assert.Equal("Shop" + NoteStore.GroupSep + "Garage", NoteStore.ListGroupTree().Single(g => g.Path.EndsWith("Bikes")).Parent);
            Assert.Equal(path, Json(Ask(real, "daily-group", "--name", path)).GetProperty("content").GetString());
            Ask(real, "daily-group", "--name", "");
            Assert.Equal("Shop / Gear", Json(Ask(real, "rename-group", "--name", path, "--new-name", "Gear")).GetProperty("content").GetString());
            Ask(real, "delete-group", "--name", "Shop / Gear", "--confirm");
            Assert.DoesNotContain(NoteStore.ListGroupTree(), g => g.Path.EndsWith("Gear") || g.Path.StartsWith("Shop /", StringComparison.Ordinal));
            Assert.DoesNotContain("\\u001F", Ask(real, "groups"), StringComparison.OrdinalIgnoreCase);
        });

        [Fact]
        public Task AGroupThatReadsLikeTwoOthersIsNotGuessed() => RealWindow.Run(real =>
        {
            NoteStore.AddGroup("In / Out");
            NoteStore.AddGroup("In");
            NoteStore.AddGroup("In" + NoteStore.GroupSep + "Out", "In");
            Assert.Throws<ArgumentException>(() => Ask(real, "delete-group", "--name", "In / Out", "--confirm"));
            int notes = NoteStore.List().Count;
            Assert.Throws<ArgumentException>(() => Ask(real, "create", "--title", "Nowhere", "--content", "text", "--group", "In / Out"));
            Assert.Equal(notes, NoteStore.List().Count);
            Assert.Equal(3, NoteStore.ListGroupTree().Count(g => g.Path.StartsWith("In", StringComparison.Ordinal)));
        });

        [Fact]
        public Task ARefusedConversionSaysInWordsWhatWouldBeLost() => RealWindow.Run(real =>
        {
            const string refused = "Conversion loses formatting. Review these features and pass --allow-loss: ";
            const string tables = "Tables become plain lines of text", images = "Images and sketches are dropped", colors = "Text and highlight colors are dropped";
            static NoteNode Words(string text) => NoteNode.Paragraph(NoteNode.Run(text));
            NoteNode Table() => NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, NoteNode.Create(NodeKind.TableRow, NoteNode.Create(NodeKind.TableCell, Words("cell")))));
            NoteNode Picture() => NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture([1, 2, 3], "png"))));
            NoteNode Colored() => NoteNode.Paragraph(NoteNode.Run("red").With("Foreground", "#FFFF0000"));
            string Refusal(params NoteNode[] blocks)
            {
                long id = NoteStore.Create("Lossy");
                NoteStore.Save(id, "Lossy", NotePackage.Write(NoteNode.Create(NodeKind.Section, blocks)), "text");
                string message = Assert.Throws<InvalidOperationException>(() => Ask(real, "convert", "--id", id.ToString(), "--format", "markdown")).Message;
                Assert.Equal(Models.Note.FormatRich, NoteStore.GetFormat(id));
                return message;
            }

            Assert.Equal(refused + tables, Refusal(Table()));
            Assert.Equal(refused + images, Refusal(Picture()));
            Assert.Equal(refused + colors, Refusal(Colored()));
            Assert.Equal(refused + tables + "; " + images + "; " + colors, Refusal(Table(), Picture(), Colored()));
            try
            {
                LocaleManager.Apply(Locale.De);
                Assert.Equal(refused + "Tabellen werden zu einfachen Textzeilen", Refusal(Table()));
            }
            finally { LocaleManager.Apply(Locale.EnUS); }
        });

        [Fact]
        public Task ATriedFolderImportDoesNotNameAButton() => RealWindow.Run(real =>
        {
            string folder = Directory.CreateTempSubdirectory("kn-import").FullName;
            try
            {
                File.WriteAllText(Path.Combine(folder, "one.md"), "# One");
                var answer = Json(Ask(real, "import-folder", "--path", folder, "--dry-run"));
                Assert.Equal(["content", "count"], Names(answer));
                Assert.Equal(1, answer.GetProperty("count").GetInt32());
                string text = answer.GetProperty("content").GetString()!;
                Assert.StartsWith("1 notes from ", text);
                Assert.DoesNotContain("press", text);
            }
            finally { Directory.Delete(folder, true); }
        });
    }
}
