using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The answer that deletes is red, not filled with the accent. Enter gives it only where Ctrl+Z or the trash
    /// brings everything back.</summary>
    public sealed class DeleteQuestionTests
    {
        [Fact]
        public Task ANoteThatGoesToTheTrashIsDeletedByEnter() => RealWindow.Run(async real =>
        {
            real.WriteNote("goes to the trash");
            real.Press(Key.S, RawInputModifiers.Control);
            long id = real.NoteId;
            await Ask(real, () => Call(real.Window, "DeleteNoteWithConfirm", Row(real, id)));
            Assert.Contains(NoteStore.ListTrash(), n => n.Id == id);
        });

        [Fact]
        public Task EnterKeepsWhatIsInTheTrash() => RealWindow.Run(async real =>
        {
            real.WriteNote("already in the trash");
            real.Press(Key.S, RawInputModifiers.Control);
            long id = real.NoteId;
            await Ask(real, () => Call(real.Window, "DeleteNoteWithConfirm", Row(real, id)));
            real.Settle();
            await Ask(real, () => Call(real.Window, "EmptyTrash_Click", null, null));
            Assert.Contains(NoteStore.ListTrash(), n => n.Id == id);
        });

        private static object Row(RealWindow real, long id) =>
            ((System.Collections.Generic.IEnumerable<KillerNotes.Models.Note>)typeof(MainWindow).GetField("_notes", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(real.Window)!).First(n => n.Id == id);

        private static void Call(object window, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, with);

        /// <summary>Asks, checks that the deleting answer is red, and presses Enter.</summary>
        private static async Task Ask(RealWindow real, System.Action question)
        {
            Color face = default;
            var answered = Answer();
            question();   // comes back once it is answered
            await answered;
            Assert.True(face.R > face.G + 60 && face.R > face.B + 60, $"The deleting answer is {face}.");

            async Task Answer()
            {
                ConfirmDialog? dialog = null;
                for (int i = 0; i < 100 && dialog == null; i++)
                {
                    await Task.Delay(30);
                    dialog = RealWindow.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                }
                await Task.Delay(200);
                if (dialog == null) throw new System.InvalidOperationException("Nothing was asked.");
                var ok = dialog.FindControl<Button>("OkButton")!;
                using (var picture = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(dialog)!)
                using (var pixels = picture.Lock())
                {
                    var at = ok.TranslatePoint(new Avalonia.Point(8, ok.Bounds.Height / 2), dialog)!.Value;
                    int start = (int)at.Y * pixels.RowBytes + (int)at.X * 4;
                    byte Part(int i) => System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, start + i);
                    bool blueFirst = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
                    face = Color.FromRgb(Part(blueFirst ? 2 : 0), Part(1), Part(blueFirst ? 0 : 2));
                }
                Avalonia.Headless.HeadlessWindowExtensions.KeyPress(dialog, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Avalonia.Headless.HeadlessWindowExtensions.KeyRelease(dialog, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            }
        }
    }
}
