using System.Windows;
using KillerFamily.Accessibility;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The desktop's own switch for animations is the one the app honors, as Windows' animation effects are
    /// on Windows: the title that scrolls by itself and the replace row's fade keep still when it is off.</summary>
    public sealed class ReducedMotionTests
    {
        // The desktop portal is the boundary; this is what DesktopMotion does when the portal says animations changed.
        private static void Portal(bool reduced) =>
            typeof(DesktopMotion).GetMethod("Set", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, [reduced]);

        [Fact]
        public void AnimationsTurnedOffOnTheDesktopAreOffInTheApp()
        {
            try
            {
                Portal(true);
                Assert.False(SystemParameters.ClientAreaAnimation);
                Portal(false);
                Assert.True(SystemParameters.ClientAreaAnimation);
            }
            finally { Portal(false); }
        }
    }
}
