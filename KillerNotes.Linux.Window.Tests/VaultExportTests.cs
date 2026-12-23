using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Exporting every note, from its shortcut to the files in the folder that was picked.</summary>
    public sealed class VaultExportTests
    {
        [Fact]
        public Task EveryNoteIsWrittenToTheFolder() => RealWindow.Run(async real =>
        {
            real.WriteNote("goes out with the rest");
            string folder = Directory.CreateTempSubdirectory("kn-export-").FullName;
            var windows = ((IClassicDesktopStyleApplicationLifetime)Avalonia.Application.Current!.ApplicationLifetime!).Windows;
            var answered = new HashSet<Avalonia.Controls.Window>();
            var answers = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            answers.Tick += async (_, _) =>
            {
                foreach (var dialog in windows.Where(w => w.IsVisible && w is FileDialog or ConfirmDialog).ToList())
                {
                    if (!answered.Add(dialog)) continue;
                    if (dialog is FileDialog picker) await picker.NavigateDirectoryAsync(folder);   // an empty folder, so it is the one picked
                    dialog.FindControl<Button>(dialog is FileDialog ? "AcceptButton" : "OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
            answers.Start();
            try
            {
                real.Press(Avalonia.Input.Key.E, Avalonia.Input.RawInputModifiers.Alt);
                await real.Until(() => real.Status.Contains(folder), "the export");
                Assert.Contains(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains("goes out with the rest"));
            }
            finally
            {
                answers.Stop();
                Directory.Delete(folder, recursive: true);
                real.Window.Activate();
                real.Settle();
            }
        });
    }
}
