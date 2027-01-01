using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

// The app's half of the kit's Kit/Dialogs.cs.
namespace KillerNotes.Screens
{
    /// <summary>Something that covers the whole screen, with a title and a way back at the top.</summary>
    internal partial class Page : Surface
    {
        protected AppView App { get; }
        protected Kit K => App.Kit;
        protected Words W => App.Kit.W;

        protected Page(AppView app)
        {
            App = app;
            Background = app.Kit.Ground("BackgroundBrush");
            Cover(app.Kit.P);
        }

        /// <summary>Puts what was made on the page into the note, because the note is being saved or put away.
        /// False when that did not work.</summary>
        internal virtual bool Keep(bool say = false) => true;

        /// <summary>Whether something on it can still have a place in the open note, which then has to stay as it is.</summary>
        internal virtual bool HoldsNote => true;

        /// <summary>One step back inside of the page. False when the page itself closes.</summary>
        internal virtual bool StepBack() => false;

        private Tap? _copyright;

        /// <summary>Keeps the page clear of what the system draws, and of the keyboard.</summary>
        internal void Place()
        {
            Padding = _line != null ? new(App.Safe.Left, App.HeadTop, App.Safe.Right, App.Safe.Bottom) : App.Safe;
            _line?.Height = Math.Max(_lineHeight, App.Hole?.Bottom ?? 0);
            _copyright?.IsVisible = !App.IsKeyboardOpen;
            PlaceName();
        }

        private DockPanel? _line;
        private double _lineHeight;

        /// <summary>The line of buttons a page begins with, which can stand beside a camera.</summary>
        protected DockPanel TopLine(double height)
        {
            _lineHeight = height;
            return _line = new DockPanel { Height = Math.Max(height, App.Hole?.Bottom ?? 0), Margin = new(6, 0) };
        }

        private const double NameGap = 6;
        private Viewbox? _name;

        /// <summary>The title in the line at the top, behind the way back. It gets smaller where it does not fit.</summary>
        protected Control PageName(string title)
        {
            var heading = K.Text(title, 20, wrap: TextWrapping.NoWrap);
            heading.FontFamily = Kit.Sans;   // or it is measured in another one before it is on the screen
            AutomationProperties.SetHeadingLevel(heading, 1);
            _name = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = heading };
            PlaceName();
            return _name;
        }

        // Before the camera if it fits there, and otherwise behind it, where there is more room.
        private void PlaceName()
        {
            if (_name is not { Child: { } heading }) return;
            const double start = 6 + Kit.Finger;
            double gap = NameGap;
            if (App.Hole is { } hole)
            {
                heading.Measure(Size.Infinity);
                if (start + NameGap + heading.DesiredSize.Width > hole.Left) gap = hole.Right + NameGap - start;
            }
            _name.Margin = new(gap, 0, NameGap, 0);
        }

        protected void Open(string address) => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri("https://" + address));

        /// <summary>The icon of an opening screen with the name under it, in one piece. A phone on its side has no room for
        /// that, so there they stand in one line, and the page is told.</summary>
        protected Control Brand(Action<bool>? sideways = null)
        {
            // It takes 161 of the page's height, and reaches past that into the space over and under it.
            var tall = K.Brand(41.5, KillerFamily.Controls.WordmarkArtOpening.Own);
            tall.Margin = new(0, -23, 0, -13);
            var low = K.Brand(30);
            low.IsVisible = false;
            SizeChanged += (_, e) =>
            {
                bool isLow = e.NewSize.Height < 480 && e.NewSize.Width > e.NewSize.Height;
                (tall.IsVisible, low.IsVisible) = (!isLow, isLow);
                sideways?.Invoke(isLow);
            };
            return new Panel { HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, Children = { tall, low } };
        }

        /// <summary>What a phone has in place of the footer of the Windows app.</summary>
        protected Control Copyright()
        {
            var text = K.Text("© 2027 Steve the Killer", 13, "MutedTextBrush", TextWrapping.NoWrap);
            (text.FlowDirection, text.Opacity) = (FlowDirection.LeftToRight, 0.8);
            _copyright = K.Button(text, text.Text!, () => Open("thekiller.net"), 28);
            _copyright.Padding = new(12, 0);
            _copyright.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetControlTypeOverride(_copyright, Avalonia.Automation.Peers.AutomationControlType.Hyperlink);
            DockPanel.SetDock(_copyright, Dock.Bottom);
            return _copyright;
        }

        /// <summary>The title row and, below it, whatever scrolls.</summary>
        protected Control Titled(string title, Control content, params Control[] tools)
        {
            var top = TopLine(56);
            var back = K.IconButton("back", W["Ctx_NavBack"], () => { if (!StepBack()) App.Close(this); }, 18);
            DockPanel.SetDock(back, Dock.Left);
            top.Children.Add(back);
            foreach (var tool in tools) { DockPanel.SetDock(tool, Dock.Right); top.Children.Add(tool); }
            top.Children.Add(PageName(title));
            DockPanel.SetDock(top, Dock.Top);
            var scroll = new Scroller(new Border { Child = content, MaxWidth = 640, Padding = new(18, 0, 18, 24) });
            return new DockPanel { Children = { top, scroll } };
        }
    }

    internal static partial class Dialogs
    {
        /// <summary>Says something that has to be read. Back and a tap beside it put it away too, and don't count as that.</summary>
        internal static void Say(AppView app, string title, string body, Action read, Action closed)
        {
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            content.Children.Add(Answers(app.Kit.Act("tick", app.Kit.W["Btn_OK"], () => { app.Close(dialog); read(); })));
            app.Show(dialog, closed);
        }

        // Where the kit's theme card reads and keeps what was chosen.
        private static string? Kept(AppView app, string setting) => Palette.Kept(app.Settings, setting);
        private static void Keep(AppView app, string setting, string value) => Palette.Keep(app.Settings, setting, value);
    }
}
