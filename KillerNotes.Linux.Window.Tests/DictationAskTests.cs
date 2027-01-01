using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Nothing that was said is thrown away without a question, and nothing is asked when it is in a note.</summary>
    public sealed class DictationAskTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static FieldInfo Of(object of, string name) => of.GetType().GetField(name, Inside)!;
        private static object? Get(object of, string name) => Of(of, name).GetValue(of);
        private static object? Call(object of, string name, params object?[] with) => of.GetType().GetMethod(name, Inside)!.Invoke(of, with);

        private static void Click(Button button)
        {
            Assert.True(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void Press(DictationWindow pad, string field) => Click((Button)Get(pad, field)!);

        private static async Task Wait(Func<bool> ready, string what)
        {
            for (int i = 0; i < 400 && !ready(); i++) await Task.Delay(20);
            Assert.True(ready(), "Waited for " + what);
        }

        private sealed class Microphone : IMicrophone
        {
            public double DelayMs => 0;
            public void Dispose() { }
            public string? Read(byte[] data) { Array.Fill(data, (byte)7); Thread.Sleep(5); return null; }
        }

        private static async Task Pad(string says, Func<RealWindow, DictationWindow, Task> what) => await RealWindow.Run(async real =>
        {
            var microphone = DictationRecorder.OpenMicrophone;
            DictationRecorder.OpenMicrophone = () => (new Microphone(), null);
            MainWindow.Recognize = (_, said, _) => { if (says.Length > 0) said(says, 300); return new(says, true); };
            try
            {
                real.WriteNote("where it was said ");
                Call(real.Window, "OpenDictation");
                var pad = (DictationWindow)Get(real.Window, "_dictation")!;
                await Task.Delay(400);
                try { await what(real, pad); }
                finally
                {
                    Of(pad, "_letGo")?.SetValue(pad, true);
                    pad.Close();
                    await Wait(() => !pad.IsVisible, "the window to close");
                }
            }
            finally { MainWindow.Recognize = null; DictationRecorder.OpenMicrophone = microphone; }
        });

        private static async Task Record(DictationWindow pad)
        {
            Press(pad, "_recordBtn");
            Assert.True(DictationRecorder.IsRecording);
            await Task.Delay(200);
            Press(pad, "_recordBtn");
            await Wait(() => !pad.IsTranscribing, "the words");
            Assert.NotNull(Get(pad, "_wav"));
        }

        /// <summary>Does it, and answers the question with a button or a key. What was asked, or null for no question.</summary>
        private static async Task<string?> Asked(Action act, string answer)
        {
            bool done = false;
            string? asked = null;
            var watch = Watch();
            act();   // comes back once it is answered
            await Task.Delay(300);
            done = true;
            await watch;
            return asked;

            async Task Watch()
            {
                while (!done)
                {
                    await Task.Delay(20);
                    if (RealWindow.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible) is not { } dialog) continue;
                    await Task.Delay(150);
                    asked = string.Join("\n", dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                    if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is { Length: > 0 } folder)
                        dialog.CaptureRenderedFrame()?.Save(Path.Combine(folder, "dictation-ask.png"));
                    if (answer == "Enter") dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    else if (answer == "Escape") dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    else Click(dialog.FindControl<Button>(answer)!);
                    for (int i = 0; i < 200 && dialog.IsVisible; i++) await Task.Delay(20);
                }
            }
        }

        private const string Keep = "CancelButton", Delete = "OkButton";

        [Theory]
        [InlineData("close", "Enter")]
        [InlineData("escape", "Escape")]
        [InlineData("x", Keep)]
        public Task ClosingItAsksBeforeARecordingIsLost(string how, string keep) => Pad("", async (_, pad) =>
        {
            await Record(pad);
            object? take = Get(pad, "_wav");
            void Close()
            {
                if (how == "escape") pad.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                else if (how == "x") Click(pad.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Close (Esc)"));
                else pad.Close();
            }
            Assert.Contains("This recording isn't in a note yet.", await Asked(Close, keep));
            Assert.True(pad.IsVisible);
            Assert.Same(take, Get(pad, "_wav"));

            Assert.NotNull(await Asked(Close, Delete));
            await Wait(() => !pad.IsVisible, "the window to close");
        });

        [Fact]
        public Task ClosingItWhileItRecordsAsksAndGoesOnWhenItIsKept() => Pad("", async (_, pad) =>
        {
            Press(pad, "_recordBtn");
            Assert.NotNull(await Asked(pad.Close, "Enter"));
            Assert.True(DictationRecorder.IsRecording);
            Assert.NotNull(await Asked(pad.Close, Delete));
            Assert.False(DictationRecorder.IsRecording);
        });

        [Theory]
        [InlineData("nothing")]
        [InlineData("printed")]
        [InlineData("embedded")]
        public Task NothingIsAskedWhenNothingIsLost(string what) => Pad("Call the dentist.", async (_, pad) =>
        {
            if (what != "nothing") await Record(pad);
            if (what == "printed") Press(pad, "_printBtn");
            if (what == "embedded") Press(pad, "_embedBtn");
            Assert.Null(await Asked(pad.Close, Keep));
            await Wait(() => !pad.IsVisible, "the window to close");
        });

        [Fact]
        public Task ATextTheNoteDidNotTakeIsStillAskedAbout() => Pad("Call the dentist.", async (real, pad) =>
        {
            await Record(pad);
            object? owner = Get(real.Window, "_dictationOwner");
            Of(real.Window, "_dictationOwner").SetValue(real.Window, "another notepad");
            Press(pad, "_printBtn");
            Of(real.Window, "_dictationOwner").SetValue(real.Window, owner);
            Assert.NotEqual("Printed to the note.", ((TextBlock)Get(pad, "_status")!).Text);
            Assert.Contains("This recording and its text aren't in a note yet.", await Asked(pad.Close, Keep));
        });

        [Fact]
        public Task RecordingAgainAsksAndTheTextOfTheFirstOneStaysAQuestion() => Pad("Call the dentist.", async (_, pad) =>
        {
            await Record(pad);
            object? take = Get(pad, "_wav");
            Assert.NotNull(await Asked(() => Press(pad, "_recordBtn"), "Escape"));
            Assert.False(DictationRecorder.IsRecording);
            Assert.Same(take, Get(pad, "_wav"));
            // So does opening one of the note's recordings over it.
            Assert.NotNull(await Asked(() => Assert.False(pad.LoadForEdit((byte[])take!, "another", 1, null)), Keep));

            Assert.Contains("This recording isn't in a note yet.", await Asked(() => Press(pad, "_recordBtn"), Delete));
            Assert.True(DictationRecorder.IsRecording);
            await Task.Delay(200);
            Call(pad, "ToggleRecord", false);
            Press(pad, "_embedBtn");
            Assert.Contains("This text isn't in a note yet.", await Asked(pad.Close, Keep));

            Press(pad, "_printBtn");
            Assert.Null(await Asked(() => Press(pad, "_recordBtn"), Keep));   // both are in the note
            Assert.True(DictationRecorder.IsRecording);
        });

        [Fact]
        public Task QuittingAsksToo() => Pad("", async (real, pad) =>
        {
            await Record(pad);
            Assert.NotNull(await Asked(real.Window.Close, Keep));
            Assert.True(real.Window.IsVisible);
            Assert.True(pad.IsVisible);

            // An update or an install closes the app without the window's own question.
            bool? ready = null;
            void Update() => ready = (bool)Call(real.Window, "ReadyToShutDown")!;
            Assert.NotNull(await Asked(Update, Keep));
            Assert.False(ready);
            Assert.NotNull(await Asked(Update, Delete));
            Assert.True(ready);
            Assert.Null(await Asked(Update, Keep));
            Call(real.Window, "QuitCalledOff");

            // A lock puts the window away with the recording in it.
            pad.Hide();
            Call(real.Window, "HoldDictation");
            Assert.NotNull(await Asked(Update, Keep));
            Assert.False(ready);
        });

        [Fact]
        public Task ACutOfARecordingTheNoteHasIsAskedAbout() => Pad("", async (_, pad) =>
        {
            await Record(pad);
            Press(pad, "_embedBtn");
            var take = (byte[])Get(pad, "_wav")!;
            Call(pad, "ApplyEdit", WavEdit.Remove(take, 0, 50), 0.0);
            string asked = await Asked(pad.Close, Keep) ?? "";
            Assert.Contains("Unsaved changes", asked);
            Assert.DoesNotContain("isn't in a note", asked);
            Assert.True(pad.IsVisible);

            Call(pad, "WaveAction", "undo");
            Assert.Same(take, Get(pad, "_wav"));
            Assert.Null(await Asked(pad.Close, Keep));   // it is as the note has it
            await Wait(() => !pad.IsVisible, "the window to close");
        });

        /// <summary>Its notepad is closed, so it can't go into its note, and a session that ends waits for no answer.</summary>
        [Fact]
        public Task TheSessionDoesNotEndOverARecordingThatALockPutAway() => Pad("", async (real, pad) =>
        {
            await Record(pad);
            pad.Hide();
            Call(real.Window, "HoldDictation");
            bool MayEnd() => (bool)Call(real.Window, "SessionMayEnd")!;
            Assert.False(MayEnd());
            Assert.NotNull(Get(pad, "_wav"));
            pad.LetGo();
            Assert.True(MayEnd());
        });
    }
}
