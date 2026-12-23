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
            typeof(Shell.MainWindow).GetMethod("OpenFontsDialog", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
            var overlay = real.Named<Grid>("FontsOverlay");
            await real.Until(() => overlay.IsEffectivelyVisible && overlay.Bounds.Width > 0, "the Fonts card");
            real.Settle();
            var at = overlay.TranslatePoint(new Rect(overlay.Bounds.Size).Center, real.Window)!.Value;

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
        });
    }
}
