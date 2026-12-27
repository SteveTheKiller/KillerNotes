using System.IO;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>App Settings' list of the speech models on this computer.</summary>
    public sealed class VoiceModelListTests
    {
        [Fact]
        public Task EveryModelShowsItsLanguageAndSizeAndCanBeRemoved() => RealWindow.Run(async real =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "kn-voices-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            void Put(string file, int mb) { using var f = File.Create(Path.Combine(folder, file)); f.SetLength(mb * 1048576L); }
            Put("ggml-base.en.bin", 3);
            Put("ggml-small.bin", 5);
            Put("ggml-tiny.bin.part", 2);
            string inUse = "";
            var list = new VoiceModelList(folder, path => Path.GetFileName(path) == inUse, path => !path.EndsWith(".part", StringComparison.Ordinal));
            var dialog = new AppSettingsDialog();
            dialog.VoiceModels.Children.Clear();
            dialog.VoiceModels.Children.Add(list);
            try
            {
                dialog.Show();
                bool Says(string text) => list.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Replace("\u2066", "").Replace("\u2069", "") == text);
                Button[] Removes() => [.. list.GetVisualDescendants().OfType<Button>()];
                await real.Until(() => Says("All languages, 2 MB, broken"), "the unfinished download is broken");
                Assert.True(Says("English, 3 MB"));
                Assert.True(Says("All languages, 5 MB"));
                Assert.True(Says("Total: 10 MB"));
                Assert.Equal(3, Removes().Length);

                // The one in use stays until dictation is done with it.
                inUse = "ggml-base.en.bin";
                await real.Until(() => Says("English, 3 MB, in use"), "the model in use says so");
                Assert.Equal([true, false, true], Removes().Select(b => b.IsEnabled));
                inUse = "";
                await real.Until(() => Removes().All(b => b.IsEnabled), "it can be removed afterwards");

                Assert.True(Says("A broken model can't be used. Remove it and download it again."));

                // Removing asks first, and a no leaves the model there.
                async Task Remove(int at, string answer)
                {
                    var answered = Answer();
                    Removes()[at].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // comes back once it is answered
                    await answered;
                    real.Settle();

                    async Task Answer()
                    {
                        ConfirmDialog? question = null;
                        for (int i = 0; i < 100 && question == null; i++)
                        {
                            await Task.Delay(30);
                            question = RealWindow.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                        }
                        if (question == null) throw new InvalidOperationException("Nothing was asked.");
                        await Task.Delay(200);
                        RealWindow.Shoot("voice-model-question", question);
                        question.FindControl<Button>(answer)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    }
                }
                await Remove(2, "CancelButton");
                Assert.True(File.Exists(Path.Combine(folder, "ggml-small.bin")));
                await Remove(2, "OkButton");
                Assert.False(File.Exists(Path.Combine(folder, "ggml-small.bin")));
                Assert.True(Says("Freed: 5 MB"));
                Assert.True(Says("Total: 5 MB"));
                while (Removes().Length > 0) await Remove(0, "OkButton");
                Assert.False(Says("A broken model can't be used. Remove it and download it again."));
                Assert.True(Says("None downloaded"));
                Assert.Empty(Directory.GetFiles(folder));
            }
            finally
            {
                // It fades out first, and until it is gone the next test's keys don't reach the main window.
                dialog.Close();
                await real.Until(() => !dialog.IsVisible, "App Settings to close");
                real.Window.Activate();
                real.Settle();
                Directory.Delete(folder, true);
            }
        });
    }
}
