// The right-click list on the dock or taskbar icon. Linux/Package/net.thekiller.KillerNotes.desktop has the list; each action
// starts KillerNotes with one of these, and a second launch hands it to the running one. Quick note (Services/QuickCapture.cs)
// and Exit (App.OneInstance.cs) have ways of their own, because neither needs the notes on screen.
using System.Windows.Interop;
using KillerNotes.Services;

namespace KillerNotes
{
    internal static class DockList
    {
        internal const string New = "--new-note", Today = "--today", Search = "--search";

        /// <summary>The action a launch asks for, or null.</summary>
        internal static string? From(string[] args) => args is [New or Today or Search] ? args[0] : null;
    }
}

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>The action KillerNotes was started for, once the notepad is open. One left locked drops it.</summary>
        partial void RunStartupAction()
        {
            if (DockList.From(App.Args) is { } action) DoDockAction(action);
        }

        // The card would take the keys meant for the new note or the search, so it keeps for the next start.
        partial void HoldWhatsNew(ref bool skip) => skip |= DockList.From(App.Args) != null;

        /// <summary>An action picked while KillerNotes runs. A locked notepad asks for its password first.</summary>
        internal void RunDockAction(string action)
        {
            // An open dialog gets its answer first, and the action isn't kept for later.
            if (ComponentDispatcher.IsThreadModal) { ShowFromTray(); return; }
            ShowWithKeyboard(() => { if (_security.Unlock()) DoDockAction(action); });
        }

        /// <summary>Brings the window back, then goes on once it has the keyboard. Wayland gives it a moment later, and a dialog
        /// opened before that loses it to the window behind it. A desktop can refuse it too, so the wait is short. X11 tells the
        /// window its place just after that, and a dialog opened in between is centered on the wrong one. Nothing goes on when
        /// the window was put away again meanwhile, or when a dialog came up.</summary>
        private void ShowWithKeyboard(Action then)
        {
            if (IsVisible && IsActive) { ShowFromTray(); then(); return; }
            var wait = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            void Came(object? sender, EventArgs e) => wait.Interval = TimeSpan.FromSeconds(0.2);
            Activated += Came;
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Activated -= Came;
                if (IsVisible && !ComponentDispatcher.IsThreadModal) then();
            };
            ShowFromTray();
            wait.Start();
        }

        private void DoDockAction(string action)
        {
            if (_security.IsLocked || !NoteStore.IsOpen) return;
            foreach (var card in new[] { AboutOverlay, ShortcutsOverlay, FontsOverlay, WhatsNewOverlay })
                if (card.IsVisible) FadeOverlayOut(card);
            FinishOverlayFades();   // the action takes the keyboard
            switch (action)
            {
                case DockList.New: CreateNewNote(focusTitle: true); break;
                case DockList.Today: OpenTodayNote(); break;
                case DockList.Search: FocusSearch(); break;
            }
        }
    }
}
