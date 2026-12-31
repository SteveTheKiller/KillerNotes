using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;

namespace KillerNotes.Tests
{
    /// <summary>The keys of the F1 card's map that have a stroke without a word on it. The Windows and the Linux tests both ask, because
    /// letters are not as wide on one system as on the other.</summary>
    internal static class KeyboardMapWords
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        /// <summary>In every language, "De Ctrl+Y Str_Kb_Redo: Wiederholen". The map is as it was when this is over.</summary>
        public static List<string> Missing(MainWindow window)
        {
            object? Field(string name) => typeof(MainWindow).GetField(name, Any)!.GetValue(window);
            var set = typeof(MainWindow).GetMethod("SetKbLayer", Any)!;
            var words = typeof(MainWindow).GetMethod("KbKeyWords", Any)!;
            var map = (IDictionary)Field("KbMap")!;
            var keys = (IDictionary)Field("_kbKeys")!;
            var layer = Field("_kbLayer");
            var before = LocaleManager.Current;
            var missing = new List<string>();
            int seen = 0;
            try
            {
                foreach (Locale language in Enum.GetValues(typeof(Locale)))
                {
                    LocaleManager.Apply(language);
                    foreach (DictionaryEntry on in map)
                    {
                        set.Invoke(window, [on.Key]);
                        foreach (DictionaryEntry key in (IDictionary)on.Value!)
                        {
                            object cap = keys[key.Key]!.GetType().GetField("Item1")!.GetValue(keys[key.Key])!;
                            var paper = (PaperKey)cap.GetType().GetProperty("Child")!.GetValue(cap)!;
                            string label = (string)key.Value!.GetType().GetField("Item2")!.GetValue(key.Value)!;
                            seen++;
                            if (paper.WordSize <PaperKey.Smallest)
                                missing.Add($"{language}\t{on.Key}+{key.Key}\t{label}\t{string.Join(" | ", (IEnumerable<string>)words.Invoke(window, [label])!)}");
                        }
                    }
                }
            }
            finally
            {
                LocaleManager.Apply(before);
                set.Invoke(window, [layer]);
            }
            if (seen < 30 * 150) throw new InvalidOperationException($"Only {seen} keys looked at.");
            return missing;
        }
    }
}
