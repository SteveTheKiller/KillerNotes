using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Windowing;
using KillerNotes.Controls.Dictation;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The dictation pad makes room for a long text, until somebody gave it a size.</summary>
    [Collection("Application resources")]
    public sealed class DictationSizeTests
    {
        private static readonly string Paragraph = string.Concat(Enumerable.Repeat("Bring the drill and the long bits, and call the dentist. ", 6));

        [Fact]
        public void ItGrowsUpToTheScreenAndASizeOfYourOwnWins() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            Say("Call the dentist.", pad => Assert.Equal(360, pad.ActualHeight, 1));
            Say(string.Join("\n\n", Enumerable.Repeat(Paragraph, 20)), pad =>
            {
                double room = WorkAreaFit.Room(pad)!.Value.Height;
                Assert.Equal(room, pad.ActualHeight, 1);
                Assert.InRange(pad.Top, SystemParameters.WorkArea.Top - 1, SystemParameters.WorkArea.Top + 1);
            });
            Say("Short again.", pad =>
            {
                Assert.Equal(360, pad.ActualHeight, 1);   // the size it grew to was nobody's choice
                (pad.Width, pad.Height) = (640, 420);     // as by hand
                Wait(200);
            });
            Say(string.Join("\n\n", Enumerable.Repeat(Paragraph, 20)), pad => Assert.Equal((640, 420), ((int)pad.ActualWidth, (int)pad.ActualHeight)));
        });

        private static void Say(string words, Action<DictationWindow> check)
        {
            var pad = new DictationWindow(null, _ => { }, (_, _, _, _, _) => null, (_, said, _) => { said(words, 2000); return new(words, true); });
            try
            {
                pad.Show();
                Wait(400);
                Assert.True(pad.LoadForEdit(DictationWorkflowTests.Silence(2000), "take", 1, null));
                Find<Button>(pad, b => AutomationProperties.GetAcceleratorKey(b) == "Alt+T").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Wait(600);
                Assert.Equal(words, Find<TextBox>(pad, _ => true).Text);
                check(pad);
            }
            finally
            {
                pad.BeginAnimation(UIElement.OpacityProperty, null);
                pad.Opacity = 0;
                pad.Close();
            }
        }

        private static T Find<T>(DependencyObject root, Func<T, bool> which) where T : DependencyObject => Below(root).OfType<T>().First(which);

        private static System.Collections.Generic.IEnumerable<DependencyObject> Below(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var deeper in Below(child)) yield return deeper;
            }
        }

        private static void Wait(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
