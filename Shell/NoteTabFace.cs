using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    /// <summary>
    /// A note tab's face. The kit's TabSurfaceBorder is a Border, which has no automation peer, so
    /// JAWS, NVDA and Narrator never saw the tabs at all (#22). This face reports a tab item named
    /// after its note, says whether it is the open one, and opens it from the screen reader's own
    /// select command, as Enter and Space do.
    /// </summary>
    public sealed class NoteTabFace : TabSurfaceBorder
    {
        private NoteTab? _tab;
        private bool _wasActive;

        public NoteTabFace() => DataContextChanged += OnDataContextChanged;

        // Named in full: the Linux app's own AutomationPeer is Avalonia's, and the kit's tab face takes the WPF-shaped one.
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new NoteTabFacePeer(this);

        internal NoteTab? Tab => _tab;

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_tab != null) _tab.PropertyChanged -= OnTabChanged;
            _tab = e.NewValue as NoteTab;
            _wasActive = _tab?.IsActive ?? false;
            if (_tab != null) _tab.PropertyChanged += OnTabChanged;
        }

        // The strip raises one change for every property, so the selection is compared to the last one heard.
        private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
        {
            bool active = _tab?.IsActive ?? false;
            if (active == _wasActive) return;
            _wasActive = active;
#if NET48
            if (UIElementAutomationPeer.FromElement(this) is AutomationPeer peer)
            {
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !active, active);
                if (active) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
            }
#endif
        }

        internal void SelectFromAutomation()
        {
            if (_tab == null) return;
            for (DependencyObject? node = this; node != null; node = VisualTreeHelper.GetParent(node))
                if (node is NoteTabStrip strip) { strip.SelectFromAutomation(_tab.NoteId); return; }
        }

        private sealed class NoteTabFacePeer : System.Windows.Automation.Peers.FrameworkElementAutomationPeer, ISelectionItemProvider
        {
            internal NoteTabFacePeer(NoteTabFace owner) : base(owner) { }

            private NoteTabFace Face => (NoteTabFace)Owner;

            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore()
                => System.Windows.Automation.Peers.AutomationControlType.TabItem;
            protected override string GetClassNameCore() => nameof(NoteTabFace);
#if NET48
            protected override bool IsControlElementCore() => true;
            protected override bool IsContentElementCore() => true;
#endif

            public override object? GetPattern(PatternInterface patternInterface)
                => patternInterface == PatternInterface.SelectionItem ? this : base.GetPattern(patternInterface);

            bool ISelectionItemProvider.IsSelected => Face.Tab?.IsActive ?? false;
            IRawElementProviderSimple? ISelectionItemProvider.SelectionContainer => null;
            void ISelectionItemProvider.Select() => Face.SelectFromAutomation();
            void ISelectionItemProvider.AddToSelection() => Face.SelectFromAutomation();
            void ISelectionItemProvider.RemoveFromSelection() { }
        }
    }
}
