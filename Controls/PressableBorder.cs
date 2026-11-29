using System;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace KillerNotes.Controls
{
    /// <summary>
    /// A Border that is pressed like a button: a color swatch or an accent dot. A plain Border has no
    /// automation peer, so a screen reader skipped these even when they took keyboard focus (#22).
    /// This one reports a button under its AutomationProperties.Name and answers the screen
    /// reader's invoke command through <see cref="Invoked"/>, the same action a click runs.
    /// </summary>
    public class PressableBorder : Border
    {
        /// <summary>The swatch's action, run by the screen reader's invoke command.</summary>
        public Action? Invoked { get; set; }

        protected override AutomationPeer OnCreateAutomationPeer() => new PressablePeer(this);

        private sealed class PressablePeer : FrameworkElementAutomationPeer, IInvokeProvider
        {
            internal PressablePeer(PressableBorder owner) : base(owner) { }

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
            protected override string GetClassNameCore() => nameof(PressableBorder);
            protected override bool IsControlElementCore() => true;
            protected override bool IsContentElementCore() => true;

            public override object? GetPattern(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

            void IInvokeProvider.Invoke()
            {
                if (!IsEnabled()) throw new ElementNotEnabledException();
                ((PressableBorder)Owner).Invoked?.Invoke();
            }
        }
    }
}
