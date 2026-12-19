using System.Linq;
using System.Reflection;
using System.Windows;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // A note can arrive without being opened: a quick note, the command line, an assistant. The welcome page says the
    // notepad is empty, so it has to go then too. Opens a window, so it runs with the window tests.
    [Collection("Application resources")]
    public sealed class WelcomePageTests
    {
        private static void Call(MainWindow window, string name, params object[] args) =>
            typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(window, args);

        [Fact]
        public void ANoteThatArrivesUnopenedTakesTheWelcomePageDown() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            foreach (var note in NoteStore.List().Concat(NoteStore.ListTrash()).ToList()) NoteStore.DeleteForever(note.Id);
            var page = (FrameworkElement)window.FindName("WelcomePanel");

            Call(window, "ShowWelcome", true);
            Call(window, "RefreshList", false);
            Assert.Equal(Visibility.Visible, page.Visibility);

            QuickCapture.CreateNote("Inbox", "Milk and strings", "Untitled");
            Call(window, "RefreshList", false);
            Assert.Equal(Visibility.Collapsed, page.Visibility);
        });
    }
}
