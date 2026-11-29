using System;
using System.Linq;
using System.Windows;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The delete confirm promises the trash period Manage databases actually keeps.</summary>
    [Collection("Application resources")]
    public sealed class DeleteConfirmTextTests
    {
        [Fact]
        public void TheDeleteConfirmFollowsTheTrashPeriod() => Sta.RunApplication(() =>
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var previous = app.Resources.MergedDictionaries.ToArray();
            try
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/KillerNotes;component/Strings/en-US.xaml", UriKind.Relative)
                });
                Assert.Equal("It moves to the trash for 7 days. Ctrl+Z brings it back now.",
                    KillerNotes.Shell.MainWindow.DeleteNoteBody(7));
                Assert.Equal("It moves to the trash until you empty it. Ctrl+Z brings it back now.",
                    KillerNotes.Shell.MainWindow.DeleteNoteBody(0));
            }
            finally
            {
                app.Resources.MergedDictionaries.Clear();
                foreach (var dictionary in previous)
                    app.Resources.MergedDictionaries.Add(dictionary);
            }
        });
    }
}
