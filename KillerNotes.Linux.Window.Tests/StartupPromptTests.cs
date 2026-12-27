using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Threading;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The package manager can take seconds to answer. A dialog that was opened meanwhile doesn't get the startup
    /// prompt for an update on top of it.</summary>
    public sealed class StartupPromptTests
    {
        [Fact]
        public Task TheStartupPromptStaysAwayFromAnOpenDialog() => RealWindow.Run(async real =>
        {
            var about = real.Window.GetType().GetField("_about", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            await real.Until(() => !real.Window.OwnedWindowList.Any(), "the dialogs of other tests to fade");
            // Not a ConfirmDialog: the update tests go on looking for one to close.
            var open = new Avalonia.Controls.Window { Width = 200, Height = 100 };
            open.Show(real.Window);
            await real.Until(() => open.IsVisible, "the dialog");
            var prompts = new System.Collections.Generic.List<string>();
            // A prompt has the window until it is closed.
            var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            look.Tick += (_, _) =>
            {
                foreach (var owned in real.Window.OwnedWindowList)
                    if (!ReferenceEquals(owned, open)) { prompts.Add($"{owned.GetType().Name} {owned.Title}"); owned.Close(); return; }
            };
            look.Start();
            try { about.GetType().GetMethod("OtherWay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(about, ["v99.0.0", true]); }
            finally { look.Stop(); open.Close(); real.Window.Activate(); real.Settle(); }
            Assert.Equal([], prompts);
        });
    }
}
