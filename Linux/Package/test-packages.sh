#!/bin/bash
# Check the killernotes packages and run the command line from each, without installing anything.
#   Linux/Package/test-packages.sh <folder build-packages.sh wrote to> <version>
set -euo pipefail
folder=$(realpath "$1") version=$2
package=$folder/killernotes_${version}_amd64.deb
rpmfile=$folder/killernotes-${version}-1.x86_64.rpm
tarball=$folder/killernotes-${version}-linux-x86_64.tar.gz
appimage=$folder/killernotes-${version}-x86_64.AppImage
id=net.thekiller.KillerNotes
libraries='libe_sqlcipher.so libFLAC.so libmp3lame.so libkn_speech.so libwhisper.so.1 libggml.so.0 libggml-base.so.0 libggml-cpu-x64.so libggml-cpu-sse42.so libggml-cpu-sandybridge.so libggml-cpu-haswell.so libSkiaSharp.so libHarfBuzzSharp.so'
for f in "$package" "$rpmfile" "$tarball" "$appimage"; do [ -f "$f" ] || { echo "FAIL: $f was not built" >&2; exit 1; }; done
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }

dpkg-deb --contents "$package" > "$work/contents"
if awk '$2 != "root/root"' "$work/contents" | grep -q .; then fail "a packaged file does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/contents" | grep -q .; then fail "another account can change a packaged file"; fi
if grep -qE '\.(dbg|pdb)$' "$work/contents"; then fail "the package carries debug files"; fi
[ "$(dpkg-deb --field "$package" Version)" = "$version" ] || fail "the package version is not $version"
scripts=$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -E '/(pre|post)(inst|rm)$' || true)
[ -z "$scripts" ] || fail "the package runs scripts as root: $scripts"
depends=$(dpkg-deb --field "$package" Depends)
# Ubuntu 22.04 has glibc 2.35 and ICU 70, and Debian 12 has glibc 2.36 and ICU 72.
needs=$(sed -n 's/.*libc6 (>= \([0-9.]*\)).*/\1/p' <<< "$depends")
[ -n "$needs" ] && dpkg --compare-versions "$needs" le 2.35 || fail "the app needs glibc ${needs:-of an unknown version}, and Ubuntu 22.04 has 2.35"
for icu in libicu70 libicu72; do grep -q "$icu\b" <<< "$depends" || fail "the package does not accept $icu"; done

root=$work/root
dpkg-deb --extract "$package" "$root"
app=$root/opt/KillerNotes
doc=$root/usr/share/doc/killernotes
[ "$(readlink "$root/usr/bin/killernotes")" = /opt/KillerNotes/KillerNotes ] || fail "killernotes is not on the PATH"
entry=$root/usr/share/applications/$id.desktop
[ -f "$entry" ] || fail "the menu entry is not named for the app id the shortcuts portal checks"
for program in $(sed -n 's/^Exec=\([^ ]*\).*/\1/p' "$entry"); do   # Open and the icon's right-click list
    [ -x "$root$program" ] || fail "the menu entry starts $program, which is not in the package"
done
# The app's own tip sends people to the icon's right-click menu for Quick note.
grep -qx 'Exec=/opt/KillerNotes/KillerNotes --quick-note' "$entry" || fail "the menu entry has no Quick note"
grep -qx 'Exec=/opt/KillerNotes/KillerNotes --exit' "$entry" || fail "the menu entry has no Exit"
[ "$(grep -c '^Name\[de\]=' "$entry")" = 5 ] || fail "the menu entry's actions are not translated"
[ -f "$root/usr/share/icons/hicolor/256x256/apps/$(grep -m1 '^Icon=' "$entry" | cut -d= -f2).png" ] || fail "the menu entry's icon is missing"
for type in knote kndb; do grep -q "pattern=\"\*\.$type\"" "$root/usr/share/mime/packages/killernotes.xml" || fail ".$type files have no type"; done
for library in $libraries; do [ -f "$app/$library" ] || fail "$library is missing"; done
missing=$(cd "$app" && LD_LIBRARY_PATH="$app" ldd ./KillerNotes ./*.so* | grep "not found" || true)
[ -z "$missing" ] || fail "libraries the app links to are not on this system: $missing"
[ -s "$doc/copyright" ] || fail "the license is missing"
for part in skiasharp harfbuzzsharp ilcompiler; do
    ls "$doc" | grep -qi "$part.*notices" || fail "the third-party notices for $part are missing"
done
for part in SQLCipher LibTomCrypt FLAC LAME whisper.cpp; do [ -s "$doc/LICENSE-$part.txt" ] || fail "the license of $part is missing"; done
grep -q "Copyright.*Avalonia" "$doc/avalonia-LICENSE.txt" && grep -q "WITHOUT WARRANTY" "$doc/avalonia-LICENSE.txt" || fail "Avalonia's license is incomplete"

# The command is started through a link, as it is from /usr/bin, with no display and a new account.
ln -s "$app/KillerNotes" "$work/killernotes"
mkdir -p "$work/home"
cd "$work"
run() { env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$work/killernotes" "$@"; }
run --cli --help | grep -q "killernotes <command>" || fail "the command line gives no help"
if run search anything > "$work/closed" 2>&1; then fail "notes were read with KillerNotes closed"; fi
grep -q "Open and unlock KillerNotes" "$work/closed" || fail "a closed KillerNotes is not explained: $(cat "$work/closed")"
echo 'not a notepad, only text that is long enough to be taken for the header of a file' > "$work/broken.db"
if run stats --database "$work/broken.db" > "$work/broken" 2>&1; then fail "a broken notepad was read"; fi
grep -q "encrypted or unreadable" "$work/broken" || fail "a broken notepad is not explained, so the database library did not load: $(cat "$work/broken")"
# A list of notes is the answer a native build gets wrong when its types are not known ahead of time.
python3 - "$work/notes.db" <<'EOF'
import sqlite3, sys
notes = sqlite3.connect(sys.argv[1])
notes.execute("CREATE TABLE notes (id INTEGER PRIMARY KEY, title TEXT, notebook TEXT, tags TEXT, plain TEXT, created TEXT, modified TEXT, format INTEGER, pinned INTEGER, deleted TEXT)")
notes.execute("INSERT INTO notes VALUES (1, 'Packaged', 'Work', 'red', 'Hello', '2026-01-01 00:00:00', '2026-01-01 00:00:00', 1, 0, '')")
notes.commit()
EOF
run list --database "$work/notes.db" > "$work/list" 2>&1 || fail "a notepad's notes are not listed: $(cat "$work/list")"
grep -q '"title":"Packaged","group":"Work"' "$work/list" || fail "a notepad's list is wrong: $(cat "$work/list")"
echo "PASS: the .deb is complete, belongs to root, runs no scripts, and its command line works."

# The RPM holds the same files as the .deb, runs no scripts, and asks for glibc 2.35 at most and libraries by soname.
# A Debian or Ubuntu builder has no RPM database, so queries use an empty one of their own.
mkdir "$work/rpmdb"
rpm() { command rpm --dbpath "$work/rpmdb" "$@"; }
[ "$(rpm -qp --qf '%{VERSION}' "$rpmfile")" = "$version" ] || fail "the RPM version is not $version"
[ -z "$(rpm -qp --scripts "$rpmfile")" ] || fail "the RPM runs scripts: $(rpm -qp --scripts "$rpmfile")"
rpm -qp --qf '[%{FILEUSERNAME}:%{FILEGROUPNAME} %{FILEMODES:perms} %{FILENAMES}\n]' "$rpmfile" > "$work/rpm-files"
if grep -v '^root:root ' "$work/rpm-files" | grep -q .; then fail "a file in the RPM does not belong to root"; fi
if awk '$2 !~ /^l/ && (substr($2, 6, 1) == "w" || substr($2, 9, 1) == "w")' "$work/rpm-files" | grep -q .; then fail "another account can change a file in the RPM"; fi
(cd "$root" && find opt usr ! -type d | sed 's:^:/:' | sort) > "$work/deb-list"
awk '{ print $3 }' "$work/rpm-files" | grep -vxE '/opt/KillerNotes|/usr/share/doc/killernotes' | sort > "$work/rpm-list"
diff "$work/deb-list" "$work/rpm-list" > "$work/list-diff" || fail "the RPM and the .deb hold different files: $(cat "$work/list-diff")"
rpm -qp --requires "$rpmfile" > "$work/rpm-requires"
rneeds=$(grep -oP 'GLIBC_\K[0-9.]+' "$work/rpm-requires" | sort -V | tail -1)
dpkg --compare-versions "${rneeds:-9}" le 2.35 || fail "the RPM needs glibc ${rneeds:-of an unknown version}"
grep -q 'libicuuc.so.70' "$work/rpm-requires" && grep -q 'libicuuc.so.78' "$work/rpm-requires" || fail "the RPM does not accept ICU 70 to 78"
carried='skiasharp\|harfbuzzsharp\|sqlcipher\|libflac\|mp3lame\|kn_speech\|whisper\|ggml'
if grep -qi "$carried" "$work/rpm-requires"; then fail "the RPM asks for a library it carries itself"; fi
if rpm -qp --provides "$rpmfile" | grep -qi "$carried"; then fail "the RPM offers a library it carries for itself"; fi
mkdir "$work/rpmroot"
(cd "$work/rpmroot" && rpm2cpio "$rpmfile" | cpio -idm --quiet)
for f in $(cat "$work/deb-list"); do
    [ -L "$root$f" ] || cmp -s "$root$f" "$work/rpmroot$f" || fail "$f differs between the RPM and the .deb"
done
echo "PASS: the RPM holds the .deb's files, belongs to root, runs no scripts, and its requirements are portable."

# The tarball is one KillerNotes folder owned by root, and the app runs from wherever it is unpacked.
tar -tvzf "$tarball" > "$work/tar-list"
if awk '$2 != "root/root" && $2 != "0/0"' "$work/tar-list" | grep -q .; then fail "a file in the tarball does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/tar-list" | grep -q .; then fail "another account can change a file in the tarball"; fi
if awk '{ print $6 }' "$work/tar-list" | grep -v '^KillerNotes/' | grep -q .; then fail "the tarball has files outside its KillerNotes folder"; fi
mkdir "$work/untar"
tar -xzf "$tarball" -C "$work/untar"
for f in $(cd "$app" && ls); do cmp -s "$app/$f" "$work/untar/KillerNotes/$f" || fail "$f differs between the tarball and the .deb"; done
[ -s "$work/untar/KillerNotes/doc/copyright" ] || fail "the tarball has no license"
[ -z "$(find "$work/untar" -name '*.desktop')" ] || fail "the tarball carries a menu entry that points at /opt/KillerNotes"
env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$work/untar/KillerNotes/KillerNotes" --cli --help | grep -q "killernotes <command>" || fail "the unpacked app gives no command line help"
# Its script puts the folder's own path in the menu, here one with characters the file format treats specially.
odd="$work/odd \$folder 100%"
mv "$work/untar/KillerNotes" "$odd"
XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" > /dev/null || fail "the menu script failed"
menu=$work/menu/applications/$id.desktop
printf 'Exec="%s/odd \\\\$folder 100%%%%/KillerNotes" %%f\n' "$work" > "$work/expected"
grep -m1 '^Exec=' "$menu" | cmp -s - "$work/expected" || fail "the menu entry's path is wrong: $(grep -m1 '^Exec=' "$menu")"
[ "$(grep -c '^Exec="' "$menu")" = 6 ] || fail "the menu script changed $(grep -c '^Exec="' "$menu") of the 6 commands"
[ -f "$work/menu/icons/hicolor/256x256/apps/killernotes.png" ] && [ -f "$work/menu/mime/packages/killernotes.xml" ] || fail "the menu script left out the icon or the file type"
XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" --remove > /dev/null && [ ! -e "$menu" ] || fail "the menu script did not take the entry out"
echo "PASS: the tarball is one root-owned KillerNotes folder, its command line works, and its script adds and removes a menu entry."

# The AppImage holds the .deb's app, starts it through AppRun, and its menu entry runs the program wherever the file is.
[ -x "$appimage" ] || fail "the AppImage was not built or is not executable"
[ "$(head -c 4 "$appimage" | od -An -c | tr -d ' ')" = '177ELF' ] || fail "the AppImage does not start with its starter"
(cd "$work" && "$appimage" --appimage-extract > /dev/null) || fail "the AppImage did not unpack"
squash=$work/squashfs-root
for f in $(cd "$app" && ls); do cmp -s "$app/$f" "$squash/usr/lib/killernotes/$f" || fail "$f differs between the AppImage and the .deb"; done
aentry=$squash/$id.desktop
grep -q '^Exec=/' "$aentry" && fail "the AppImage menu entry starts a fixed path"
grep -qx 'Exec=KillerNotes --quick-note' "$aentry" || fail "the AppImage menu entry has no Quick note"
[ "$(sed -n '/^\[Desktop Entry\]$/,/^\[/p' "$aentry" | grep -c "^X-AppImage-Version=$version$")" = 1 ] || fail "the AppImage version is not in its menu entry"
[ -f "$squash/killernotes.png" ] && [ -L "$squash/.DirIcon" ] || fail "the AppImage has no icon"
[ -s "$squash/usr/share/doc/killernotes/copyright" ] && [ -s "$squash/usr/share/doc/killernotes/appimage-runtime-LICENSE.txt" ] || fail "the AppImage has no licenses"
env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$squash/AppRun" --cli --help | grep -q "killernotes <command>" || fail "the AppImage gives no command line help"
echo "PASS: the AppImage holds the .deb's app, its menu entry and icon, its licenses, and its command line works."
