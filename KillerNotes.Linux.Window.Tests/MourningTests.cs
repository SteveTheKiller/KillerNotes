using System.Reflection;
using Avalonia.Input;
using Avalonia.Media;
using KillerFamily.Compat;
using KillerFamily.Controls;
using KillerFamily.Theming;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>In seven of Mourning's eight colors the window is light and the note dark. All that is drawn in the note, and a note
    /// that is saved as a web page, has the note's colors.</summary>
    public sealed class MourningTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        private static Color Window(string key) => ((ISolidColorBrush)WpfExtensions.TryFindResource(Avalonia.Application.Current!, key)!).Color;
        private static Color Pane(string key) => ((ISolidColorBrush)PaneColors.Find(key)!).Color;

        [Fact]
        public Task TheDarkNoteInALightWindowHasItsOwnColors() => RealWindow.Run(real =>
        {
            var (before, accent) = (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Mourning));
            try
            {
                foreach (var color in new[] { Accent.Purple, Accent.Red, Accent.Yellow })
                {
                    ThemeManager.Apply(Theme.Mourning);
                    ThemeManager.ApplyAccent(Theme.Mourning, color);
                    Assert.Equal((Theme.Mourning, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Mourning)));
                    real.WriteNote("Get-Mailbox -Identity 'front desk' | Where-Object { $_.Size -gt 40 } # the big one");
                    real.Settle();
                    Color paper = Pane("PaneBrush"), words = Pane("TextBrush");
                    Assert.Equal(color == Accent.Purple, Window("TextBrush") == words);
                    Assert.Equal(words, ((ISolidColorBrush)real.Surface.Foreground!).Color);
                    Assert.Equal(words, ((ISolidColorBrush)real.Surface.TableLines!).Color);
                    Assert.Null(real.Surface.SelectionInk);
                    foreach (string key in new[] { "TextBrush", "Syn_Comment", "Syn_String", "Syn_Number", "Syn_Variable", "Syn_Type", "Syn_Operator", "Syn_Keyword" })
                        Assert.True(ColorContrast.Contrast(Window(key) == Window("TextBrush") ? words : Window(key), paper) >= 4.5, $"{key} in {color}");

                    // The theme's own color leaves no color in the text, so it follows the next theme.
                    real.Press(Key.A, RawInputModifiers.Control);
                    typeof(MainWindow).GetMethod("TextColorBtn_Click", Inside)!.Invoke(real.Window, [null, new Avalonia.Interactivity.RoutedEventArgs()]);
                    real.Settle();
                    var row = RealWindow.Shown<SwatchRow>().First();
                    ((Action<string>)typeof(SwatchRow).GetField("ColorChosen", Inside)!.GetValue(row)!)("");
                    real.Settle();
                    Assert.DoesNotContain("Foreground", real.Note);

                    string page = (string)typeof(MainWindow).GetMethod("DocumentToHtml", Inside)!.Invoke(real.Window, [real.Editor.Engine.Note, "x"])!;
                    Assert.Contains($"#{paper.R:X2}{paper.G:X2}{paper.B:X2}", page, StringComparison.OrdinalIgnoreCase);
                    real.Shoot($"mourning-{color}");
                }
            }
            finally
            {
                ThemeManager.ApplyAccent(Theme.Mourning, accent);
                ThemeManager.Apply(before);
                real.Settle();
            }
        });
    }
}
