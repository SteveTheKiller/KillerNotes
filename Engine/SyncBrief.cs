using System.Globalization;
using KillerFamily.Sync;

namespace KillerNotes.Services
{
    /// <summary>How sync stands, short enough for the small sign beside the notepad's name, in the app's language.</summary>
    /// <param name="Tone">Waits while there's no way to the others, and Asks when somebody has to do something.</param>
    internal sealed record SyncBrief(string Text, SyncTone Tone)
    {
        /// <summary>The page that a phone's camera opens. Whatever stands behind the # in the link never reaches the site.</summary>
        internal const string JoinPage = "https://killernotes.net/join";

        /// <summary>Null when there's nothing to show.</summary>
        internal static SyncBrief? Of(NoteSync? sync, Func<string, string> text) => sync?.Says is { } says ? Of(says, text) : null;

        internal static SyncBrief Of(SyncSentences says, Func<string, string> text)
        {
            return new(says.Sign(Writer(text)), says.Tone == SyncTone.Asks ? SyncTone.Asks
                : says.Headline.Key == SyncSentences.Start + nameof(SyncState.Working) ? SyncTone.Fine   // or it blinks after every save
                : says.Headline.Tone);
        }

        /// <summary>For the locked notepad's screen. Null if nothing has arrived, or nobody counts.</summary>
        internal static string? Locked(NoteSync? sync, Func<string, string> text) =>
            sync?.Arrived is > 0 and var count ? string.Format(CultureInfo.CurrentCulture, text(SyncSentences.Start + "Locked"), count) : null;

        /// <param name="text">The text for a whole key, such as Str_Sync_UpToDate.</param>
        internal static SyncWriter Writer(Func<string, string> text) =>
            new(text, (day, withTime) => day.ToString(withTime ? "g" : "d", CultureInfo.CurrentCulture), Size);

        private static string Size(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB"];
            double size = bytes;
            int unit = 0;
            for (; size >= 1024 && unit < units.Length - 1; unit++) size /= 1024;
            return size.ToString(unit < 2 ? "0" : "0.#", CultureInfo.CurrentCulture) + " " + units[unit];
        }
    }
}
