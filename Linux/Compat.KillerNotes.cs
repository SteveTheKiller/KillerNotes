// What KillerNotes asks of WPF beyond the family compat layer in Kit.
// Controls with a peer of their own (PressableBorder and the like) build it on Avalonia's.
global using AutomationPeer = Avalonia.Automation.Peers.AutomationPeer;
global using AutomationControlType = Avalonia.Automation.Peers.AutomationControlType;
global using FrameworkElementAutomationPeer = KillerFamily.Compat.ElementPeer;
global using static KillerNotes.InheritedNames;

namespace KillerNotes
{
    /// <summary>Properties every WPF element inherits, which the kit's footer names without saying whose they are.</summary>
    internal static class InheritedNames
    {
        internal static AvaloniaProperty VisibilityProperty => KillerFamily.Compat.Wpf.VisibilityProperty;
        internal static AvaloniaProperty ToolTipProperty => ToolTip.TipProperty;
    }
}
namespace Microsoft.Win32
{
    // Lock now's "lock with the computer" (Shell/LockNow.cs), told by the desktop's bus instead of Windows (ScreenLock.cs).
    public enum SessionSwitchReason { SessionLock, SessionUnlock }
    public sealed class SessionSwitchEventArgs(SessionSwitchReason reason) : EventArgs { public SessionSwitchReason Reason => reason; }
    public delegate void SessionSwitchEventHandler(object sender, SessionSwitchEventArgs e);
    public enum PowerModes { Resume, StatusChange, Suspend }
    public sealed class PowerModeChangedEventArgs(PowerModes mode) : EventArgs { public PowerModes Mode => mode; }
    public delegate void PowerModeChangedEventHandler(object sender, PowerModeChangedEventArgs e);

    /// <summary>The lock, the coming sleep and the wake are told; nothing here asks about the unlock.</summary>
    public static class SystemEvents
    {
        private static SessionSwitchEventHandler? _switch;
        private static PowerModeChangedEventHandler? _power;
        static SystemEvents()
        {
            KillerNotes.ScreenLock.Locked += () => _switch?.Invoke(typeof(SystemEvents), new(SessionSwitchReason.SessionLock));
            KillerNotes.ScreenLock.Sleeping += () => _power?.Invoke(typeof(SystemEvents), new(PowerModes.Suspend));
            KillerNotes.ScreenLock.Woke += () => _power?.Invoke(typeof(SystemEvents), new(PowerModes.Resume));
        }
        public static event SessionSwitchEventHandler? SessionSwitch { add { _switch += value; KillerNotes.ScreenLock.Watch(); } remove => _switch -= value; }
        public static event PowerModeChangedEventHandler? PowerModeChanged { add { _power += value; KillerNotes.ScreenLock.Watch(); } remove => _power -= value; }
    }
}
