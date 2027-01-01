using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using KillerNotes.Controls;

namespace KillerNotes.Screens
{
    /// <summary>
    /// The ink of Trash Polka or the film of Exposure behind the app, the same pictures as in the Windows app
    /// (Controls/TrashPolkaInk.cs, Controls/FilmInk.cs). They are drawn once for the size of the screen, on another thread.
    /// Until they are there, and after every change of size, the brushes show the plain color.
    /// </summary>
    internal sealed class Ink
    {
        /// <summary>The ground of a button that lets the picture show through.</summary>
        internal const string Button = "Button";

        /// <summary>How much smaller than in a window on a monitor the pictures are drawn.</summary>
        internal const double Scale = 0.8;

        // The theme's color below, which picture, and how strong it is.
        private readonly (string Name, string Ground, int Seed, double Strength)[] Parts;

        private static readonly (string Name, string Ground, int Seed, double Strength)[] Film =
        [
            ("PaneBrush", "PaneBrush", FilmInk.WindowSeed, FilmInk.ScreenOpacity),
            ("BackgroundBrush", "BackgroundBrush", FilmInk.WindowSeed, FilmInk.WindowOpacity),
            ("MenuBackgroundBrush", "MenuBackgroundBrush", FilmInk.CardSeed, FilmInk.CardOpacity),
        ];

        private static readonly (string Name, string Ground, int Seed, double Strength)[] Polka =
        [
            ("PaneBrush", "PaneBrush", TrashPolkaInk.WindowSeed, 0.13),
            ("BackgroundBrush", "BackgroundBrush", TrashPolkaInk.BackgroundSeed, TrashPolkaInk.BackgroundOpacity),
            ("MenuBackgroundBrush", "MenuBackgroundBrush", TrashPolkaInk.BackgroundSeed, TrashPolkaInk.PopupOpacity),
            (Button, "BackgroundBrush", TrashPolkaInk.WindowSeed, TrashPolkaInk.PaneOpacity),
        ];

        // The random numbers and the shared brushes of the drawing are for one thread at a time.
        private static readonly SemaphoreSlim OneAtATime = new(1);

        private readonly Palette _palette;
        private readonly Action<Exception> _log;
        private readonly Dictionary<string, ImageBrush> _brushes;
        private (PixelSize Size, double Scaling) _drawnFor;
        private CancellationTokenSource? _drawing;

        internal Ink(Palette palette, Action<Exception> log)
        {
            (_palette, _log, Parts) = (palette, log, palette.Theme == "Exposure" ? Film : Polka);
            _brushes = Parts.ToDictionary(p => p.Name, p => Plain(new ImageBrush(), p.Ground));
        }

        internal static bool Has(Palette palette) => palette.Theme is "TrashPolka" or "Exposure";
        internal bool IsFor(Palette palette) => (palette.Theme, palette.Accent) == (_palette.Theme, _palette.Accent);

        internal IBrush? this[string name] => _brushes.GetValueOrDefault(name);

        private ImageBrush Plain(ImageBrush brush, string ground)
        {
            var dot = new RenderTargetBitmap(new PixelSize(1, 1));
            using (var to = dot.CreateDrawingContext()) to.FillRectangle(_palette.Flat(ground), new(0, 0, 1, 1));
            brush.Stretch = Stretch.Fill;
            Swap(brush, dot);
            return brush;
        }

        // What was on the screen until now may still be in a frame that is being drawn.
        private static void Swap(ImageBrush brush, Bitmap picture)
        {
            var before = brush.Source as Bitmap;
            brush.Source = picture;
            if (before != null) DispatcherTimer.RunOnce(before.Dispose, TimeSpan.FromSeconds(2));
        }

        /// <summary>Draws the pictures for a screen of this size, unless they are for it already.</summary>
        internal async void Draw(Size size, double scaling)
        {
            var pixels = PixelSize.FromSize(size, scaling);
            // With the screen off, Android leaves a surface one pixel wide.
            if (pixels.Width < 100 || pixels.Height < 100 || _drawnFor == (pixels, scaling)) return;
            if (_drawnFor != default) foreach (var part in Parts) Plain(_brushes[part.Name], part.Ground);
            _drawnFor = (pixels, scaling);
            Stop();
            var stop = (_drawing = new()).Token;
            try
            {
                var pictures = await Task.Run(() => Pictures(size, pixels, scaling, stop), stop);
                if (stop.IsCancellationRequested) { foreach (var picture in pictures) picture.Dispose(); return; }
                for (int i = 0; i < Parts.Length; i++)
                {
                    var brush = _brushes[Parts[i].Name];
                    (brush.Stretch, brush.AlignmentX, brush.AlignmentY) = (Stretch.None, AlignmentX.Left, AlignmentY.Top);
                    Swap(brush, pictures[i]);
                }
            }
            catch (OperationCanceledException) { }
            // Without the pictures the theme has its plain colors, and everything works.
            catch (Exception ex) { _log(ex); }
        }

        /// <summary>Another theme took over.</summary>
        internal void Stop() => _drawing?.Cancel();

        private static Color Dark(double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), 0, 0, 0);

        private static GradientStops Stops(IEnumerable<(double At, Color Color)> steps)
        {
            var all = new GradientStops();
            foreach (var (at, color) in steps) all.Add(new GradientStop(color, at));
            return all;
        }

        /// <summary>The darkness toward the corners of whatever it fills: the screen, or a card.</summary>
        internal static IBrush Corners() => new RadialGradientBrush
        {
            GradientStops = Stops(FilmInk.Vignette.Select(s => (s.At, Dark(s.Alpha)))),
            Center = new(FilmInk.CenterX, FilmInk.CenterY, RelativeUnit.Relative), GradientOrigin = new(FilmInk.CenterX, FilmInk.CenterY, RelativeUnit.Relative),
            RadiusX = new(FilmInk.ReachX, RelativeUnit.Relative), RadiusY = new(FilmInk.ReachY, RelativeUnit.Relative),
        };

        // The damage, each picture once.
        private static readonly Dictionary<FilmInk.Picture, Bitmap> Damages = [];

        private static Bitmap Of(FilmInk.Picture picture)
        {
            lock (Damages)
            {
                if (Damages.TryGetValue(picture, out var made)) return made;
                var pixels = System.Runtime.InteropServices.GCHandle.Alloc(picture.Pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { return Damages[picture] = new(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul, pixels.AddrOfPinnedObject(), new PixelSize(picture.Wide, picture.High), new Vector(96, 96), picture.Wide * 4); }
                finally { pixels.Free(); }
            }
        }

        /// <summary>The light that leaked in, the cracked lens and its fungus over a screen or, much weaker, a card of this size.</summary>
        internal static void Damage(DrawingContext to, Size size, double strength)
        {
            using (to.PushClip(new Rect(size)))
                foreach (var part in FilmInk.Damage(size.Width, size.Height))
                    using (to.PushOpacity(strength * part.Strength))
                        to.DrawImage(Of(part.Picture), new Rect(0, 0, part.Picture.Wide, part.Picture.High), new Rect(part.X, part.Y, part.Wide, part.High));
        }

        /// <summary>The light on Exposure's film: the darkness toward the corners and the damage. The film's upper edge sinks into the dark,
        /// because a phone's title and buttons take the whole width there.</summary>
        private static void Light(DrawingContext to, Size size, Color ground)
        {
            double top = FilmInk.UpperEdgeHeight * Scale / TrashPolkaInk.Scale;
            to.FillRectangle(new ImmutableSolidColorBrush(ground, FilmCalmDark), new Rect(0, 0, size.Width, top));
            to.FillRectangle(Corners(), new Rect(size));
            Damage(to, size, 1);
        }

        // As in Controls/FilmCalm.cs, which looks at a window's controls and is not for a phone.
        private const double FilmCalmDark = 0.96;

        private Bitmap[] Pictures(Size size, PixelSize pixels, double scaling, CancellationToken stop)
        {
            OneAtATime.Wait(stop);
            var pieces = new Dictionary<int, RenderTargetBitmap>();
            try
            {
                // The film is tinted with the accent's dark fill.
                var color = _palette.Color(_palette.Theme == "Exposure" ? "PrimaryFillBaseBrush" : "PrimaryBrush");
                var accent = System.Windows.Media.Color.FromRgb(color.R, color.G, color.B);
                var dpi = new Vector(96 * scaling, 96 * scaling);
                foreach (int seed in Parts.Select(p => p.Seed).Distinct())
                {
                    stop.ThrowIfCancellationRequested();
                    var drawing = TrashPolkaInk.DrawFrozen(accent, new(Math.Ceiling(size.Width / Scale), Math.Ceiling(size.Height / Scale)), seed);
                    var piece = pieces[seed] = new RenderTargetBitmap(pixels, dpi);
                    using var to = piece.CreateDrawingContext();
                    using (to.PushTransform(Matrix.CreateScale(Scale, Scale))) drawing.Draw(to);
                }
                stop.ThrowIfCancellationRequested();
                var area = new Rect(size);
                return [.. Parts.Select(part =>
                {
                    var picture = new RenderTargetBitmap(pixels, dpi);
                    using var to = picture.CreateDrawingContext();
                    to.FillRectangle(_palette.Flat(part.Ground), area.Inflate(1));
                    // The part to show is counted in the picture's own pixels: all of them, or a fine screen gets a corner of it, enlarged.
                    using (to.PushOpacity(part.Strength)) to.DrawImage(pieces[part.Seed], new Rect(0, 0, pixels.Width, pixels.Height), area);
                    if (part.Seed == FilmInk.WindowSeed) Light(to, size, _palette.Color(part.Ground));
                    return (Bitmap)picture;
                })];
            }
            finally
            {
                foreach (var piece in pieces.Values) piece.Dispose();
                OneAtATime.Release();
            }
        }
    }
}
