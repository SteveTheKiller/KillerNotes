using System.Text;
using Avalonia.Input;
using TopLevel = Avalonia.Controls.TopLevel;
using Avalonia.Input.Platform;
using Xunit;
using static Avalonia.Input.RawInputModifiers;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A copy leaves the app with its formatting, as HTML and RTF beside the plain text, as on Windows.</summary>
    public sealed class CopyOutTests
    {
        [Fact]
        public Task ACopyCarriesItsFormattingToOtherApps() => RealWindow.Run(async real =>
        {
            real.WriteNote("plain ");
            real.Press(Key.B, Control);
            real.Type("bold");
            real.Press(Key.A, Control);
            real.Press(Key.C, Control);
            await Task.Delay(50);
            var clipboard = TopLevel.GetTopLevel(real.Window)!.Clipboard!;
            Assert.Equal("plain bold", await clipboard.TryGetTextAsync());
            byte[]? html = await clipboard.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat("text/html"));
            Assert.NotNull(html);
            Assert.Contains("<b>bold</b>", Encoding.UTF8.GetString(html));
            byte[]? rtf = await clipboard.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat("text/rtf"));
            Assert.NotNull(rtf);
            string doc = Encoding.ASCII.GetString(rtf);
            Assert.StartsWith(@"{\rtf1", doc);
            Assert.Contains(@"\b", doc);
            Assert.Contains("bold", doc);
            Assert.DoesNotContain("\\par\r\n", doc);   // it goes on in the line it is pasted into
        });

        [Fact]
        public Task ACopiedRecordingGoesOutAsWhatItSays() => RealWindow.Run(async real =>
        {
            real.WriteNote("said");
            var recording = new KillerNotes.Services.Attachment(KillerNotes.Services.AttachmentKind.Recording, [1, 2, 3, 4, 5, 6, 7, 8], 12_000) { Transcript = "Bring the drill." };
            typeof(KillerNotes.Shell.MainWindow).GetMethod("Remember", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, [recording]);
            var chip = KillerNotes.Documents.NoteNode.Image(new KillerNotes.Documents.NotePicture([0x89, 0x50, 0x4e, 0x47], "png")).With("ToolTip", "kn-rec:" + recording.Hash);
            real.Editor.Open(KillerNotes.Documents.NoteNode.Create(KillerNotes.Documents.NodeKind.Section,
                KillerNotes.Documents.NoteNode.Paragraph(KillerNotes.Documents.NoteNode.Run("before")),
                KillerNotes.Documents.NoteNode.Create(KillerNotes.Documents.NodeKind.BlockUIContainer, chip),
                KillerNotes.Documents.NoteNode.Paragraph(KillerNotes.Documents.NoteNode.Run("after"))));
            real.Settle();
            real.Editor.Surface.Focus();
            real.Press(Key.A, Control);
            real.Press(Key.C, Control);
            await Task.Delay(50);
            var clipboard = TopLevel.GetTopLevel(real.Window)!.Clipboard!;
            string html = Encoding.UTF8.GetString((await clipboard.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat("text/html")))!);
            Assert.Contains("Recording, 0:12<br/>Bring the drill.", html);
            Assert.DoesNotContain("<img", html);
            Assert.Equal(["before", "Recording, 0:12", "Bring the drill.", "after"], (await clipboard.TryGetTextAsync())!.TrimEnd().Split('\n').Select(line => line.TrimEnd('\r')));
            string rtf = Encoding.ASCII.GetString((await clipboard.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat("text/rtf")))!);
            Assert.Contains("Bring the drill.", rtf);
            Assert.DoesNotContain(@"\pict", rtf);
        });
    }
}
