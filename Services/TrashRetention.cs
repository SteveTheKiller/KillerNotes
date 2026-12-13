using System;
using System.Globalization;

namespace KillerNotes.Services
{
    internal static class TrashRetention
    {
        internal const string DaysSetting = "TrashRetentionDays";
        internal const int DefaultDays = 30;
        internal const int MaximumDays = 3650;
        internal static Func<string, string?> ReadSetting = name => EngineHost.GetSetting(name);
        internal static Action<string, string> WriteSetting = (name, value) => EngineHost.SetSetting(name, value);

        internal static int Days => Resolve(ReadSetting(DaysSetting));

        /// <summary>Stores typed days when they are valid and differ from the setting; false when invalid.</summary>
        internal static bool TrySave(string? text)
        {
            if (!TryParse(text?.Trim(), out int days)) return false;
            if (days != Days) WriteSetting(DaysSetting, days.ToString(CultureInfo.InvariantCulture));
            return true;
        }

        internal static int Resolve(string? value) =>
            TryParse(value, out int days) ? days : DefaultDays;

        internal static bool TryParse(string? value, out int days) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out days)
            && days >= 0 && days <= MaximumDays;
    }
}
