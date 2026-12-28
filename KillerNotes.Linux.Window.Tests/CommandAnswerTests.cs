using System.Runtime.Serialization.Json;
using System.Text;
using KillerNotes.Cli;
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
    }
}
