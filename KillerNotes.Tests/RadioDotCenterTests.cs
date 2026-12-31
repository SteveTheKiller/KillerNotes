using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The checked radio dot must sit in the exact middle of its ring. An odd dot size in the
    /// even 16px indicator box lands on a half pixel and gets rounded up and to the left, which
    /// is the lopsided dot this guards against. Measures the app's own ThemeRadio at every app size.
    /// </summary>
    [Collection("Application resources")]
    public sealed class RadioDotCenterTests
    {
        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        [InlineData(2.0)]
        public void CheckedDotSitsInTheExactMiddleOfTheRing(double scale) => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var radio = new RadioButton { Content = "Black", IsChecked = true, Style = (Style)Application.Current.FindResource("ThemeRadio") };
            var scaled = new Border { LayoutTransform = new ScaleTransform(scale, scale), Child = radio };
            var root = new Border { Width = 240, UseLayoutRounding = true, Child = scaled };

            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Arrange(new Rect(root.DesiredSize));
            root.UpdateLayout();

            var ring = (FrameworkElement)radio.Template.FindName("ring", radio);
            var dot = (FrameworkElement)radio.Template.FindName("dot", radio);
            Assert.NotNull(ring);
            Assert.NotNull(dot);
            Assert.Equal(Visibility.Visible, dot.Visibility);

            Rect r = ring.TransformToAncestor(root).TransformBounds(new Rect(ring.RenderSize));
            Rect d = dot.TransformToAncestor(root).TransformBounds(new Rect(dot.RenderSize));
            double dx = (d.X + d.Width / 2) - (r.X + r.Width / 2);
            double dy = (d.Y + d.Height / 2) - (r.Y + r.Height / 2);
            Assert.True(Math.Abs(dx) < 0.01 && Math.Abs(dy) < 0.01,
                $"Radio dot is off the ring's center by x={dx:0.##}px y={dy:0.##}px at {scale * 100}% (dot {dot.Width}px). " +
                "Keep the dot an even size so it shares the ring's center.");
        });
    }
}
