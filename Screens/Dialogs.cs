using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace KillerNotes.Screens
{
    /// <summary>Something that covers the whole screen, with a title and a way back at the top.</summary>
    internal class Page : Surface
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

        /// <summary>The big icon and the wordmark of an opening screen. A phone on its side has no room for
        /// that, so there they stand small in one line, and the page is told.</summary>
        protected Control Brand(Action<bool>? sideways = null)
        {
            var icon = Kit.AppIcon(96);
            var brand = new StackPanel { Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, Children = { icon, K.Wordmark(30) } };
            SizeChanged += (_, e) =>
            {
                bool isLow = e.NewSize.Height < 480 && e.NewSize.Width > e.NewSize.Height;
                brand.Orientation = isLow ? Orientation.Horizontal : Orientation.Vertical;
                icon.Width = icon.Height = isLow ? 44 : 96;
                sideways?.Invoke(isLow);
            };
            return brand;
        }

        /// <summary>What a phone has in place of the footer of the Windows app.</summary>
        protected Control Copyright()
        {
            var text = K.Text("© 2026 Steve the Killer", 13, "MutedTextBrush", TextWrapping.NoWrap);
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

        protected TextBlock Heading(string text)
        {
            var heading = K.Text(text, 14, "PrimaryBrush");
            heading.Margin = new(0, 18, 0, 2);
            AutomationProperties.SetHeadingLevel(heading, 2);
            return heading;
        }

        /// <summary>One setting: what it is, what that means, and its control at the end.</summary>
        protected Border Line(string title, string? hint, Control? control, Action? pressed = null)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(title) } };
            if (hint != null) { var small = K.Text(hint, 12.5, "DimTextBrush"); small.Margin = new(0, 2, 0, 0); words.Children.Add(small); }
            var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Children = { words } };
            if (control != null) { Grid.SetColumn(control, 1); row.Children.Add(control); }
            Control content = row;
            if (pressed != null)
            {
                var tap = K.Button(row, title, pressed, 50);
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                tap.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                content = tap;
            }
            return new Border { Child = content, MinHeight = 52, Padding = new(0, 3), BorderBrush = K.P.Flat("CardBorderBrush"), BorderThickness = new(0, 0, 0, 1) };
        }

        protected Control Choice(string value) => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { K.Text(value, 15, "MutedTextBrush"), K.Icon("down", 11, "MutedTextBrush") },
        };
    }

    /// <summary>A card in the middle of the screen. Touching beside it closes it.</summary>
    internal sealed class Dialog : Panel
    {
        internal Dialog(AppView app, Control content, bool atBottom = false, bool scrolls = true)
        {
            var scrim = new Border { Background = new SolidColorBrush(Colors.Black, 0.55) };
            scrim.Tapped += (_, _) => app.Close(this);
            Children.Add(scrim);
            Card = app.Kit.Card(scrolls ? new Scroller(content, new(Kit.CardPadding), new(app.Kit.CardCorner)) : content);
            Card.Margin = new(app.Safe.Left + 18, app.Safe.Top + 18, app.Safe.Right + 18, app.Safe.Bottom + 18);
            Card.HorizontalAlignment = HorizontalAlignment.Stretch;
            Card.VerticalAlignment = atBottom ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            Children.Add(Card);
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        }

        internal Border Card { get; }
    }

    internal static class Dialogs
    {
        private static StackPanel Head(Kit k, string title, string? body)
        {
            var head = new StackPanel { Spacing = 8, Margin = new(4, 2, 4, 0) };
            var text = k.Text(title, 18);
            AutomationProperties.SetHeadingLevel(text, 1);
            head.Children.Add(text);
            if (!string.IsNullOrEmpty(body)) head.Children.Add(k.Text(body, 14.5, "MutedTextBrush"));
            return head;
        }

        internal static StackPanel Answers(params Control[] buttons)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 4, Margin = new(0, 14, 0, 0) };
            row.Children.AddRange(buttons);
            return row;
        }

        // The answer that deletes is at the end of the card and Cancel at its start, so a thumb can't hit the wrong one.
        private static Grid Apart(Tap cancel, Tap delete)
        {
            (cancel.HorizontalAlignment, delete.HorizontalAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Right);
            Grid.SetColumn(delete, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 24, Margin = new(0, 14, 0, 0), Children = { cancel, delete } };
        }

        internal static Tap Cancel(AppView app, Action action) => app.Kit.Act("close", app.Kit.W["Btn_Cancel"], action, "MutedTextBrush");

        /// <summary>A yes or no question. The other button and Back both mean no. A yes with the trash can deletes, and is red.</summary>
        internal static Task<bool> Ask(AppView app, string title, string? body, string icon, string yes)
        {
            var done = new TaskCompletionSource<bool>();
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            bool answer = false;
            void Yes() { answer = true; app.Close(dialog); }
            var cancel = Cancel(app, () => app.Close(dialog));
            content.Children.Add(icon == "trash" ? Apart(cancel, app.Kit.Danger(icon, yes, Yes)) : Answers(cancel, app.Kit.Act(icon, yes, Yes)));
            app.Show(dialog, () => done.TrySetResult(answer));
            return done.Task;
        }

        /// <summary>Says something that has to be read. Back and a tap beside it put it away too, and don't count as that.</summary>
        internal static void Say(AppView app, string title, string body, Action read, Action closed)
        {
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            content.Children.Add(Answers(app.Kit.Act("tick", app.Kit.W["Btn_OK"], () => { app.Close(dialog); read(); })));
            app.Show(dialog, closed);
        }

        /// <summary>Asks for a line of text. Null when it was called off. Check returns what is wrong with
        /// an answer, or null.</summary>
        internal static Task<string?> Line(AppView app, string title, string text, string yes, Func<string, string?>? check = null, string? body = null, string placeholder = "")
        {
            var done = new TaskCompletionSource<string?>();
            var k = app.Kit;
            var content = Head(k, title, body);
            var dialog = new Dialog(app, content);
            var box = k.Box(placeholder);
            box.Text = text;
            AutomationProperties.SetName(box, title);
            var wrong = k.Text("", 13.5, "WarnBrush");
            wrong.IsVisible = false;
            string? answer = null;
            void Accept()
            {
                string value = (box.Text ?? "").Trim();
                if (check?.Invoke(value) is { } problem) { wrong.Text = problem; wrong.IsVisible = true; return; }
                answer = value;
                app.Close(dialog);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Accept(); } };
            content.Children.Add(k.Field(box));
            content.Children.Add(wrong);
            content.Children.Add(Answers(Cancel(app, () => app.Close(dialog)), k.Act("tick", yes, Accept)));
            app.Show(dialog, () => done.TrySetResult(answer));
            box.SelectAll();
            Kit.Focus(box);
            return done.Task;
        }

        /// <summary>A list to choose one from. Each choice closes the card and then does its work.</summary>
        internal static Dialog List(AppView app, string title, IEnumerable<(string Text, string? Icon, bool IsChosen, Action Action)> choices, string? body = null)
        {
            var content = Head(app.Kit, title, body);
            var dialog = new Dialog(app, content);
            var rows = new StackPanel();
            foreach (var (text, icon, isChosen, action) in choices)
            {
                var row = app.Kit.Row(text, () => { app.Close(dialog); action(); }, icon, isChosen);
                if (isChosen) row.Loaded += (_, _) => row.BringIntoView();
                rows.Children.Add(row);
            }
            content.Children.Add(rows);
            app.Show(dialog);
            return dialog;
        }

        /// <summary>A card with the caller's own content below its title. What is beside or below the content
        /// stays in sight while the content scrolls.</summary>
        internal static Dialog Custom(AppView app, string title, Control content, string? body = null, Action? closed = null, Control? beside = null, Control? below = null, double width = 420)
        {
            var head = Head(app.Kit, title, body);
            Panel all = head;
            if (beside == null && below == null) head.Children.Add(content);
            else
            {
                DockPanel.SetDock(head, Dock.Top);
                head.Margin = new(4, 2, 4, 8);
                var both = new DockPanel { Children = { head } };
                // What scrolls reaches the edges of the card, and its shadow too. With something below, it ends there.
                double room = Kit.CardPadding, end = room, round = app.Kit.CardCorner;
                if (below != null)
                {
                    (end, round) = (0, 0);
                    var foot = new Border { BorderBrush = app.Kit.P["MenuBorderBrush"], BorderThickness = new(0, 1, 0, 0), Margin = new(-room, 0), Padding = new(room, 4, room, 0), Child = below };
                    DockPanel.SetDock(foot, Dock.Bottom);
                    both.Children.Add(foot);
                }
                var columns = new Grid { ColumnDefinitions = new("*,Auto") };
                columns.Children.Add(new Scroller(content, new(room, 0, beside == null ? room : 6, end), new(0, 0, beside == null ? round : 0, round)) { Margin = new(-room, 0, beside == null ? -room : 0, -end) });
                if (beside != null)
                {
                    var edge = new Border { BorderBrush = app.Kit.P["MenuBorderBrush"], BorderThickness = new(1, 0, 0, 0), Child = new Scroller(beside, new(6, 0, room, end), new(0, 0, round, 0)) { Margin = new(0, 0, -room, -end) } };
                    Grid.SetColumn(edge, 1);
                    columns.Children.Add(edge);
                }
                both.Children.Add(columns);
                all = both;
            }
            var dialog = new Dialog(app, all, scrolls: beside == null && below == null);
            dialog.Card.MaxWidth = width;
            app.Show(dialog, closed);
            return dialog;
        }
    }
}
