using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Tests
{
    // 1.8.2: App Settings shipped in 1.8.1 with its lists at two widths and two alignments, labels left
    // of the boxes above them, and a wrapped label's box floating between its lines (Steve 2026-12-06).
    // These open the real window and measure it, so the layout cannot drift back unnoticed.
    [Collection("Application resources")]
    public sealed class AppSettingsWindowLayoutTests
    {
        private static void WithDialog(Action<AppSettingsDialog> body) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            var dialog = new AppSettingsDialog { Owner = window, ShowActivated = false };
            // Real choices so each list sizes to what it shows.
            dialog.IdleLockCombo.ItemsSource = new[] { "Never", "5 minutes", "30 minutes" };
            dialog.QuickHotkeyCombo.ItemsSource = new[] { "Off", "Win+Alt+N" };
            dialog.ShowHotkeyCombo.ItemsSource = new[] { "Off", "Win+Alt+O" };
            dialog.IdleLockCombo.SelectedIndex = 0;
            dialog.QuickHotkeyCombo.SelectedIndex = 0;
            dialog.ShowHotkeyCombo.SelectedIndex = 1;
            try
            {
                dialog.Show();
                dialog.UpdateLayout();
                body(dialog);
            }
            finally { dialog.Close(); }
        });

        private static Rect In(FrameworkElement element, FrameworkElement ancestor) =>
            element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));

        private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (var inner in All<T>(child)) yield return inner;
            }
        }

        /// <summary>The 16px box a SettingsCheck draws left of its label.</summary>
        private static FrameworkElement Box(CheckBox check) =>
            All<Grid>(check).First(g => g.Width == 16 && g.Height == 16);

        /// <summary>Where the row's content starts: the box for a check, the element itself otherwise.</summary>
        private static double LeftEdge(FrameworkElement row, FrameworkElement column) =>
            In(row is CheckBox check ? Box(check) : row, column).Left;

        [Fact]
        public void EveryBoxLabelAndListInAColumnStartsOnOneEdge() => WithDialog(dialog =>
        {
            foreach (string name in new[] { "LeftColumn", "RightColumn" })
            {
                var column = (StackPanel)dialog.FindName(name);
                var rows = All<FrameworkElement>(column)
                    .Where(e => e is CheckBox || e is ComboBox || (e is TextBox && e.TemplatedParent == null)
                                || (e is TextBlock t && t.Style == dialog.FindResource("SettingsLabel")))
                    .ToList();
                Assert.NotEmpty(rows);
                double edge = LeftEdge(rows[0], column);
                Assert.All(rows, row => Assert.Equal(edge, LeftEdge(row, column), 0));
            }
        });

        [Fact]
        public void TheListsAreOneWidthAndSitUnderTheirLabels() => WithDialog(dialog =>
        {
            var body = (FrameworkElement)dialog.FindName("SettingsBody");
            var pairs = new (TextBlock, FrameworkElement)[]
            {
                (dialog.IdleLockLabel, dialog.IdleLockCombo),
                (dialog.QuickHotkeyLabel, dialog.QuickHotkeyCombo),
                (dialog.ShowHotkeyLabel, dialog.ShowHotkeyCombo),
                // 1.8.2: the trash days box moved here from Manage databases (Steve 2026-12-09).
                (dialog.TrashRetentionLabel, dialog.TrashRetentionBox),
            };
            double width = pairs[0].Item2.ActualWidth;
            foreach (var (label, combo) in pairs)
            {
                Assert.Equal(width, combo.ActualWidth, 0);
                Rect l = In(label, body), c = In(combo, body);
                Assert.Equal(l.Left, c.Left, 0);
                Assert.True(c.Top >= l.Bottom, $"{combo.Name} sits under its label");
                Assert.Equal(pairs[0].Item2.ActualHeight, combo.ActualHeight, 0);
            }
        });

        // The idle lock label sat 6px under the box above it while its twin in the right column had
        // 10px, so the lock list looked crammed against the row above (Steve 2026-12-09).
        [Fact]
        public void ALabelUnderAnotherRowKeepsTheSameGap() => WithDialog(dialog =>
        {
            var body = (FrameworkElement)dialog.FindName("SettingsBody");
            double lockGap = In(dialog.IdleLockLabel, body).Top - In(dialog.LockWithWindowsBox, body).Bottom;
            double showGap = In(dialog.ShowHotkeyLabel, body).Top - In(dialog.QuickHotkeyCombo, body).Bottom;
            Assert.Equal(showGap, lockGap, 0);
        });

        [Fact]
        public void TheTrashDaysBoxShowsTheSettingAndAManageDatabasesHasNone() => WithDialog(dialog =>
        {
            Assert.Equal(KillerNotes.Services.TrashRetention.Days.ToString(System.Globalization.CultureInfo.InvariantCulture),
                         dialog.TrashRetentionBox.Text);
            Assert.Same(dialog.FindName("RightColumn"), ((FrameworkElement)dialog.TrashRetentionBox.Parent).Parent);
            var databases = new DatabasesDialog();
            try { Assert.Null(databases.FindName("TrashRetentionBox")); }
            finally { databases.Close(); }
        });

        [Fact]
        public void AWrappedLabelKeepsItsBoxOnTheFirstLine() => WithDialog(dialog =>
        {
            // Narrow enough that the lock label wraps in English too.
            dialog.Width = 380;
            dialog.UpdateLayout();
            CheckBox check = dialog.LockWithWindowsBox;
            var label = (TextBlock)check.Content;
            double line = label.FontFamily.LineSpacing * label.FontSize;
            Assert.True(label.ActualHeight > line * 1.5, "the label wraps");
            Rect box = In(Box(check), check), text = In(label, check);
            double center = (box.Top + box.Bottom) / 2;
            Assert.InRange(center, text.Top, text.Top + line);
        });

        [Fact]
        public void OneLineBoxesStayCenteredOnTheirLabels() => WithDialog(dialog =>
        {
            CheckBox check = dialog.ShowTipsBox;
            var label = (TextBlock)check.Content;
            Rect box = In(Box(check), check), text = In(label, check);
            // The label rides a cap-height lift (CapCenterMargin), so allow its couple of pixels.
            double mid = (text.Top + text.Bottom) / 2;
            Assert.InRange((box.Top + box.Bottom) / 2, mid - 2, mid + 2);
        });
    }
}
