using System.Collections.Generic;

namespace KillerNotes.Shell
{
    // APP-OWNED: KillerNotes' side of the family window card (Shell/SystemMenu.cs).
    public partial class MainWindow
    {
        // Show and handle Windows' access letters (R, M, S, N, X, C) while the card is open.
        partial void UseSystemMenuAccessKeys(ref bool use) => use = true;

        // Full screen takes the free spot beside Move and Size, as it does on KillerPDF's card, filled while the
        // window is full screen. E740 is the family's full screen glyph.
        partial void AddSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups)
            => groups[1].Add(new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE740), Loc("Str_KS_Fullscreen"), "F11", ToggleFullscreen)
            {
                Checked = _fullscreen,
            });
    }
}
