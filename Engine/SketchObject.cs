using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using KillerNotes.Services;

namespace KillerNotes.Models
{
    // SketchPad object model. A sketch is a List<SketchObject>; it serializes to JSON
    // (DataContractJson, built into .NET) and rides the same per-note side table the old ink used.
    // Legacy ISF payloads still load: Deserialize detects them and EngineHost.ReadInk turns each
    // stroke into a Freehand object, so existing sketches keep working.

    public enum SketchKind { Freehand, Line, Arrow, Rect, Ellipse, Text, Image, Polygon }

    // One drawable object. A single flat DTO (Kind discriminates) keeps JSON round-tripping simple.
    // Pts holds x,y pairs: Freehand = every point; Line/Arrow/Rect/Ellipse = two defining corners
    // [x0,y0,x1,y1]. Text uses X,Y (+ FontSize, Bold); Image uses X,Y,W,H (or Backdrop = fill canvas).
    [DataContract]
    public sealed class SketchObject
    {
        [DataMember(Order = 0)] public SketchKind Kind { get; set; }
        [DataMember(Order = 1)] public string Color { get; set; } = "#FF50AEE8";
        [DataMember(Order = 2)] public double Width { get; set; } = 3;
        [DataMember(Order = 3)] public string? Fill { get; set; }          // null = no fill
        [DataMember(Order = 4)] public List<double> Pts { get; set; } = [];
        [DataMember(Order = 5)] public string? Text { get; set; }
        [DataMember(Order = 6)] public double FontSize { get; set; } = 24;
        [DataMember(Order = 7)] public bool Bold { get; set; }
        [DataMember(Order = 8)] public string? Img { get; set; }           // base64 PNG for Image kind
        [DataMember(Order = 9)] public double X { get; set; }
        [DataMember(Order = 10)] public double Y { get; set; }
        [DataMember(Order = 11)] public double W { get; set; }
        [DataMember(Order = 12)] public double H { get; set; }
        [DataMember(Order = 13)] public bool Backdrop { get; set; }
        [DataMember(Order = 14)] public double Opacity { get; set; } = 1;   // images; 0 (legacy/missing) reads as fully opaque

        // The decoded form of Img, so a canvas rebuild does not decode the PNG again: whatever the
        // app draws with, which is a BitmapImage on Windows. Not part of the saved document; it is
        // valid only while DecodedFrom is the same string as Img.
        internal string? DecodedFrom;
        internal object? Decoded;

        // The serializer builds objects without running the initializers above, so a payload
        // that leaves a member out (a hand-made or foreign .knote, a clipboard envelope) would
        // carry null points or a zero width. Fill those in with the defaults a new object has.
        [OnDeserialized]
        private void FillMissing(StreamingContext _)
        {
            Pts ??= [];
            Color ??= "#FF50AEE8";
            if (!(Width > 0)) Width = 3;
            if (!(FontSize > 0)) FontSize = 24;
        }

        public SketchObject Clone() => new()
        {
            Kind = Kind, Color = Color, Width = Width, Fill = Fill, Pts = [..Pts],
            Text = Text, FontSize = FontSize, Bold = Bold, Img = Img, X = X, Y = Y, W = W, H = H,
            Backdrop = Backdrop, Opacity = Opacity, DecodedFrom = DecodedFrom, Decoded = Decoded,
        };
    }

    /// <summary>A sketch as it is stored.</summary>
    internal static class SketchData
    {
        private static readonly DataContractJsonSerializer Ser = new(typeof(List<SketchObject>));

        internal static byte[] Serialize(IEnumerable<SketchObject> objs)
        {
            using var ms = new MemoryStream();
            Ser.WriteObject(ms, new List<SketchObject>(objs));
            return ms.ToArray();
        }

        // JSON (a serialized List) starts with '['; anything else is a legacy ISF ink payload.
        internal static List<SketchObject> Deserialize(byte[]? payload)
        {
            if (payload == null || payload.Length == 0) return [];
            if (LooksLikeJson(payload))
            {
                try
                {
                    using var ms = new MemoryStream(payload);
                    var objs = (List<SketchObject>?)Ser.ReadObject(ms) ?? [];
                    objs.RemoveAll(o => o == null);   // a null entry in the array has nothing to draw
                    return objs;
                }
                catch { /* corrupt JSON - fall through and try ISF */ }
            }
            return EngineHost.ReadInk(payload);
        }

        private static bool LooksLikeJson(byte[] b)
        {
            foreach (var t in b)
            {
                if (t is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t') continue;
                return t is (byte)'[' or (byte)'{';
            }
            return false;
        }
    }
}
