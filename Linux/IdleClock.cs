using Avalonia.Input;
using Avalonia.Interactivity;

namespace KillerNotes.Features.Security;

/// <summary>How long nothing was typed, clicked or moved in KillerNotes, for the idle lock (AutoLock.cs).</summary>
internal static class IdleClock
{
    private static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
    internal static TimeSpan Elapsed => Since.Elapsed;

    /// <summary>Called once at startup. Handled input counts too.</summary>
    internal static void Watch()
    {
        InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerMovedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
    }
}
