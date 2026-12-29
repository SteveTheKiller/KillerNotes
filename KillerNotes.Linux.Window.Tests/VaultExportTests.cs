using Avalonia.Controls;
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
        public Task ARecordingIsBesideItsNoteWithItsWordsBelowTheLink() => RealWindow.Run(_ =>
        {
            KillerNotes.Services.Attachment Recording(byte last) => new(KillerNotes.Services.AttachmentKind.Recording, [.. "RIFF"u8, 9, 9, 9, last], 12_000);
            var (said, silent) = (Recording(1), Recording(2));
            KillerNotes.Services.NoteStore.KeepTranscript(said, "Bring the drill.");
            foreach (var (title, recording) in new[] { ("Said", said), ("Silent", silent) })
            {
                byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
                var note = KillerNotes.Documents.NoteNode.Create(KillerNotes.Documents.NodeKind.Section, KillerNotes.Documents.NoteNode.Create(KillerNotes.Documents.NodeKind.BlockUIContainer,
                    KillerNotes.Documents.NoteNode.Image(new KillerNotes.Documents.NotePicture(png, "png")).With("ToolTip", "kn-rec:" + recording.Hash)));
                KillerNotes.Services.NoteStore.SaveEditorState(KillerNotes.Services.NoteStore.Create(title), title, KillerNotes.Documents.NotePackage.Write(note), "", [], [recording]);
            }
            string folder = Path.Combine(Path.GetTempPath(), "kn-export-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var source = KillerNotes.Services.NoteStore.OpenVaultSource();
                KillerNotes.Services.VaultExporter.Export(folder, source.Notes, source, KillerNotes.Services.VaultExportText.From(KillerNotes.Services.LocaleManager.Loc), null, CancellationToken.None);
                Assert.Contains("[Recording 0:12](Said.assets/recording-1.wav)\r\n\r\nBring the drill.", File.ReadAllText(Path.Combine(folder, "Said.md")));
                Assert.True(File.Exists(Path.Combine(folder, "Said.assets", "recording-1.wav")));
                string report = File.ReadAllText(Path.Combine(folder, "export-report.md"));
                Assert.Contains("Recordings without a transcription: ", report);
                Assert.Contains("- Silent (Silent.md)", report);
                Assert.DoesNotContain("- Said (Said.md)", report);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        });

        [Fact]
        public Task EveryNoteIsWrittenToTheFolder() => RealWindow.Run(async real =>
        {
            real.WriteNote("goes out with the rest");
            string folder = Directory.CreateTempSubdirectory("kn-export-").FullName;
            var windows = RealWindow.Windows;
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
