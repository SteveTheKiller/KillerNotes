using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>A second click on a menu's own button closes the menu. The press closes it as a press anywhere else does,
    /// and the button's click must not open it again. Real clicks, so it needs a real desktop, like LanguageMenuTurnTests.</summary>
    [Collection("Application resources")]
    public sealed class MenuSecondClickTests
    {
        [Theory]
        [InlineData("ThemeButton")]
        [InlineData("LangButton")]
        [InlineData("NewMenuBtn")]
        [InlineData("SortBtn")]
        [InlineData("SearchFilterBtn")]
        [InlineData("LockButton")]
        public void ASecondClickClosesTheMenuAndAThirdOpensIt(string name) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            if (name == "LockButton") NoteStore.SetPassword("made up");   // without one there is no menu
            LanguageMenuTurnTests.ShowForClicks(window);
            Check(window, () => (Button)window.FindName(name));
        });

        [Fact]
        public void TabsThatDoNotFit() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            LanguageMenuTurnTests.ShowForClicks(window);
            var add = (Button)window.FindName("NewNoteBtn");
            for (int i = 0; i < 14; i++) add.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            LanguageMenuTurnTests.Wait(window, 1000);
            Check(window, () => Parts(window).OfType<Button>().First(b => b.Name == "TabOverflowButton" && b.IsVisible));
        });

        [Fact]
        public void LinksThatDoNotFit() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            long to = NoteStore.Create("Everybody links here");
            for (int i = 0; i < 14; i++) NoteStore.SetLinks(NoteStore.Create($"One of many notes with a long title {i}"), new[] { "Everybody links here" });
            LanguageMenuTurnTests.ShowForClicks(window);
            window.GetType().GetMethod("OpenNote", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { to });
            LanguageMenuTurnTests.Wait(window, 1000);
            Check(window, () => Parts((DependencyObject)window.FindName("BacklinkRow")).OfType<Button>().Last(b => $"{b.Content}".Contains("more")));
        });

        [Fact]
        public void AnotherDatabase() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var dialog = new PasswordDialog("Unlock", "", "Unlock", extraText: "New database", extra2Text: "Open database");
            dialog.UseUnlockLayout("made up.db");
            Check(dialog, "OtherDbButton");
        });

        [Fact]
        public void ThePickersSortButton() => CardColorBehaviorTests.WithShell((_, _) => Check(new FileDialog(), "SortButton"));

        /// <summary>A new notepad comes with its name in a box, ready to type over.</summary>
        [Fact]
        public void TheNameOfANewNotepadHasTheKeyboard() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            string? demo = NoteStore.DemoDbFile;
            NoteStore.DemoDbFile = null;   // with it, the list shows that notepad and no other
            var dialog = new DatabasesDialog();
            try
            {
                Show(dialog);
                LanguageMenuTurnTests.Click(dialog, (Button)dialog.FindName("NewBtn"));
                LanguageMenuTurnTests.Wait(dialog, 500);
                var box = Assert.IsType<TextBox>(Keyboard.FocusedElement);
                Assert.Equal("notes-new", box.SelectedText);
            }
            finally { dialog.Close(); NoteStore.DemoDbFile = demo; }
        });

        private static void Show(Window dialog)
        {
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = dialog.Top = 60;
            dialog.Topmost = true;
            dialog.Show();
            LanguageMenuTurnTests.Wait(dialog, 800);
        }

        private static void Check(Window dialog, string button)
        {
            try { Show(dialog); Check(dialog, () => (Button)dialog.FindName(button)); }
            finally { dialog.Close(); }
        }

        private static void Check(Window window, Func<Button> button)
        {
            try
            {
                foreach (bool open in new[] { true, false, true })
                {
                    LanguageMenuTurnTests.Click(window, button());
                    LanguageMenuTurnTests.Wait(window, 1500);
                    Assert.Equal(open, OpenMenus().Any());
                }
            }
            finally { foreach (var menu in OpenMenus()) menu.IsOpen = false; }
        }

        private static List<ContextMenu> OpenMenus() => PresentationSource.CurrentSources.OfType<HwndSource>().Where(source => source.RootVisual != null)
            .SelectMany(source => Parts(source.RootVisual)).OfType<ContextMenu>().Where(menu => menu.IsOpen).ToList();

        private static IEnumerable<DependencyObject> Parts(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var part in Parts(VisualTreeHelper.GetChild(root, i))) yield return part;
        }
    }
}
