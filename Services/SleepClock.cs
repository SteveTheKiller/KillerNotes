using System;

namespace KillerNotes.Services
{
    /// <summary>How long the computer slept, from a clock that runs on while it sleeps and one that stops. An idle lock adds it,
    /// because the clocks for the time since input stand still or start again when the computer wakes.</summary>
    internal sealed class SleepClock(Func<TimeSpan> ever, Func<TimeSpan> awake)
    {
        private TimeSpan _counted = ever() - awake();

        /// <summary>The time asleep since this was last asked. Each sleep is given once.</summary>
        internal TimeSpan Take()
        {
            var asleep = ever() - awake();
            var slept = asleep - _counted;
            if (slept < TimeSpan.FromSeconds(1)) return TimeSpan.Zero;   // the two are read a moment apart
            _counted = asleep;
            return slept;
        }
    }
}
