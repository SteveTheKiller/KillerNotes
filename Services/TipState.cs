using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerNotes.Services
{
    /// <summary>Which one-time tips have been shown, and whether tips are on. A tip is one sentence the
    /// first time it helps, and App Settings turns them all off. The phone app uses this too.</summary>
    internal sealed class TipState(bool showTips, string seen)
    {
        private readonly HashSet<string> _seen = new(seen.Split([','], StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

        public string Seen => string.Join(",", _seen.OrderBy(s => s, StringComparer.Ordinal));

        /// <summary>True the first time a tip is asked for while tips are on; it is then seen.</summary>
        public bool TakeTip(string key) => showTips && _seen.Add(key);
    }
}
