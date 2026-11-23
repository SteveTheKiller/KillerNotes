using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerFamily.Controls;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Outside the note and the notes list, which scroll themselves, every view moved WPF's stock 48px a wheel
    /// notch, and the card drawer and the file dialog's folder tree less than that. A notch now moves 40px a
    /// line of Windows' wheel setting, 120px at the default 3.
    /// </summary>
    public sealed class WheelScrollTests
    {
        [Fact]
        public void ANotchMovesAPlainViewThreeWheelLines() => Sta.Run(() =>
        {
            WheelScroll.Register();
            var content = new Border { Height = 4000 };
            var sv = new ScrollViewer { CanContentScroll = false, Content = content };
            sv.Measure(new Size(400, 300));
            sv.Arrange(new Rect(0, 0, 400, 300));
            sv.UpdateLayout();
            Assert.True(sv.ScrollableHeight > 0);

            content.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.MouseWheelEvent });
            sv.UpdateLayout();
            Assert.Equal(120, sv.VerticalOffset, 1);
        });

        [Fact]
        public void TheStepFollowsTheWindowsSettingAndTheWheelsDelta()
        {
            Assert.Equal(240, WheelScroll.Step(120, 6, 800), 3);
            Assert.Equal(30, WheelScroll.Step(30, 3, 800), 3);
            Assert.Equal(760, WheelScroll.Step(120, -1, 800), 3);
            Assert.Equal(0, WheelScroll.Step(120, 0, 800), 3);
        }

        [Fact]
        public void TheAppRegistersTheWheelStepAtStartup()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "KillerNotes.csproj"))) dir = dir.Parent;
            Assert.Contains("WheelScroll.Register();", File.ReadAllText(Path.Combine(dir!.FullName, "App.xaml.cs")));
        }
    }
}
