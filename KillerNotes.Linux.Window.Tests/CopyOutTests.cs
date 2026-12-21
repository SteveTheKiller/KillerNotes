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
        });
    }
}
