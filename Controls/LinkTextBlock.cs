using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;

namespace KillerNotes.Controls
{
    /// <summary>
    /// A TextBlock that works as a link, such as the About card's version, which opens the release
    /// notes, or a footer link (FooterLink.cs). A plain TextBlock with a click handler is not a tab stop and reads as static text, so
    /// keyboard and screen reader users could not open it (#22). This one is a tab stop, opens with
    /// Enter or Space, and reports a hyperlink whose invoke command runs <see cref="Invoked"/>.
    /// </summary>
    public class LinkTextBlock : TextBlock
    {
        public LinkTextBlock()
        {
            Focusable = true;
#if NET48
            // FocusVisualStyle is never null (WPF's dotted default fills it), so the family ring replaces
            // the default unless the link's style or markup chose its own.
            Loaded += (_, _) =>
            {
                if (System.Windows.DependencyPropertyHelper.GetValueSource(this, FocusVisualStyleProperty).BaseValueSource
                    == System.Windows.BaseValueSource.Default)
                    FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(this);
            };
#endif
        }

#if NET48
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            // A subclass misses the implicit TextBlock style in scope (as Glyph does), so it is referenced here.
            if (TemplatedParent == null && ReadLocalValue(StyleProperty) == System.Windows.DependencyProperty.UnsetValue)
                SetResourceReference(StyleProperty, typeof(TextBlock));
        }
#else
        // Avalonia matches styles by StyleKey, so a subclass names the TextBlock styles it takes.
        protected override Type StyleKeyOverride => typeof(TextBlock);
#endif

        /// <summary>The link's action, run by Enter, Space and the screen reader's invoke command. A footer
        /// link leaves it unset: FooterLink handles its keys, and the invoke command raises FooterLink's Click.</summary>
        public Action? Invoked { get; set; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Invoked == null || e.Handled || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            Invoked();
        }

        private void Invoke()
        {
            if (Invoked != null) Invoked();
            else if (KillerFamily.Controls.FooterLink.GetIsLink(this))
                RaiseEvent(new RoutedEventArgs(KillerFamily.Controls.FooterLink.ClickEvent, this));
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new LinkPeer(this);

        private sealed class LinkPeer : TextBlockAutomationPeer, IInvokeProvider
        {
            internal LinkPeer(LinkTextBlock owner) : base(owner) { }

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;
            protected override string GetClassNameCore() => nameof(LinkTextBlock);
            protected override bool IsControlElementCore() => true;
            protected override bool IsKeyboardFocusableCore() => Owner.Focusable && Owner.IsEnabled;

            public override object? GetPattern(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

            void IInvokeProvider.Invoke()
            {
                if (!IsEnabled()) throw new ElementNotEnabledException();
                ((LinkTextBlock)Owner).Invoke();
            }
        }
    }
}
