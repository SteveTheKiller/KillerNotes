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

        private const string Gnome = "org.gnome.desktop.interface", Kde = "org.kde.kdeglobals.KDE";

        private static void Hear(string group, Tmds.DBus.Protocol.VariantValue value) =>
            DesktopMotion.Heard(group, group == Gnome ? "enable-animations" : "AnimationDurationFactor", value);

        private static void Calm()
        {
            Hear(Gnome, Tmds.DBus.Protocol.VariantValue.Bool(true));
            Hear(Kde, Tmds.DBus.Protocol.VariantValue.Double(1));
        }

        [Theory]
        [InlineData("0", true)]
        [InlineData("0.0", true)]
        [InlineData("0.5", false)]
        [InlineData("1", false)]
        public void KdeSendsItsFactorAsTextAndZeroMeansNoMotion(string factor, bool reduced)
        {
            try
            {
                Calm();
                Hear(Kde, Tmds.DBus.Protocol.VariantValue.Variant(Tmds.DBus.Protocol.VariantValue.String(factor)));
                Assert.Equal(reduced, DesktopMotion.Reduced);
            }
            finally { Calm(); }
        }

        [Fact]
        public void GnomesDefaultOnAKdeDesktopDoesNotHideKdesSwitch()
        {
            // A GTK portal on KDE answers GNOME's key with its default, animations on, whichever is heard first.
            try
            {
                Calm();
                Hear(Kde, Tmds.DBus.Protocol.VariantValue.Double(0));
                Hear(Gnome, Tmds.DBus.Protocol.VariantValue.Bool(true));
                Assert.True(DesktopMotion.Reduced);
            }
            finally { Calm(); }
        }

        [Fact]
        public void AFactorThatIsNoNumberChangesNothing()
        {
            try
            {
                Calm();
                Hear(Kde, Tmds.DBus.Protocol.VariantValue.String("fast"));
                Assert.False(DesktopMotion.Reduced);
            }
            finally { Calm(); }
        }
    }
}
