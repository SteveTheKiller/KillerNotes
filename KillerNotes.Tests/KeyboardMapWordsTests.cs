using System.Reflection;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class KeyboardMapWordsTests
    {
        /// <summary>A name that is too long for its key is left out. The language's file then needs a shorter one, under the action's
        /// name with _Short behind it.</summary>
        [Fact]
        public void EveryKeyOnTheMapSaysWhatItDoesInEveryLanguage() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            typeof(MainWindow).GetMethod("ApplyShortcutView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [true, false]);
            var missing = KeyboardMapWords.Missing(window);
            Assert.True(missing.Count == 0, $"{missing.Count} keys have no word:\n" + string.Join("\n", missing));
        });
    }
}
