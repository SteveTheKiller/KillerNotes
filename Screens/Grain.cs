using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using A = Avalonia;
using M = Avalonia.Media;
using W = System.Windows.Media;

namespace KillerNotes.Screens
{
    /// <summary>The film grain of the Windows app over a ground: the same tile, made by the same code
    /// (Controls/GrainTexture.cs), as strong as the theme says. It lies under everything that is read.</summary>
    internal sealed class Grain : Control
    {
        internal const string Setting = "FilmGrain";

        private readonly M.ImageBrush? _tile;
        private readonly double _corner;

        internal Grain(Kit kit, double corner = 0)
        {
            (_corner, IsHitTestVisible, IsVisible) = (corner, false, kit.HasGrain);
            if (kit.P.GrainOpacity <= 0) return;
            _tile = new() { Source = TileOf(kit.P), TileMode = M.TileMode.Tile, Stretch = M.Stretch.Fill, Opacity = kit.P.GrainOpacity };
            M.RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        }

        /// <summary>Shows it or takes it away on everything there is, and on everything that comes.</summary>
        internal static void Turn(AppView app, bool on)
        {
            app.Settings.Set(Setting, on);
            app.Kit.HasGrain = on;
            foreach (var grain in app.GetVisualDescendants().OfType<Grain>()) grain.IsVisible = on;
        }

        private static Bitmap TileOf(Palette palette)
        {
            static W.Color Of(M.Color c) => W.Color.FromRgb(c.R, c.G, c.B);
            var lean = GrainTexture.LeanFor(Of(palette.Color("PrimaryBrush")), Of(palette.Color("BackgroundBrush")));
            int key = ((lean is { } c ? (c.R << 16) | (c.G << 8) | c.B : -1) + 1) * 2 + (palette.GrainHighlightsOnly ? 1 : 0);
            return GrainTexture.Cached(key, () => GrainTexture.Generate(lean, palette.GrainHighlightsOnly)).Picture;
        }

        public override void Render(M.DrawingContext to)
        {
            if (_tile?.Source is not Bitmap tile) return;
            // A phone is held closer than a monitor stands, so its specks are smaller. Each is a whole number
            // of the screen's own points, or they would be of different sizes.
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            double side = tile.PixelSize.Width * Math.Max(1, Math.Round(scaling * 0.75)) / scaling;
            _tile.DestinationRect = new(0, 0, side, side, A.RelativeUnit.Absolute);
            to.DrawRectangle(_tile, null, new A.Rect(Bounds.Size), _corner, _corner);
        }
    }

    /// <summary>A ground with the grain on it and, above that, its content.</summary>
    internal class Grained : Border
    {
        private Grain? _grain;

        /// <summary>Comes after the edge and the corners are set.</summary>
        internal void Cover(Kit kit)
        {
            if (_grain != null) VisualChildren.Remove(_grain);
            VisualChildren.Insert(0, _grain = new Grain(kit, Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left)));
        }

        protected override A.Size MeasureOverride(A.Size available)
        {
            _grain?.Measure(available);
            return base.MeasureOverride(available);
        }

        protected override A.Size ArrangeOverride(A.Size size)
        {
            _grain?.Arrange(new A.Rect(size).Deflate(BorderThickness));
            return base.ArrangeOverride(size);
        }
    }
}

// What Controls/GrainTexture.cs needs of the Windows app beyond what is in InkCanvas.cs and Flag.cs. Only the
// making of the tile is used here. Handing it to the Windows app's brushes and theme files goes nowhere.

namespace KillerNotes.Services
{
    internal static class ThemeManager
    {
        internal static event Action ThemeChanged { add { } remove { } }
    }
}

namespace System.Windows
{
    internal record struct Int32Rect(int X, int Y, int Width, int Height);

    internal sealed class ResourceDictionary : Dictionary<string, object?>
    {
        internal bool Contains(string key) => ContainsKey(key);
    }
}

namespace System.Windows.Data
{
    internal enum BindingMode { OneWay }

    internal sealed record Binding(string Path)
    {
        public object? Source { get; set; }
        public BindingMode Mode { get; set; }
    }

    internal static class BindingOperations
    {
        internal static bool IsDataBound(object target, object property) => false;
        internal static void SetBinding(object target, object property, Binding binding) { }
    }
}

namespace System.Windows.Media
{
    internal enum TileMode { Tile }
    internal enum BrushMappingMode { Absolute }
    internal enum PixelFormats { Bgra32 }

    internal static class Colors
    {
        internal static Color Gray { get; } = Color.FromRgb(128, 128, 128);
        internal static Color White { get; } = Color.FromRgb(255, 255, 255);
    }

    internal sealed class ImageBrush(Imaging.BitmapSource? picture = null) : Brush
    {
        internal static readonly object ImageSourceProperty = new();
        public Imaging.BitmapSource? ImageSource { get; set; } = picture;
        public TileMode TileMode { get; set; }
        public BrushMappingMode ViewportUnits { get; set; }
        public Rect Viewport { get; set; }
        public Stretch Stretch { get; set; }
        internal override M.IImmutableBrush Here => throw new NotSupportedException();
    }
}

namespace System.Windows.Media.Imaging
{
    internal abstract class BitmapSource
    {
        internal abstract Bitmap Picture { get; }
        public void Freeze() { }
    }

    internal sealed class WriteableBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format, object? palette) : BitmapSource
    {
        private readonly A.Media.Imaging.WriteableBitmap _picture = new(new A.PixelSize(width, height), new A.Vector(dpiX, dpiY), A.Platform.PixelFormat.Bgra8888, A.Platform.AlphaFormat.Unpremul);
        internal override Bitmap Picture => _picture;

        public void WritePixels(Int32Rect area, byte[] pixels, int stride, int offset)
        {
            _ = (format, palette);
            using var to = _picture.Lock();
            for (int y = 0; y < area.Height; y++) Runtime.InteropServices.Marshal.Copy(pixels, offset + y * stride, to.Address + y * to.RowBytes, area.Width * 4);
        }
    }
}
