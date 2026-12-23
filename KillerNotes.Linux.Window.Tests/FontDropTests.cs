using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Font files dropped on the Fonts card. A file manager can offer files that have no path on this computer,
    /// from a phone or a network place, and then the drop says it holds files and gives none.</summary>
    public sealed class FontDropTests
    {
        [Fact]
        public Task FilesWithoutAPathOnThisComputerAreLeftAlone() => RealWindow.Run(async real =>
        {
            Call(real, "OpenFontsDialog");
            var overlay = real.Named<Grid>("FontsOverlay");
            try
            {
                await real.Until(() => overlay.IsEffectivelyVisible && overlay.Bounds.Width > 0, "the Fonts card");
                real.Settle();
                var at = overlay.TranslatePoint(new Rect(overlay.Bounds.Size).Center, real.Window) ?? throw new InvalidOperationException("The Fonts card is not in the window.");

                bool asked = false;
                var item = new DataTransferItem();
                item.Set(DataFormat.File, () => { asked = true; return (IStorageItem?)null; });
                var parcel = new DataTransfer();
                parcel.Add(item);
                foreach (var step in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
                    real.Window.DragDrop(at, step, parcel, DragDropEffects.Copy, RawInputModifiers.None);
                real.Settle();

                Assert.True(asked, "The drop did not reach the Fonts card.");
                Assert.True(overlay.IsEffectivelyVisible);
            }
            finally
            {
                // The tests share one window, and an open card would take the clicks of the next one.
                Call(real, "HideFontsOverlay");
                await real.Until(() => !overlay.IsVisible, "the Fonts card to close");
            }
        });

        private static void Call(RealWindow real, string method)
        {
            var found = typeof(Shell.MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(nameof(Shell.MainWindow), method);
            found.Invoke(real.Window, null);
        }
    }
}
