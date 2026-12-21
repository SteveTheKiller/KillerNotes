using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;
using TopLevel = Avalonia.Controls.TopLevel;
using static Avalonia.Input.RawInputModifiers;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Text copied from an app that offers only RTF beside the plain text keeps its formatting, as on Windows.</summary>
    public sealed class RtfPasteTests
    {
        private static IEnumerable<NoteNode> Runs(NoteNode node) =>
            node.Kind == NodeKind.Run ? [node] : node.Children.SelectMany(Runs);

        [Fact]
        public Task PastedRtfKeepsItsFormatting() => RealWindow.Run(async real =>
        {
            real.WriteNote("");
            var item = new DataTransferItem();
            item.Set(DataFormat.Text, "plain bold");
            item.Set(DataFormat.CreateBytesPlatformFormat("text/rtf"), Encoding.ASCII.GetBytes(@"{\rtf1\ansi plain {\b bold}\par}"));
            var parcel = new DataTransfer();
            parcel.Add(item);
            await TopLevel.GetTopLevel(real.Window)!.Clipboard!.SetDataAsync(parcel);
            real.Press(Key.V, Control);
            await real.Until(() => Runs(real.Editor.Engine.Note).Any(r => r.Text.Contains("bold")), "the pasted text");
            var bold = Runs(real.Editor.Engine.Note).Single(r => r.Text.Contains("bold"));
            Assert.Equal("Bold", bold["FontWeight"]);
            Assert.DoesNotContain(Runs(real.Editor.Engine.Note), r => r.Text.Contains("plain") && r["FontWeight"] == "Bold");
        });
    }
}
