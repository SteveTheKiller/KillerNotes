using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>When an open database with a password has to lock itself. One without a password never does.</summary>
    internal sealed class LockRules(Settings settings, Func<DateTimeOffset> now)
    {
        internal const string OnScreenLock = "LockWithScreen", AfterMinutes = "LockMinutes";

        /// <summary>Minutes in another app; 0 is at once and -1 is never.</summary>
        internal static readonly int[] Choices = [0, 1, 5, 15, 60, -1];

        private DateTimeOffset? _left;

        internal int Minutes => settings.Number(AfterMinutes, 5);

        /// <summary>The app went to the background. True when it has to lock right now.</summary>
        internal bool Left()
        {
            _left = now();
            return NoteStore.HasPassword && Minutes == 0;
        }

        /// <summary>The app is back. True when it was gone for too long.</summary>
        internal bool Returned()
        {
            // A clock set back while the app was away proves nothing about how long that was.
            bool late = _left is { } left && Minutes >= 0 && (now() - left >= TimeSpan.FromMinutes(Minutes) || now() < left);
            _left = null;
            return NoteStore.HasPassword && late;
        }

        internal bool ScreenLocked() => NoteStore.HasPassword && settings.Is(OnScreenLock, true);
    }
}
