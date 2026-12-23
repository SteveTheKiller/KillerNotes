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
            bool asking = ComponentDispatcher.IsThreadModal;
            ShowFromTray();
            if (asking || !_security.Unlock()) return;
            DoDockAction(action);
        }

        private void DoDockAction(string action)
        {
            if (_security.IsLocked || !NoteStore.IsOpen) return;
            foreach (var card in new[] { AboutOverlay, ShortcutsOverlay, FontsOverlay, WhatsNewOverlay })
                if (card.IsVisible) FadeOverlayOut(card);
            switch (action)
            {
                case DockList.New: CreateNewNote(focusTitle: true); break;
                case DockList.Today: OpenTodayNote(); break;
                case DockList.Search: FocusSearch(); break;
            }
        }
    }
}
