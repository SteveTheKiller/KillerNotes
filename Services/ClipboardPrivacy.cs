using System.IO;
using System.Windows;

namespace KillerNotes.Services
{
    /// <summary>
    /// What this app puts on the clipboard carries a marker, so locking can clear the clipboard
    /// while it still holds this app's copy and leave someone else's alone. A copy out of an
    /// encrypted notepad also carries the formats Windows reads to keep it out of clipboard
    /// history (Win+V) and the cloud clipboard, which would otherwise keep note text after the
    /// lock, and after the app has closed.
    /// </summary>
    internal static class ClipboardPrivacy
    {
        internal const string OwnerFormat = "KillerNotes.ClipboardOwner";

        // Documented by Windows for clipboard history and cloud clipboard opt-out: the first is
        // honored by its presence, the other two by a DWORD of 0.
        private const string ExcludeFromMonitors = "ExcludeClipboardContentFromMonitorProcessing";
        private const string HistoryFormat = "CanIncludeInClipboardHistory";
        private const string CloudFormat = "CanUploadToCloudClipboard";

        public static void Mark(DataObject data)
        {
            data.SetData(OwnerFormat, new MemoryStream(new byte[] { 1 }, false), false);
            if (!NoteStore.HasPassword) return;
            data.SetData(ExcludeFromMonitors, new MemoryStream(new byte[4], false), false);
            data.SetData(HistoryFormat, new MemoryStream(new byte[4], false), false);
            data.SetData(CloudFormat, new MemoryStream(new byte[4], false), false);
        }

        public static bool Owns(IDataObject? current)
        {
            try { return current?.GetDataPresent(OwnerFormat, false) == true; }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
        }

        /// <summary>Empties the clipboard when it still holds this app's copy. A clipboard held
        /// open by another listener is left as it is; locking must not fail over it.</summary>
        public static void ClearIfOwned()
        {
            try { if (Owns(Clipboard.GetDataObject())) Clipboard.Clear(); }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }
    }
}
