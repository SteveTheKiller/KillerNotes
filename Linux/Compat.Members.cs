// The members and small types KillerNotes asks of WPF that the kit leaves to each app.
global using Selector = Avalonia.Controls.Primitives.SelectingItemsControl;
global using DragStartedEventHandler = System.EventHandler<Avalonia.Input.VectorEventArgs>;
global using DragCompletedEventHandler = System.EventHandler<Avalonia.Input.VectorEventArgs>;
global using GuidelineSet = KillerNotes.GuidelineSet;
global using GradientStopCollection = Avalonia.Media.GradientStops;
using System.Runtime.CompilerServices;
using Avalonia.VisualTree;

namespace System.Windows.Media.Media3D
{
    /// <summary>Nothing here is 3D, so no element is one.</summary>
    public abstract class Visual3D : AvaloniaObject;
}
namespace System.Windows.Media.Effects
{
    public enum RenderingBias { Performance, Quality }
}

namespace System.Windows.Interop
{
    public static class ComponentDispatcher
    {
        /// <summary>Whether a dialog is open, with the code that opened it still waiting on it.</summary>
        public static bool IsThreadModal =>
            (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows.Any(w => w.IsDialog) == true;
    }
}

namespace System.Windows.Documents
{
    /// <summary>Something drawn over another element, at its place and size.</summary>
    public abstract class Adorner : KillerFamily.Compat.DrawnElement
    {
        protected Adorner(Avalonia.Controls.Control adorned) => AdornerLayer.SetAdornedElement(this, AdornedElement = adorned);
        public Avalonia.Controls.Control AdornedElement { get; }
    }
}

namespace KillerNotes
{
    /// <summary>The lines WPF snaps to whole pixels. Avalonia snaps rectangles by itself, so these are only carried.</summary>
    public sealed record GuidelineSet(double[] X, double[] Y);

    public static class MemberExtensions
    {
        extension(KillerFamily.Compat.DrawingContext dc)
        {
            public void PushGuidelineSet(GuidelineSet _) => dc.PushTransform(new TranslateTransform());   // Pop takes one thing off, so one goes on
        }

        extension(AdornerLayer layer)
        {
            public void Add(System.Windows.Documents.Adorner adorner) => layer.Children.Add(adorner);
            public void Remove(System.Windows.Documents.Adorner adorner) => layer.Children.Remove(adorner);
        }

        // ---- Lists ----
        extension(Avalonia.Controls.Generators.ItemContainerGenerator generator)
        {
            public Avalonia.Controls.Control? ContainerFromItem(object item) => Owner(generator).ContainerFromItem(item);
        }
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_owner")]
        private static extern ref ItemsControl Owner(Avalonia.Controls.Generators.ItemContainerGenerator generator);

        extension(ListBoxItem row)
        {
            public EventHook<RoutedEventArgs> Selected { get => Turned(row, "selected", true); set { } }
            public EventHook<RoutedEventArgs> Unselected { get => Turned(row, "unselected", false); set { } }
        }
        private static EventHook<RoutedEventArgs> Turned(ListBoxItem row, string name, bool on) => new(row, name, handler =>
        {
            void On(object? s, AvaloniaPropertyChangedEventArgs e) { if (e.Property == ListBoxItem.IsSelectedProperty && row.IsSelected == on) handler(row, new RoutedEventArgs()); }
            row.PropertyChanged += On; return () => row.PropertyChanged -= On;
        });

        /// <summary>A named part of a row's template, looked for in the row itself.</summary>
        public static object? FindName(this Avalonia.Controls.Templates.IDataTemplate _, string name, Avalonia.Controls.Control row) =>
            row.GetVisualDescendants().OfType<Avalonia.Controls.Control>().FirstOrDefault(c => c.Name == name);

        // ---- Scrolling ----
        extension(Avalonia.Controls.ScrollChangedEventArgs e)
        {
            public double ExtentWidthChange => e.ExtentDelta.X;
            public double ViewportWidthChange => e.ViewportDelta.X;
            public double ViewportHeightChange => e.ViewportDelta.Y;
        }
        // The cursor theme's own pencil, as Windows hands out its pen; a crosshair where the theme has none.
        extension(Cursors) { public static KillerFamily.Compat.Cursor Pen => KillerNotes.Services.CursorTheme.Named("pencil", KillerNotes.Services.IconTheme.Scale) ?? Cursors.Cross; }
        extension(ToolTipService)
        {
            public static void SetInitialShowDelay(Avalonia.Controls.Control e, int milliseconds) => Avalonia.Controls.ToolTip.SetShowDelay(e, milliseconds);
            public static void SetShowDuration(Avalonia.Controls.Control e, int milliseconds) { }   // a tip stays here until the pointer leaves
        }
        extension(ScrollViewer viewer) { public double ExtentWidth => viewer.Extent.Width; }

        // ---- Text fields ----
        extension(Avalonia.Controls.TextBox box)
        {
            public static AvaloniaProperty SelectionTextBrushProperty => Avalonia.Controls.TextBox.SelectionForegroundBrushProperty;
            /// <summary>How strongly the selection is drawn. A box that sets none takes the theme's strength from its style.</summary>
            public double SelectionOpacity { get => KillerFamily.Compat.Wpf.GetSelectionOpacity(box); set => KillerFamily.Compat.Wpf.SetSelectionOpacity(box, value); }
            /// <summary>Where a character stands in the field, or an empty rectangle before the field has a template.</summary>
            public Rect GetRectFromCharacterIndex(int index)
            {
                var text = box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().FirstOrDefault();
                if (text == null || Avalonia.VisualExtensions.TransformToVisual(text, box) is not { } place) return default;
                return text.TextLayout.HitTestTextPosition(index).TransformToAABB(place);
            }
        }

        // ---- Drawing ----
        // Avalonia shares brushes freely and has no frozen ones, so a copy would be the same brush.
        extension(IBrush brush)
        {
            public bool IsFrozen => true;
            public bool CanFreeze => true;
            public IBrush Clone() => brush;
        }
        extension(DropShadowDirectionEffect shadow) { public System.Windows.Media.Effects.RenderingBias RenderingBias { get => default; set { } } }
        extension(Avalonia.Controls.Shapes.Shape shape)
        {
            public PenLineJoin StrokeLineJoin { get => shape.StrokeJoin; set => shape.StrokeJoin = value; }
            // One cap serves both ends here.
            public KillerFamily.Compat.PenLineCap StrokeStartLineCap { get => Cap(shape.StrokeLineCap); set => shape.StrokeLineCap = Cap(value); }
            public KillerFamily.Compat.PenLineCap StrokeEndLineCap { get => Cap(shape.StrokeLineCap); set => shape.StrokeLineCap = Cap(value); }
        }
        private static KillerFamily.Compat.PenLineCap Cap(Avalonia.Media.PenLineCap cap) => cap switch
        {
            Avalonia.Media.PenLineCap.Round => KillerFamily.Compat.PenLineCap.Round,
            Avalonia.Media.PenLineCap.Square => KillerFamily.Compat.PenLineCap.Square,
            _ => KillerFamily.Compat.PenLineCap.Flat,
        };
        private static Avalonia.Media.PenLineCap Cap(KillerFamily.Compat.PenLineCap cap) => cap switch
        {
            KillerFamily.Compat.PenLineCap.Round => Avalonia.Media.PenLineCap.Round,
            KillerFamily.Compat.PenLineCap.Square => Avalonia.Media.PenLineCap.Square,
            _ => Avalonia.Media.PenLineCap.Flat,
        };
    }
}
