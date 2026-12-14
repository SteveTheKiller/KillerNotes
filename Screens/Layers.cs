using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace KillerNotes.Screens
{
    /// <summary>Things that lie over each other. A screen reader only finds those that are in reach, as a finger
    /// does, and not what is behind a card or under the side panel.</summary>
    internal sealed class Layers : Grid
    {
        /// <summary>Whether something in it is in reach. Look has to be called when that changes.</summary>
        internal Func<Control, bool> Reaches { get; set; } = _ => true;

        internal void Look() => (ControlAutomationPeer.FromElement(this) as Peer)?.Look();

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(Layers layers) : ControlAutomationPeer(layers)
        {
            internal void Look() => InvalidateChildren();

            protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() =>
                [.. layers.Children.Where(c => c.IsVisible && layers.Reaches(c)).Select(CreatePeerForElement)];

            protected override bool IsControlElementCore() => false;
            protected override bool IsContentElementCore() => false;
        }
    }
}
