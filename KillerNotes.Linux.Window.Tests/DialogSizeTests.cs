using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using KillerFamily.Windowing;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Controls.Sketch;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>KillerNotes' own dialogs and tool windows are drawn at the app's size, as the kit's are.</summary>
    public sealed class DialogSizeTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, with);

        private static async Task<Size> At<T>(RealWindow real, double scale, Action open) where T : KillerFamily.Compat.Window
        {
            DialogScale.SetAppSize((MainWindow)real.Window, scale);
            Size size = default;
            await real.InDialog<T>(open, async box =>
            {
                Size last = default;
                for (int i = 0, still = 0; i < 200 && still < 8; i++)
                {
                    await Task.Delay(25);
                    still = box.ClientSize == last ? still + 1 : 0;
                    last = box.ClientSize;
                }
                size = last;
                Assert.Equal(scale, DialogScale.Drawn(box), 2);
                RealWindow.Shoot($"dialog-{typeof(T).Name}-{scale * 100:0}", box);
            });
            return size;
        }

        private static Task Follows<T>(Func<RealWindow, Action> opens, double tolerance = .04) where T : KillerFamily.Compat.Window => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            var screens = WorkAreaFit.Monitors;
            try
            {
                WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1400), 1)];
                var open = opens(real);
                Size normal = await At<T>(real, 1, open), large = await At<T>(real, 1.5, open), again = await At<T>(real, 1.5, open), after = await At<T>(real, 1, open);
                Assert.InRange(large.Width / normal.Width, 1.5 - tolerance, 1.5 + tolerance);
                Assert.InRange(large.Height / normal.Height, 1.5 - tolerance, 1.5 + tolerance);
                Assert.Equal(large, again);    // one that keeps its size doesn't grow at every opening
                Assert.Equal(normal, after);
            }
            finally
            {
                DialogScale.SetAppSize(main, 1);
                WorkAreaFit.Monitors = screens;
            }
        });

        [Fact]
        public Task AppSettings() => Follows<AppSettingsDialog>(real => () => real.Press(Key.OemComma, RawInputModifiers.Control));

        [Fact]
        public Task Backups() => Follows<BackupDialog>(real => () => Call(real, "BackupWarning_Click", null, null));

        [Fact]
        public Task History() => Follows<HistoryDialog>(real => () => Call(real, "OpenHistory", real.NoteId));

        [Fact]
        public Task Tags() => Follows<TagsDialog>(real => () => Call(real, "OpenTagsDialog"));

        [Fact]
        public Task ALink() => Follows<InputDialog>(real => () => real.Press(Key.K, RawInputModifiers.Control));

        [Fact]
        public Task Databases() => Follows<DatabasesDialog>(real => () => new DatabasesDialog { Owner = (MainWindow)real.Window }.ShowDialog());

        [Fact]
        public Task APassword() => Follows<PasswordDialog>(real => () => new PasswordDialog("Unlock", "It is locked.", "Unlock") { Owner = (MainWindow)real.Window }.ShowDialog());

        [Fact]
        public Task AColor() => Follows<ColorPickerDialog>(real => () => new ColorPickerDialog((MainWindow)real.Window, Avalonia.Media.Colors.Red).ShowDialog());

        [Fact]
        public Task ATablesLook() => Follows<TableStyleDialog>(real => () => new TableStyleDialog(new TableAppearance(), [null, 120], 0, TableSizingMode.Keep) { Owner = (MainWindow)real.Window }.ShowDialog());

        [Fact]
        public Task SpeechModels() => Follows<WhisperModelDialog>(real => () => Call(real, "SpeechModel_Click", null, null));

        [Fact]
        public Task AQuickNote() => Follows<QuickNoteWindow>(real => () => ((MainWindow)real.Window).ShowQuickNote());

        [Fact]
        public Task Dictation() => Follows<DictationWindow>(real => () => Call(real, "OpenDictation"));

        [Fact]
        public Task TheSketchPad() => Follows<SketchPadWindow>(real => () => Call(real, "ShowSketchPad"));

        /// <summary>The pad takes the size of a sketch that is opened again, so the whole of it shows at every app size.</summary>
        [Theory]
        [InlineData(1)]
        [InlineData(1.25)]
        public Task ASketchOpensWhole(double scale) => RealWindow.Run(async real =>
        {
            DialogScale.SetAppSize((MainWindow)real.Window, scale);
            try
            {
                await real.InDialog<SketchPadWindow>(() => Call(real, "ShowSketchPad"), async pad =>
                {
                    await Task.Delay(500);
                    pad.LoadObjects([], 640, 380);
                    await Task.Delay(700);
                    var view = (ScrollViewer)typeof(SketchPadWindow).GetField("_zoomHost", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pad)!;
                    Assert.InRange(view.Viewport.Width, 638, 642);
                    Assert.InRange(view.Viewport.Height, 378, 382);
                });
            }
            finally { DialogScale.SetAppSize((MainWindow)real.Window, 1); }
        });

        [Fact]
        public Task TheGroupManager() => Follows<GroupManagerWindow>(real => () => Call(real, "OpenGroupManager", (string?)null));
    }
}
