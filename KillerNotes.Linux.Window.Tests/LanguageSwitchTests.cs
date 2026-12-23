using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>What the window still says in the old language after the language menu picked another one.</summary>
    public sealed class LanguageSwitchTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task NothingInTheWindowStaysInTheOldLanguage(bool unsaved) => RealWindow.Run(async real =>
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            // A note of the demo with more links than its row holds.
            void Call(string method, params object?[] with) =>
                (typeof(Shell.MainWindow).GetMethod(method, own) ?? throw new MissingMethodException(method)).Invoke(real.Window, with);
            // Beside it is the tab of a note without a title.
            var note = NoteStore.List<Models.Note>().First(n => n.Title == "Visual notebook - Killer Tools");
            long blank = NoteStore.Create("");
            Call("RefreshList", true);
            Call("OpenNote", blank);
            Call("OpenNote", note.Id);
            var row = real.Named<StackPanel>("BacklinkRow");
            await real.Until(() => row.Children.OfType<Button>().Count() > 1, "the row of links");
            var saved = real.Named<TextBlock>("SaveStateText");
            if (unsaved) Call("MarkDirty");
            Assert.Equal(unsaved ? "Unsaved changes" : "Saved", saved.Text);
            string when = $"{ToolTip.GetTip(saved)}";
            var english = Words("en-US");
            var german = Words("de-DE");
            var before = LocaleManager.Current;
            try
            {
                Speak(Locale.De);
                var old = english.Where(word => german[word.Key] != word.Value && Regex.IsMatch(word.Value, @"\p{L}{3}"))
                    .Select(word => new Regex("^" + Regex.Replace(Regex.Escape(word.Value), @"\\\{\d[^}]*}", ".+") + @"( \(.+\))?$")).ToList();
                var said = real.Find<Control>().Where(c => c.IsEffectivelyVisible && c is not ListBoxItem)
                    .Where(c => c.FindAncestorOfType<ListBox>() == null && c.FindAncestorOfType<Surface.NoteSurface>() == null)
                    .SelectMany(c => new[] { (c as TextBlock)?.Text, ToolTip.GetTip(c) as string }.OfType<string>().Select(text => $"{c.Name ?? c.GetType().Name}: {text}"))
                    .Where(line => old.Any(word => word.IsMatch(line[(line.IndexOf(": ", StringComparison.Ordinal) + 2)..]))).Distinct();
                // A new note is saved with "Untitled" as its title, which is the user's own text from then on.
                var tabs = real.Find<TextBlock>().Where(t => t.Name == "tabLbl").Select(t => t.DataContext).OfType<Shell.NoteTab>().Distinct().ToList();
                Assert.Contains(german["Str_Untitled"], tabs.Select(tab => tab.Title));
                Assert.Contains(note.Title + "\n" + german["Str_Card_Rich"], real.Find<Control>().Select(c => $"{ToolTip.GetTip(c)}"));
                Assert.Equal("", string.Join("\n", said.Where(line => line != "tabLbl: " + english["Str_Untitled"])));
                Assert.Equal(german[unsaved ? "Str_Save_Unsaved" : "Str_Save_Saved"], saved.Text);
                Assert.Contains(row.Children.OfType<TextBlock>(), label => label.Text == german["Str_Lbl_Backlinks"]);
            }
            finally { Speak(before); }
            // Switching the language is no save, so the time stays.
            Assert.Equal(when, $"{ToolTip.GetTip(saved)}");

            // What the language menu does with a pick.
            void Speak(Locale language)
            {
                LocaleManager.Apply(language);
                Call("LanguageChanged");
                real.Settle();
            }
        });

        private static Dictionary<string, string> Words(string language)
        {
            string? folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "Strings", "en-US.xaml"))) folder = Path.GetDirectoryName(folder);
            string file = Path.Combine(folder ?? throw new DirectoryNotFoundException("The Strings folder isn't above the tests."), "Strings", language + ".xaml");
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            return XDocument.Load(file).Descendants().Where(e => e.Attribute(x + "Key") != null).ToDictionary(e => (string?)e.Attribute(x + "Key") ?? "", e => e.Value);
        }
    }
}
