using System;
using System.IO;

namespace KillerNotes.Services
{
    /// <summary>KillerNotes' own icon on the desktop. Only the install dialog adds one, and no install takes one away.</summary>
    internal static class DesktopIcon
    {
        /// <summary>Runs a removal that takes the icon along with the copy it belongs to, and gives the icon to the copy
        /// that stays. When the removal fails, the icon is back as it was.</summary>
        internal static void HandOver(string link, Action<string> make, Action remove)
        {
            bool there = File.Exists(link);
            byte[]? icon = null;
            if (there)
                try { icon = File.ReadAllBytes(link); } catch { /* it can still be made new */ }
            try { remove(); }
            catch
            {
                if (icon != null && !File.Exists(link))
                    try { File.WriteAllBytes(link, icon); } catch { /* the removal's own error matters more */ }
                throw;
            }
            if (there) make(link);
        }
    }
}
