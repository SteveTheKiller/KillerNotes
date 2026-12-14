using Avalonia;
using KillerNotes.Models;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The geometry of a sketch. The numbers are those of the Windows app, worked out by hand or
    /// taken from its own tests, so that both erase and pick the same things.</summary>
    public sealed class SketchShapesTests
    {
        // The curve peaks at (100, 100), halfway between the ends and the point that bends it.
        private static SketchObject Bent() => new() { Kind = SketchKind.Line, Width = 2, Pts = [0, 0, 100, 200, 200, 0] };

        [Fact]
        public void TheEraserBreaksABentLineWhereTheCurveIs()
        {
            var left = SketchShapes.Erase([Bent()], new(100, 100), 6);
            Assert.Equal([SketchKind.Freehand, SketchKind.Freehand], left.Select(o => o.Kind));
        }

        [Fact]
        public void TheEraserLeavesABentLineAloneAtThePointThatOnlyBendsIt()
        {
            var line = Bent();
            Assert.Same(line, Assert.Single(SketchShapes.Erase([line], new(100, 200), 6)));
        }

        [Fact]
        public void ErasingTheMiddleOfAStrokeKeepsBothEndsWithTheirLook()
        {
            var stroke = new SketchObject { Kind = SketchKind.Freehand, Color = "#FFDD504B", Width = 4, Pts = [0, 0, 10, 0, 20, 0, 30, 0, 40, 0, 50, 0, 60, 0] };
            var left = SketchShapes.Erase([stroke], new(30, 0), 5);
            Assert.Equal(2, left.Count);
            Assert.Equal([0, 0, 10, 0, 20, 0], left[0].Pts);
            Assert.Equal([40, 0, 50, 0, 60, 0], left[1].Pts);
            Assert.All(left, o => Assert.Equal(("#FFDD504B", 4.0), (o.Color, o.Width)));
        }

        [Fact]
        public void ARectangleGoesWholeWhenItsEdgeIsTouchedAndStaysWhenOnlyItsMiddleIs()
        {
            var box = new SketchObject { Kind = SketchKind.Rect, Width = 2, Pts = [0, 0, 100, 80] };
            Assert.Empty(SketchShapes.Erase([box], new(0, 40), 5));
            Assert.Same(box, Assert.Single(SketchShapes.Erase([box], new(50, 40), 5)));
        }

        [Theory]
        [InlineData(SketchKind.Rect, null, 50, 40, false)]
        [InlineData(SketchKind.Rect, "#66DD504B", 50, 40, true)]
        [InlineData(SketchKind.Rect, null, 101, 40, true)]
        [InlineData(SketchKind.Ellipse, null, 50, 40, false)]
        [InlineData(SketchKind.Ellipse, "#66DD504B", 50, 40, true)]
        [InlineData(SketchKind.Ellipse, "#66DD504B", 2, 2, false)]   // the corner of its box is outside it
        [InlineData(SketchKind.Line, null, 50, 40, true)]
        [InlineData(SketchKind.Line, null, 50, 60, false)]
        public void WhatAFingerPicks(SketchKind kind, string? fill, double x, double y, bool picked)
        {
            var shape = new SketchObject { Kind = kind, Width = 2, Fill = fill, Pts = [0, 0, 100, 80] };
            Assert.Equal(picked, SketchShapes.Hits(shape, new(x, y), 4));
        }

        [Fact]
        public void APolygonIsPickedByItsLastEdgeAndInsideOnlyWhenFilled()
        {
            var triangle = new SketchObject { Kind = SketchKind.Polygon, Width = 2, Pts = [0, 0, 100, 0, 100, 100] };
            Assert.True(SketchShapes.Hits(triangle, new(50, 50), 4));
            Assert.False(SketchShapes.Hits(triangle, new(80, 30), 4));
            triangle.Fill = "#66DD504B";
            Assert.True(SketchShapes.Hits(triangle, new(80, 30), 4));
        }

        [Fact]
        public void TheBoxAroundTextGrowsWithItsLines()
        {
            var label = new SketchObject { Kind = SketchKind.Text, Text = "abcde\nab", FontSize = 20, X = 10, Y = 30 };
            Assert.Equal(new Rect(10, 30, 60, 56), SketchShapes.Bounds(label));
        }

        [Theory]
        [InlineData("#FFFFFFFF", "#FFB8B8B8")]   // 255 * 184 / 255
        [InlineData("#FF000000", "#FF4D4D4D")]   // 77 of 255 toward white
        [InlineData("#FF50AEE8", "#FF50AEE8")]
        public void NearlyWhiteAndNearlyBlackLinesStayVisibleOnAnyPage(string drawn, string printed) =>
            Assert.Equal(printed, SketchShapes.Hex(SketchShapes.Readable(SketchShapes.ColorOf(drawn))));
    }
}
