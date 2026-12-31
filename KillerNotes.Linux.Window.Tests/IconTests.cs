using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerFamily.Controls;
using KillerNotes.Controls;
using KillerNotes.Controls.Sketch;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;
using ContextMenu = KillerFamily.Compat.ContextMenu;
using MenuItem = KillerFamily.Compat.MenuItem;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A button's icon says what the button does, and the same thing has the same icon wherever it stands.</summary>
    public sealed class IconTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

        private static object? Call(object on, string method, params object?[] with) => on.GetType().GetMethod(method, Hidden)!.Invoke(on, with);

        /// <summary>What the icon on it is known by: a Killer icon's name, a drawing's name, or a glyph's number. A Killer icon that
        /// stands for a glyph has both.</summary>
        private static List<string> Icons(Control on)
        {
            var known = new List<string>();
            void Add(object? part)
            {
                if (part is DrawnIcon) known.Add(typeof(DrawnIcon).GetField("_drawing", Hidden)!.GetValue(part)!.ToString()!);
                if ((part as TextBlock)?.Text is { Length: 1 } text && text[0] is >= '\uE000' and < '\uF900') known.Add(((int)text[0]).ToString("X4"));
                if (part is string { Length: 1 } code) known.Add(((int)code[0]).ToString("X4"));
            }
            foreach (var part in on.GetVisualDescendants().OfType<Control>().Where(c => c.IsVisible))
            {
                Add(part);
                if (part is not CutIcon icon) continue;
                if (icon.Icon is { Length: > 0 } name) known.Add(name);
                Add(icon.Source);
                Add(icon.Child);
            }
            return known;
        }

        /// <summary>Compares the icons of the buttons with these names, and keeps a picture of the window they are in and where in it they are.</summary>
        private static async Task<string> Wrong(RealWindow real, string place, Func<IEnumerable<Button>> among, params (string Name, string Icon)[] wanted)
        {
            await Task.Delay(400);
            real.Settle();
            string wrong = "", spots = "";
            TopLevel? top = null;
            foreach (var (name, icon) in wanted)
            {
                var button = among().FirstOrDefault(b => b.IsEffectivelyVisible && (b.Name == name || AutomationProperties.GetName(b) == name));
                if (button == null)
                {
                    wrong += $"{place}: no \"{name}\", only {string.Join(", ", among().Where(b => b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b)))}\n";
                    continue;
                }
                if (!Icons(button).Contains(icon)) wrong += $"{place}, {name}: {string.Join(", ", Icons(button))} and not {icon}\n";
                top = TopLevel.GetTopLevel(button)!;
                var at = button.TranslatePoint(new Point(), top)!.Value;
                spots += FormattableString.Invariant($"{name}|{at.X}|{at.Y}|{button.Bounds.Width}|{button.Bounds.Height}\n");
            }
            if (top != null && Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is { Length: > 0 } folder)
            {
                RealWindow.Shoot(place, top);
                File.WriteAllText(Path.Combine(folder, place + ".txt"), spots);
            }
            return wrong;
        }

        private static async Task Expect(RealWindow real, string place, TopLevel top, params (string Name, string Icon)[] wanted) =>
            None(await Wrong(real, place, () => top.GetVisualDescendants().OfType<Button>(), wanted));

        private static void None(string wrong) => Assert.True(wrong == "", wrong);

        private static async Task<string> WrongOnCard(RealWindow real, string place, ContextMenu card, params (string Name, string Icon)[] wanted)
        {
            card.PlacementTarget ??= real.Window;
            card.IsOpen = true;
            real.Settle();
            try { return await Wrong(real, place, () => card.GetVisualDescendants().OfType<Button>(), wanted); }
            finally { card.IsOpen = false; real.Settle(); }
        }

        private static async Task Card(RealWindow real, string place, ContextMenu card, params (string Name, string Icon)[] wanted) =>
            None(await WrongOnCard(real, place, card, wanted));

        [Fact]
        public Task OnTheRail() => RealWindow.Run(real => Expect(real, "rail", real.Window,
            ("OrganizeRailBtn", "folder-gear"), ("LineNumBtn", "list-numbered"),("OutlineRailBtn", "E8A4"), ("GraphRailBtn", "F0B9"), ("DensityBtn", "E8A1")));

        [Fact]
        public Task ARailButtonThatIsOnStandsOnThePickedColor() => RealWindow.Run(real =>
        {
            var button = real.Named<Button>("LineNumBtn");
            object? was = button.Tag;
            object? Piece() { real.Settle(); return button.GetVisualDescendants().OfType<KillerNotes.Controls.CutFace>().Single().CutFill; }
            try
            {
                button.Tag = null;
                Assert.NotSame(real.Window.FindResource("SelectionBg"), Piece());
                // The icon keeps its own colors, which can be read on every piece.
                button.Tag = "on";
                Assert.Same(real.Window.FindResource("SelectionBg"), Piece());
            }
            finally { button.Tag = was; }
            return Task.CompletedTask;
        });

        [Fact]
        public Task OnTheFormatBar() => RealWindow.Run(async real =>
        {
            real.WriteNote("a line");
            await Expect(real, "formatbar", real.Window, ("FmtBulletsBtn", "list"), ("FmtNumberingBtn", "list-numbered"));
        });

        [Fact]
        public Task OnTheKillculator() => RealWindow.Run(async real =>
        {
            Call(real.Window, "ToggleKalc");
            try { await Expect(real, "killculator", real.Window, ("Sum", "ED0E"), ("Equation", "ED0E")); }
            finally { Call(real.Window, "ToggleKalc"); await Task.Delay(400); real.Settle(); }
        });

        [Fact]
        public Task OnTheNoteCard() => RealWindow.Run(async real =>
        {
            real.WriteNote("a line");
            Call(real.Window, "FillNoteCard", real.Find<Control>().Select(c => c.DataContext).OfType<Note>().Where(n => n.Id == real.NoteId).Take(1).ToList());
            await Card(real, "note", real.Window.NoteCard, ("Export", "EDE1"), ("Duplicate", "F413"));
        });

        [Fact]
        public Task OnTheNewNoteCard() => RealWindow.Run(async real =>
        {
            var card = (ContextMenu)typeof(MainWindow).GetField("NewMenu", Hidden)!.GetValue(real.Window)!;
            await Card(real, "newnote", card, ("New note from template", "E8A5"));
        });

        [Fact]
        public Task OnATabsCard() => RealWindow.Run(async real =>
        {
            real.WriteNote("a line");
            Call(real.Window, "ShowTabCard", real.NoteId, real.Window, false);
            try
            {
                None(await Wrong(real, "tab", () => RealWindow.Shown<Button>().Where(b => b.Name == null), ("Close tab", "E8BB"), ("Close other tabs", "EA39")));
            }
            finally { real.Press(Avalonia.Input.Key.Escape); }
        });

        [Fact]
        public Task OnTheWindowsCard() => RealWindow.Run(real =>
            Card(real, "window", (ContextMenu)Call(real.Window, "BuildSystemMenu", false)!, ("Fullscreen", "FourCorners")));

        [Fact]
        public Task WhereABarIsHidden() => RealWindow.Run(async real =>
        {
            None(await WrongOnCard(real, "search", real.Window.BuildSearchIconCard(), ("Hide search bar", "HideBar"))
                + await WrongOnCard(real, "mentions", real.Window.BuildMentionsCard(), ("Hide this strip", "HideBar")));
        });

        [Fact]
        public Task OnTheGroupCard() => RealWindow.Run(async real =>
        {
            // From the list, not the screen: the notes of other tests can push the groups out of view.
            var group = real.Named<ListBox>("NotesList").Items.OfType<GroupHeader>().First(g => g.Path.Length > 0);
            Call(real.Window, "FillGroupCard", group);
            string wrong = await WrongOnCard(real, "group", real.Window.GroupCard, ("Group manager", "GroupsEdit"), ("Collapse", "E73F"));
            // Graph is in the drawer of hidden tiles, which opens beside the card.
            var card = real.Window.GroupCard;
            card.IsOpen = true;
            real.Settle();
            var driver = (CardBuilder.EditDriver)card.GetVisualDescendants().OfType<Control>().First(c => c.GetValue(CardBuilder.EditDriverProperty) is not null)
                .GetValue(CardBuilder.EditDriverProperty)!;
            try
            {
                driver.Editing(true);
                wrong += await Wrong(real, "group-hidden", () => RealWindow.Shown<Button>().Where(b => b.Name == null), ("Graph", "F0B9"));
            }
            finally { driver.Editing(false); card.IsOpen = false; real.Settle(); }
            None(wrong);
        });

        [Fact]
        public Task InTheNoteCardsGroupList() => RealWindow.Run(async real =>
        {
            real.WriteNote("a line");
            Call(real.Window, "FillNoteCard", real.Find<Control>().Select(c => c.DataContext).OfType<Note>().Where(n => n.Id == real.NoteId).Take(1).ToList());
            var card = real.Window.NoteCard;
            card.PlacementTarget ??= real.Window;
            card.IsOpen = true;
            real.Settle();
            try
            {
                card.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Group").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                // The rail has a Group manager too, with a name.
                None(await Wrong(real, "group-list", () => RealWindow.Shown<Button>().Where(b => b.Name == null), ("New group", "E8F4"), (real.Window.FindResource("Str_Ctx_ManageGroups")!.ToString()!.TrimEnd('.', '\u2026'), "GroupsEdit")));
            }
            finally { card.IsOpen = false; real.Settle(); }
        });

        [Fact]
        public Task OnTheSortCard() => RealWindow.Run(real => Card(real, "sort", (ContextMenu)Call(real.Window, "BuildSortCard")!, ("Title", "E97E"), ("Reverse order", "EC8F")));

        [Fact]
        public void OnTheSortButton() => Assert.Equal("\uE97E", MainWindow.SortGlyphFor("title"));

        [Fact]
        public Task OnTheEditorsCard() => RealWindow.Run(async real =>
        {
            real.WriteNote("# A heading");
            var preview = (MenuItem)typeof(MainWindow).GetField("PreviewMenuItem", Hidden)!.GetValue(real.Window)!;
            bool was = preview.IsVisible;
            preview.IsVisible = true;
            var kind = typeof(MainWindow).GetField("_docKind", Hidden)!;
            object plain = kind.GetValue(real.Window)!;
            kind.SetValue(real.Window, Enum.Parse(kind.FieldType, "Markdown"));   // the Markdown tiles show on a Markdown note only
            try
            {
                Call(real.Window, "FillEditorCard", false, true, true);
                await Card(real, "editor", (ContextMenu)typeof(MainWindow).GetField("EditorCard", Hidden)!.GetValue(real.Window)!,
                    ("Save as", "E792"), ("Preview", "F19D"), ("Numbered list", "NumberedLines"), ("Spelling", "Spelling"), ("Strikethrough", "Strikethrough"));
            }
            finally { preview.IsVisible = was; kind.SetValue(real.Window, plain); }
        });

        [Fact]
        public Task InThePasswordBox() => RealWindow.Run(async real =>
        {
            var dialog = new PasswordDialog("Unlock", "", "Unlock");
            dialog.Show();
            try
            {
                var eye = dialog.GetVisualDescendants().OfType<Button>().First(b => b.Name == "RevealButton");
                string wrong = await Wrong(real, "password-hidden", () => [eye], ("Show password", "E890"));
                var size = eye.Bounds.Size;
                Call(dialog, "Reveal_Click", eye, new Avalonia.Interactivity.RoutedEventArgs());
                wrong += await Wrong(real, "password-shown", () => [eye], ("Hide password", "EyeOff"));
                if (eye.Bounds.Size != size) wrong += $"the button went from {size} to {eye.Bounds.Size}\n";
                Call(dialog, "Reveal_Click", eye, new Avalonia.Interactivity.RoutedEventArgs());
                None(wrong + await Wrong(real, "password-again", () => [eye], ("Show password", "E890")));
            }
            finally
            {
                dialog.Close();
                await real.Until(() => !RealWindow.Windows.Contains(dialog), "the window to close");
            }
        });

        [Fact]
        public Task OnTheSketchPad() => RealWindow.Run(async real =>
        {
            Call(real.Window, "ShowSketchPad");
            await Task.Delay(800);
            real.Settle();
            var pad = RealWindow.Windows.OfType<SketchPadWindow>().Single();
            try
            {
                None(await Wrong(real, "sketchpad", () => pad.GetVisualDescendants().OfType<Button>(), ("Print to note (Ctrl+Enter)", "ED0E"), ("Clear all", "ED62"))
                    + await WrongOnCard(real, "sketch-empty", pad.BuildCanvasCard(null, false), ("Add image", "EB9F"), ("Clear all", "ED62"))
                    + await WrongOnCard(real, "sketch-text", pad.BuildCanvasCard(new SketchObject { Kind = SketchKind.Text, Text = "words", Pts = [10, 10] }, false), ("Edit text", "E933"))
                    + await WrongOnCard(real, "sketch-line", pad.BuildCanvasCard(new SketchObject { Kind = SketchKind.Line, Pts = [10, 10, 90, 90] }, false), ("Arc line", "ArcLine"), ("Duplicate", "F413"))
                    + await WrongOnCard(real, "sketch-picture", pad.BuildCanvasCard(new SketchObject { Kind = SketchKind.Image, Pts = [10, 10, 90, 90] }, false), ("Reset opacity", "E777")));
            }
            finally
            {
                pad.Close();
                await real.Until(() => !RealWindow.Windows.Contains(pad), "the sketch pad to close");
            }
        });

        [Fact]
        public Task OnTheDictationWindow() => RealWindow.Run(async real =>
        {
            real.WriteNote("a line");
            Call(real.Window, "OpenDictation");
            await Task.Delay(800);
            real.Settle();
            var pad = RealWindow.Windows.OfType<KillerNotes.Controls.Dictation.DictationWindow>().Single();
            try
            {
                await Expect(real, "dictation", pad, ("Print to note", "ED0E"));
                // A right-click selects the piece under it before the card opens.
                object wave = typeof(KillerNotes.Controls.Dictation.DictationWindow).GetField("_wave", Hidden)!.GetValue(pad)!;
                wave.GetType().GetProperty("SelectedSegment", Hidden)!.SetValue(wave, 0);
                await Card(real, "wave", pad.BuildWaveCard(), ("Clear slices", "E75C"));
            }
            finally
            {
                pad.Close();
                await real.Until(() => !RealWindow.Windows.Contains(pad), "dictation to close");
            }
        });

        [Fact]
        public Task OnTheGraphsCard() => RealWindow.Run(async real =>
        {
            var graph = new GraphWindow(_ => { }, _ => { }, -1, "Graph");
            graph.Show();
            await real.Until(() => graph.IsMoving, "the nodes to start moving");
            await real.Until(() => !graph.IsMoving, "the nodes to arrive");
            try
            {
                await Card(real, "graph", (ContextMenu)Call(graph, "BuildCanvasCard")!, ("Groups", "Groups"), ("Shape", "F158"));
                object node = ((System.Collections.IEnumerable)typeof(GraphWindow).GetField("_nodes", Hidden)!.GetValue(graph)!).Cast<object>().First();
                await Card(real, "graph-note", (ContextMenu)Call(graph, "BuildNodeCard", node)!, ("Copy link", "CopyLink"));
            }
            finally
            {
                graph.Close();
                await real.Until(() => !RealWindow.Windows.Contains(graph), "the graph to close");
            }
        });

        [Fact]
        public Task InTheDatabasesWindow() => RealWindow.Run(async real =>
        {
            var dialog = new DatabasesDialog();
            dialog.Show();
            try
            {
                None(await Wrong(real, "databases", () => dialog.GetVisualDescendants().OfType<Button>(), ("DeleteBtn", "E74D"))
                    + await WrongOnCard(real, "database", DatabasesDialog.BuildDbCard(new MenuItem(), new MenuItem(), new MenuItem(), new MenuItem(), new MenuItem()), ("Export", "EDE1")));
            }
            finally
            {
                dialog.Close();
                await real.Until(() => !RealWindow.Windows.Contains(dialog), "the window to close");
            }
        });

        [Fact]
        public Task InTheTagsWindow() => RealWindow.Run(async real =>
        {
            var dialog = new TagsDialog();
            dialog.Show();
            try { await Expect(real, "tags", dialog, ("Delete tag", "E74D")); }
            finally
            {
                dialog.Close();
                await real.Until(() => !RealWindow.Windows.Contains(dialog), "the window to close");
            }
        });
    }
}
