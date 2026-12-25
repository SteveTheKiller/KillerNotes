using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace KillerNotes.Shell
{
    /// <summary>The key column of a shortcut list. A key such as Ctrl+Shift+Plus stays on one line, and a line only ends at a space, as
    /// behind the slash between two keys. In a column that is too narrow, Windows breaks a key at its plus sign and Linux in the middle
    /// of a word.</summary>
    internal static class KeyColumn
    {
        /// <summary>The width that holds every key of the list, and <paramref name="least"/> when they all need less.
        /// <paramref name="sample"/> looks like the texts in the column. It stands in the list while it is measured, so that it gets the list's font.</summary>
        internal static double Width(Panel list, TextBlock sample, IEnumerable<string> keys, double least)
        {
            list.Children.Add(sample);
            foreach (string key in keys.SelectMany(row => row.Split(' ')).Distinct())
            {
                sample.Text = key + " /";   // the slash stays behind its key
                sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                least = Math.Max(least, Math.Ceiling(sample.DesiredSize.Width));
            }
            list.Children.Remove(sample);
            return least;
        }
    }
}
