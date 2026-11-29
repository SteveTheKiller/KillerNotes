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

        protected override AutomationPeer OnCreateAutomationPeer() => new NoteTabFacePeer(this);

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
            if (UIElementAutomationPeer.FromElement(this) is AutomationPeer peer)
            {
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !active, active);
                if (active) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
            }
        }

        internal void SelectFromAutomation()
        {
            if (_tab == null) return;
            for (DependencyObject? node = this; node != null; node = VisualTreeHelper.GetParent(node))
                if (node is NoteTabStrip strip) { strip.SelectFromAutomation(_tab.NoteId); return; }
        }

        private sealed class NoteTabFacePeer : FrameworkElementAutomationPeer, ISelectionItemProvider
        {
            internal NoteTabFacePeer(NoteTabFace owner) : base(owner) { }

            private NoteTabFace Face => (NoteTabFace)Owner;

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;
            protected override string GetClassNameCore() => nameof(NoteTabFace);
            protected override bool IsControlElementCore() => true;
            protected override bool IsContentElementCore() => true;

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
