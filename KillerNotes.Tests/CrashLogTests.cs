using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The crash log keeps its history when trimmed and writes one entry per failure.</summary>
    public sealed class CrashLogTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "kn-crashlog-" + Guid.NewGuid().ToString("N"));
        private string LogPath => Path.Combine(_dir, "crash.log");

        public CrashLogTests() => Directory.CreateDirectory(_dir);

        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private int Entries() => Regex.Matches(File.ReadAllText(LogPath), "^=== ", RegexOptions.Multiline).Count;

        [Fact]
        public void APathInTheExceptionIsMaskedButSourceFramesStay()
        {
            var ex = new FileNotFoundException(@"Could not find file 'C:\Users\quillon\Documents\Divorce plans\Lawyer notes.pdf'.");
            App.WriteCrashLog("dispatcher", ex, LogPath);
            string text = File.ReadAllText(LogPath);

            Assert.DoesNotContain("Lawyer", text);
            Assert.DoesNotContain("quillon", text);

            string frame = @"   at KillerNotes.Foo.Bar() in C:\src\KillerNotes\Shell\Foo.cs:line 12";
            Assert.Equal(frame, App.ScrubPaths(frame));
            Assert.Equal("open <path>.xlsx failed", App.ScrubPaths(@"open \\server\share\Taxes.xlsx failed"));
            Assert.Equal("Access to the path '<path>.md' is denied.", App.ScrubPaths(@"Access to the path 'D:\Export\My Plans.md' is denied."));
        }

        // A message can carry a note title, a search pattern or parsed note text, and the log is
        // plaintext beside an encrypted store. Type, HResult and stack are what a diagnosis needs.
        [Fact]
        public void MessagesStayOutButTypesHResultsAndStacksGoIn()
        {
            Exception caught;
            try
            {
                try { throw new FormatException("Bad token in 'Secret surprise party for Dana'"); }
                catch (FormatException inner) { throw new InvalidOperationException("Could not render Secret surprise party", inner); }
            }
            catch (InvalidOperationException ex) { caught = ex; }

            App.WriteCrashLog("dispatcher", caught, LogPath);
            string text = File.ReadAllText(LogPath);

            Assert.DoesNotContain("Secret", text);
            Assert.Contains("System.InvalidOperationException", text);
            Assert.Contains("System.FormatException", text);
            Assert.Contains("0x80131509", text);   // COR_E_INVALIDOPERATION
            Assert.Contains("0x80131537", text);   // COR_E_FORMAT
            Assert.Contains(nameof(MessagesStayOutButTypesHResultsAndStacksGoIn), text);
        }

        [Fact]
        public void TrimmingKeepsTheLastEntryWhenItIsLargerThanHalfTheCap()
        {
            string small = "=== 2026-01-01 00:00:00  dispatcher ===\nsmall\n\n";
            string large = "=== 2026-01-02 00:00:00  dispatcher ===\n" + new string('x', 6000) + "\n\n";
            File.WriteAllText(LogPath, small + large);

            App.TrimCrashLog(LogPath, 4096);

            string kept = File.ReadAllText(LogPath);
            Assert.NotEqual("", kept);
            Assert.StartsWith("=== 2026-01-02", kept);
        }

        [Fact]
        public void TheSameExceptionIsLoggedOnceWhenBothHandlersSeeIt()
        {
            var ex = new InvalidOperationException("boom");
            App.WriteCrashLog("dispatcher", ex, LogPath);
            App.WriteCrashLog("appdomain", ex, LogPath);
            Assert.Equal(1, Entries());

            App.WriteCrashLog("appdomain", new InvalidOperationException("another"), LogPath);
            Assert.Equal(2, Entries());
        }
    }
}
