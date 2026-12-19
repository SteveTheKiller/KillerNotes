using System.Runtime.Serialization.Json;
using System.Text;
using KillerNotes.Models;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>A sketch as it is stored. The same notepad is opened on Windows, Linux and the phone, so every
    /// system has to read what the others wrote.</summary>
    public sealed class SketchDataTests
    {
        /// <summary>Written by KillerNotes on Windows, whose serializer escapes every slash.</summary>
        private const string FromWindows =
            "[{\"Kind\":7,\"Color\":\"#FF50AEE8\",\"Width\":2.5,\"Fill\":null,\"Pts\":[1,2.25,-3,4E-05],\"Text\":\"Gr\u00f6\u00dfe \\/ 1\",\"FontSize\":24,\"Bold\":true,\"Img\":\"iVBO+A\\/8=\",\"X\":1,\"Y\":2,\"W\":3,\"H\":4,\"Backdrop\":true,\"Opacity\":0.5}]";

        [Fact]
        public void ASketchFromWindowsIsRead()
        {
            var o = Assert.Single(SketchData.Deserialize(Encoding.UTF8.GetBytes(FromWindows)));
            Assert.Equal(SketchKind.Polygon, o.Kind);
            Assert.Equal([1, 2.25, -3, 4E-05], o.Pts);
            Assert.Equal(("Gr\u00f6\u00dfe / 1", "iVBO+A/8=", 0.5), (o.Text, o.Img, o.Opacity));
            Assert.True(o.Bold && o.Backdrop);
        }

        [Fact]
        public void WindowsReadsASketchWrittenHere()
        {
            byte[] written = SketchData.Serialize(SketchData.Deserialize(Encoding.UTF8.GetBytes(FromWindows)));
            var windows = new DataContractJsonSerializer(typeof(List<SketchObject>));
            using var stream = new MemoryStream(written);
            using var again = new MemoryStream();
            windows.WriteObject(again, windows.ReadObject(stream)!);
            Assert.Equal(FromWindows, Encoding.UTF8.GetString(again.ToArray()));
        }

        [Fact]
        public void WhatASketchLeavesOutGetsItsDefault()
        {
            var read = SketchData.Deserialize(Encoding.UTF8.GetBytes("[{\"Kind\":1,\"Pts\":null,\"Color\":null,\"Width\":0},null,{\"Kind\":2}]"));
            Assert.Equal(2, read.Count);
            Assert.All(read, o => Assert.Equal(("#FF50AEE8", 3.0, 24.0, 0), (o.Color, o.Width, o.FontSize, o.Pts.Count)));
        }

        [Fact]
        public void APointThatIsNoNumberDoesNotLoseTheSketch()
        {
            byte[] written = SketchData.Serialize([new SketchObject { Pts = [1, double.NaN] }, new SketchObject { Text = "kept" }]);
            Assert.Equal("kept", SketchData.Deserialize(written)[1].Text);
        }
    }
}
