using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class NewNoteButtonThemeTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NewNoteUsesGrayOnlyForClassicCaption(bool classic) => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var button = new Button { Content = "+ New", Style = (Style)Application.Current.FindResource("NewNoteButton") };
            button.Resources["UseDialogCaption"] = classic;
            button.Resources["PrimaryFillBrush"] = Brushes.Maroon;
            button.Resources["OnPrimaryBrush"] = Brushes.White;
            // PrimaryButton paints from these; ThemeManager fills them from the accent on every theme but 98SE.
            button.Resources["PrimaryButtonFaceBrush"] = Brushes.Maroon;
            button.Resources["PrimaryButtonTextBrush"] = Brushes.White;
            button.Resources["OutlineFaceBrush"] = Brushes.Silver;
            button.Resources["OutlineTextBrush"] = Brushes.Black;
            button.Measure(new Size(180, 40));
            button.Arrange(new Rect(0, 0, 180, 40));
            button.UpdateLayout();

            Assert.Equal(classic ? Colors.Silver : Colors.Maroon,
                Assert.IsType<SolidColorBrush>(button.Background).Color);
            Assert.Equal(classic ? Colors.Black : Colors.White,
                Assert.IsType<SolidColorBrush>(button.Foreground).Color);
            var face = Assert.IsAssignableFrom<Border>(button.Template.FindName("border", button));
            Assert.Equal(button.Background, face.Background);
        });
    }
}
