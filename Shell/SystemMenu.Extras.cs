using System.Collections.Generic;
using System.Windows;

namespace KillerNotes.Shell
{
    // APP-OWNED: KillerNotes' side of the family window card (Shell/SystemMenu.cs).
    public partial class MainWindow
    {
        // Show and handle Windows' access letters (R, M, S, N, X, C) while the card is open.
        partial void UseSystemMenuAccessKeys(ref bool use) => use = true;

        // Full screen takes the free spot beside Move and Size, as it does on KillerPDF's card, filled while the
        // window is full screen. Its icon is the kit's four corners, and E740 is only its name. Tabs in title bar (TitleBarTabs.cs) takes
        // the first of the last row's free spots and the search bar's show or hide the second, before Close, so the
        // card packs three rows of three. E773 is the note search's own glyph, for bringing the bar back.
        partial void AddSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups)
        {
            groups[1].Add(new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE740), Loc("Str_KS_Fullscreen"), "F11", ToggleFullscreen)
            {
                Checked = _fullscreen,
                Drawing = KillerFamily.Controls.IconDrawing.FourCorners,
            });
            groups[2].Insert(0, TabsInTitleTile());
            groups[2].Insert(1, new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE773),
                Loc(TitleSearchHides ? "Str_Search_ShowBar" : "Str_Search_HideBar"), "Alt+F3",
                () => SearchBarVisibility_Click(this, new RoutedEventArgs()))
            {
                Id = "SearchBar",
                Drawing = TitleSearchHides ? KillerFamily.Controls.IconDrawing.None : KillerFamily.Controls.IconDrawing.HideBar,
            });
        }
    }
}
