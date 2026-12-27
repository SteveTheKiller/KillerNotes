using KillerFamily.Deployment;
using KillerNotes.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Two copies can be installed at once, for everyone and for one account, and "Start with Windows" is one entry for
    /// both. An uninstall takes it only when it starts the copy that goes.</summary>
    public sealed class StartupEntryTests
    {
        private const string Mine = @"C:\Users\one\AppData\Local\Programs\KillerNotes";
        private const string Everyones = @"C:\Program Files\KillerNotes";

        [Theory]
        [InlineData("\"" + Mine + "\\KillerNotes.exe\" --minimized", true)]
        [InlineData("\"" + Mine + "\\KillerNotes.exe\"", true)]
        [InlineData(@"c:\users\ONE\appdata\local\programs\killernotes\killernotes.EXE --minimized", true)]
        [InlineData("\"" + Everyones + "\\KillerNotes.exe\" --minimized", false)]
        [InlineData(Everyones + @"\KillerNotes.exe --minimized", false)]
        [InlineData("\"" + Mine + " 2\\KillerNotes.exe\" --minimized", false)]
        [InlineData(@"D:\Portable\KillerNotes.exe", false)]
        [InlineData("\"", false)]
        [InlineData("", false)]
        public void AnUninstallTakesTheEntryOnlyWhenItStartsTheRemovedCopy(string command, bool goes)
        {
            const string scratch = @"Software\KillerNotesTests\StartupEntry";
            string original = StartupRegistration.RunKeyPath;
            StartupRegistration.RunKeyPath = scratch;   // never the real one
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(scratch);
                key.SetValue(AppInfo.DisplayName, command);

                StartupEntry.RemoveFor(Mine + @"\");

                Assert.Equal(goes, key.GetValue(AppInfo.DisplayName) is null);
            }
            finally
            {
                StartupRegistration.RunKeyPath = original;
                Registry.CurrentUser.DeleteSubKeyTree(scratch, throwOnMissingSubKey: false);
            }
        }
    }
}
