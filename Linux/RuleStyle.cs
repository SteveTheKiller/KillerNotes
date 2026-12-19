namespace KillerNotes.Services;

/// <summary>The brush a rule's line is drawn with in the rule flyout: upright bars, as in RuleAppearance.cs. In a
/// note the surface draws the line itself.</summary>
internal static class RuleStyle
{
    internal static IBrush Brush(RuleAppearance appearance)
    {
        var ink = new SolidColorBrush(appearance.Color);
        if (appearance.Pattern == TableLinePattern.Solid) return ink;
        bool dots = appearance.Pattern == TableLinePattern.Dotted;
        double run = appearance.Thickness * (dots ? 1 : 4), period = run + appearance.Thickness * (dots ? 1 : 2);
        var tile = new RelativeRect(0, 0, period, 1, RelativeUnit.Absolute);
        return new Avalonia.Media.DrawingBrush(new Avalonia.Media.GeometryDrawing { Brush = ink, Geometry = new Avalonia.Media.RectangleGeometry(new Rect(0, 0, run, 1)) })
        {
            TileMode = Avalonia.Media.TileMode.Tile, SourceRect = tile, DestinationRect = tile,
        };
    }
}
