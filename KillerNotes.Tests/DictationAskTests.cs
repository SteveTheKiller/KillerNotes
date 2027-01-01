using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The question before a recording is thrown away, on Windows. The Linux window tests go through every way
    /// to close it.</summary>
    [Collection("Application resources")]
    public sealed class DictationAskTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static object Get(object of, string name) => of.GetType().GetField(name, Inside).GetValue(of);
        private static void Set(object of, string name, object value) => of.GetType().GetField(name, Inside).SetValue(of, value);

        /// <summary>Does it, and answers a question with this button. True when something was asked.</summary>
        private static bool Asked(Action act, string answer)
        {
            bool asked = false;
            var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            watch.Tick += (_, _) =>
            {
                if (Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible) is not { } dialog) return;
                asked = true;
                ((Button)dialog.FindName(answer)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            watch.Start();
            try { act(); }   // comes back once it is answered
            finally { watch.Stop(); }
            return asked;
        }

        [Fact]
        public void ClosingAndRecordingAgainAskBeforeARecordingIsLost() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var pad = new DictationWindow(null, _ => { }, (_, _, _, _, _) => null);
            byte[] take = DictationWorkflowTests.Silence(1000);
            Set(pad, "_wav", take);
            Set(pad, "_isTakeLoose", true);
            pad.Show();
            try
            {
                Assert.True(Asked(pad.Close, "CancelButton"));
                Assert.True(pad.IsVisible);
                Assert.Same(take, Get(pad, "_wav"));

                Assert.True(Asked(() => pad.GetType().GetMethod("ToggleRecord", Inside).Invoke(pad, new object[] { false }), "CancelButton"));
                Assert.Same(take, Get(pad, "_wav"));

                Assert.True(Asked(pad.Close, "OkButton"));
                Assert.Null(Get(pad, "_wav"));
            }
            finally { Set(pad, "_letGo", true); pad.Close(); }
        });
    }
}
