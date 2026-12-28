using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerNotes.Controls
{
    /// <summary>
    /// The plus on a new tab button, on whole pixels at every app size and display scale: both strokes as long and as thick as
    /// each other. A one unit thin shape loses a stroke where it falls between two rows of pixels.
    /// </summary>
    /// <remarks>
    /// Its color is BorderBrush, and its size is 11 by 11:
    ///   &lt;kc:PlusMark Width="11" Height="11" BorderBrush="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"/&gt;
    /// </remarks>
    public sealed class PlusMark : BorderBase
    {
        private (double X, double Y, double Unit) _drawn;

        public PlusMark()
        {
            IsHitTestVisible = false;
            // The button moves with the window's width without this being laid out again.
            LayoutUpdated += (_, _) => { if (RenderSize.Width > 0 && !At().Equals(_drawn)) InvalidateVisual(); };
        }

        /// <summary>Where the mark starts on the screen, in pixels, and how many of them one of its units is.</summary>
        private (double X, double Y, double Unit) At()
        {
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            // From right to left the button is mirrored.
            double way = across.X < corner.X ? -1 : 1;
            return (Math.Round(corner.X * dpi * way, 3), Math.Round(corner.Y * dpi, 3), Math.Round((across.X - corner.X) * way * dpi, 5));
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _drawn = At();
            var (x, y, unit) = _drawn;
            if (!(unit > 0)) return;
            double line = Math.Max(1, Math.Floor(unit + 0.001)), arm = Math.Max(1, Math.Floor((RenderSize.Width * unit - line) / 2 + 0.001)), size = 2 * arm + line;
            double left = Math.Round(x + (RenderSize.Width * unit - size) / 2), top = Math.Round(y + (RenderSize.Height * unit - size) / 2);
            void Px(double l, double t, double wide, double tall) =>
                drawingContext.DrawRectangle(BorderBrush, null, new Rect((left + l - x) / unit, (top + t - y) / unit, wide / unit, tall / unit));
#if NET48 || WINDOWS
            // The edges are on whole pixels already, and WPF's own rounding would move them.
            drawingContext.PushGuidelineSet(NoGuides);
#endif
            Px(0, arm, size, line);
            Px(arm, 0, line, arm);
            Px(arm, arm + line, line, arm);
#if NET48 || WINDOWS
            drawingContext.Pop();
#endif
        }

#if NET48 || WINDOWS
        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
#endif
    }
}
