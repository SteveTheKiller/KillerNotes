#!/bin/sh
# Puts KillerNotes in this user's app menu and opens .knote and .kndb files with it, started from the folder this
# script is in. Run it again after moving the folder. ./install-menu-entry.sh --remove takes it out again.
set -eu
id=net.thekiller.KillerNotes
here=$(cd "$(dirname "$0")" && pwd -P)
data=${XDG_DATA_HOME:-$HOME/.local/share}
entry=$data/applications/$id.desktop
icon=$data/icons/hicolor/256x256/apps/killernotes.png
types=$data/mime/packages/killernotes.xml
# A database and a shared note have icons of their own, as in Explorer.
kinds=$data/icons/hicolor/256x256/mimetypes
refresh() {
    if command -v update-desktop-database > /dev/null; then update-desktop-database "$data/applications" 2> /dev/null || true; fi
    if command -v update-mime-database > /dev/null; then update-mime-database "$data/mime" 2> /dev/null || true; fi
}
if [ "${1:-}" = --remove ]; then
    rm -f "$entry" "$icon" "$types" "$kinds/application-x-killernotes-database.png" "$kinds/application-x-killernotes-note.png"
    refresh
    echo "KillerNotes is out of the app menu."
    exit 0
fi
[ -x "$here/KillerNotes" ] || { echo "KillerNotes is not next to this script." >&2; exit 1; }
# Inside the quotes of an Exec line these four are escaped, and the file format takes each backslash twice; % starts a field.
program=$(printf '%s' "$here/KillerNotes" | sed -e 's/\\/\\\\\\\\/g' -e 's/["`$]/\\\\&/g' -e 's/%/%%/g')
mkdir -p "$(dirname "$entry")" "$(dirname "$icon")" "$(dirname "$types")" "$kinds"
cp "$here/killernotes.png" "$icon"
cp "$here/application-x-killernotes-database.png" "$here/application-x-killernotes-note.png" "$kinds/"
cp "$here/killernotes.xml" "$types"
# awk reads the path from the environment, where no character in it means anything.
P=$program awk '/^Exec=[^ ]* / { sub(/^Exec=[^ ]* /, ""); print "Exec=\"" ENVIRON["P"] "\" " $0; next } { print }' \
    "$here/menu-entry.txt" > "$entry.new"
grep -q '^Exec="' "$entry.new" || { rm -f "$entry.new"; echo "The menu entry has no Exec line to change." >&2; exit 1; }
mv "$entry.new" "$entry"
refresh
echo "KillerNotes is in the app menu, started from $here."
