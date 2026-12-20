using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>When an open database with a password has to lock itself. One without a password never does.</summary>
    internal sealed class LockRules(Settings settings, Func<DateTimeOffset> now, Func<TimeSpan>? running = null)
    {
        internal const string OnScreenLock = "LockWithScreen", AfterMinutes = "LockMinutes";

        /// <summary>Minutes in another app; 0 is at once and -1 is never.</summary>
        internal static readonly int[] Choices = [0, 1, 5, 15, 60, -1];

        private const int ToPick = 5;   // minutes for a picture or a file, where the rule is at once

        private (DateTimeOffset Clock, TimeSpan Running, int Minutes)? _left;

        internal int Minutes => settings.Number(AfterMinutes, 5);

        /// <summary>A password is being checked or set. Whether the database is open with it shows only later.</summary>
        internal bool IsOpening { get; set; }

        /// <summary>The system's picker, which this app asked for, is what covers it.</summary>
        internal bool IsPicking { get; set; }

        private bool IsOpen => NoteStore.HasPassword || IsOpening;

        /// <summary>The app went to the background. True when it has to lock right now.</summary>
        internal bool Left()
        {
            int minutes = IsPicking && Minutes == 0 ? ToPick : Minutes;
            _left = (now(), Running, minutes);
            return IsOpen && minutes == 0;
        }

        /// <summary>The app is back. True when it was gone for too long.</summary>
        internal bool Returned()
        {
            // The clock can be set while the app is away, so the time the phone has been running counts too.
            // One set back proves nothing about how long that was.
            bool late = _left is var (clock, running, minutes) && minutes >= 0
                && (now() - clock >= TimeSpan.FromMinutes(minutes) || now() < clock || Running - running >= TimeSpan.FromMinutes(minutes));
            _left = null;
            return IsOpen && late;
        }

        internal bool ScreenLocked() => IsOpen && settings.Is(OnScreenLock, true);

        private TimeSpan Running => running?.Invoke() ?? default;
    }
}
