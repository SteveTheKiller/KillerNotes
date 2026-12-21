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
    /// <summary>Ctrl+Shift+V pastes the clipboard's text alone, with none of its formatting, as on Windows.</summary>
    public sealed class PlainPasteTests
    {
        private static IEnumerable<NoteNode> Runs(NoteNode node) =>
            node.Kind == NodeKind.Run ? [node] : node.Children.SelectMany(Runs);

        [Fact]
        public Task CtrlShiftVPastesTheTextAlone() => RealWindow.Run(async real =>
        {
            real.WriteNote("");
            var item = new DataTransferItem();
            item.Set(DataFormat.Text, "a heading\nplain bold");
            item.Set(DataFormat.CreateBytesPlatformFormat("text/html"), Encoding.UTF8.GetBytes("<h1>a heading</h1><p>plain <b style=\"color: red\">bold</b></p>"));
            item.Set(DataFormat.CreateBytesPlatformFormat("text/rtf"), Encoding.ASCII.GetBytes(@"{\rtf1\ansi plain {\b bold}\par}"));
            var parcel = new DataTransfer();
            parcel.Add(item);
            await TopLevel.GetTopLevel(real.Window)!.Clipboard!.SetDataAsync(parcel);
            real.Press(Key.V, Control | Shift);
            await real.Until(() => Runs(real.Editor.Engine.Note).Any(r => r.Text.Contains("bold")), "the pasted text");
            Assert.All(Runs(real.Editor.Engine.Note), r => Assert.Null(r["FontWeight"]));
            Assert.All(Runs(real.Editor.Engine.Note), r => Assert.Null(r["Foreground"]));
            Assert.All(Runs(real.Editor.Engine.Note), r => Assert.Null(r["FontSize"]));
            Assert.Contains("a heading", string.Concat(Runs(real.Editor.Engine.Note).Select(r => r.Text)));
        });
    }
}
