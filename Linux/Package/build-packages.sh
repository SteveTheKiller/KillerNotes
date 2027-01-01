#!/bin/bash
# Build KillerNotes natively and pack the same files three ways:
#   killernotes_<version>_amd64.deb      for Debian and Ubuntu, installs in /opt/KillerNotes
#   killernotes-<version>-1.x86_64.rpm   for Fedora and openSUSE Leap 16, installs in /opt/KillerNotes
#   killernotes-<version>-linux-x86_64.tar.gz   a KillerNotes folder that runs where it is unpacked
#   killernotes-<version>-x86_64.AppImage       the same folder as one file that runs where it is saved
#   Linux/Package/build-packages.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils, python3, dpkg-deb, rpmbuild and mksquashfs. The packages ask
# for the newest glibc version the app uses. Building on a newer system can raise that; Linux/OlderGlibc.c keeps it
# at what Ubuntu 22.04 and Debian 12 have, and test-packages.sh refuses a package that needs more.
# Neither package runs scripts on install or removal; dpkg's and rpm's own triggers pick up the menu entry, the file type and the icon.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the packages.}")
source=$(realpath "$(dirname "$0")/../..")
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
version=$(grep -oP '(?<=<Version>)\d+\.\d+\.\d+(?=</Version>)' "$source/Linux/KillerNotes.Linux.csproj")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022

# SQLCipher, FLAC, LAME and whisper.cpp are built from verified source every time, so no Linux binary is kept in git.
# That needs curl, tclsh, make, gcc, g++ and CMake 3.22 or later.
bash "$source/third_party/sqlcipher/make-libe_sqlcipher.sh" "$source/third_party/sqlcipher/libe_sqlcipher.so" > /dev/null
rm -rf "$source/third_party/audio/linux/lib"
bash "$source/third_party/audio/linux/make-audio.sh" "$source/third_party/audio/linux/lib" > /dev/null

python3 "$source/Linux/translate.py" > "$work/translate.log" || { cat "$work/translate.log" >&2; exit 1; }
"$dotnet" publish "$source/Linux/KillerNotes.Linux.csproj" -c Release -r linux-x64 -p:KnNative=true -o "$work/published" > "$work/publish.log" 2>&1 \
    || { grep -E 'error|rror\(s\)' "$work/publish.log" >&2 || tail -20 "$work/publish.log" >&2; exit 1; }

id=net.thekiller.KillerNotes
root=$work/package
app=$root/opt/KillerNotes
doc=$root/usr/share/doc/killernotes
mkdir -p "$app" "$doc" "$root/usr/bin" "$root/DEBIAN"
install -m 755 "$work/published/KillerNotes" "$app/KillerNotes"
# Some of them carry a version after the .so, which is the name the others ask for.
install -m 644 "$work"/published/*.so "$work"/published/*.so.[0-9]* "$app/"
ln -s /opt/KillerNotes/KillerNotes "$root/usr/bin/killernotes"
# The global shortcuts portal accepts the app only under its id, so the menu entry carries that name.
mkdir -p "$root/usr/share/applications"
python3 "$source/Linux/Package/action-names.py" "$source/Linux/Package/$id.desktop" "$source/Strings" "$root/usr/share/applications/$id.desktop"
install -D -m 644 "$source/Linux/Package/killernotes-mime.xml" "$root/usr/share/mime/packages/killernotes.xml"
install -D -m 644 "$source/Resources/kn-icon.png" "$root/usr/share/icons/hicolor/256x256/apps/killernotes.png"
# A database and a shared note show the icons Explorer gives them.
mkdir -p "$root/usr/share/icons/hicolor/256x256/mimetypes"
python3 "$source/Linux/Package/ico-to-png.py" "$source/Resources/kn-db.ico" "$root/usr/share/icons/hicolor/256x256/mimetypes/application-x-killernotes-database.png"
python3 "$source/Linux/Package/ico-to-png.py" "$source/Resources/kn-note.ico" "$root/usr/share/icons/hicolor/256x256/mimetypes/application-x-killernotes-note.png"

install -m 644 "$source/LICENSE" "$doc/copyright"
install -m 644 "$source"/Fonts/*OFL.txt "$source"/Fonts/*LICENSE.txt "$source"/third_party/sqlcipher/LICENSE-*.txt "$doc/"
audio=$source/third_party/audio
tar -xOf "$audio/flac-1.5.0.tar.xz" flac-1.5.0/COPYING.Xiph > "$doc/LICENSE-FLAC.txt"
tar -xOf "$audio/lame-3.100.tar.gz" lame-3.100/COPYING > "$doc/LICENSE-LAME.txt"
tar -xOf "$audio/whisper.cpp-1.9.5.tar.gz" --wildcards --no-wildcards-match-slash 'whisper.cpp-*/LICENSE' > "$doc/LICENSE-whisper.cpp.txt"
packages=${NUGET_PACKAGES:-$HOME/.nuget/packages}
for part in skiasharp.nativeassets.linux harfbuzzsharp.nativeassets.linux runtime.linux-x64.microsoft.dotnet.ilcompiler; do
    used=$(grep -oiP "\"$part/\K[^\"]+(?=\": *\{)" "$source/Linux/obj/project.assets.json" | head -1)
    # The compiler is fetched beside the project's own packages, so its version is not always listed there.
    [ -n "$used" ] || used=$(ls "$packages/$part" | sort -V | tail -1)
    for notice in "$packages/$part/$used"/LICENSE* "$packages/$part/$used"/THIRD-PARTY-NOTICES*; do
        [ ! -f "$notice" ] || install -m 644 "$notice" "$doc/$part-$(basename "$notice")"
    done
done

# Avalonia's packages name the MIT license without carrying its text, so it is written out with their copyright line.
avalonia=$(sed -n 's:.*<copyright>\(.*\)</copyright>.*:\1:p' "$packages"/avalonia/*/avalonia.nuspec | tail -1)
[ -n "$avalonia" ] || { echo "Avalonia's copyright line was not found." >&2; exit 1; }
{ printf 'Avalonia\nThe MIT License (MIT)\n%s\n\n' "$avalonia"; sed -n '/^Permission is hereby granted/,$p' "$doc/skiasharp.nativeassets.linux-LICENSE.txt"; } > "$doc/avalonia-LICENSE.txt"
# Markdig's package names the BSD 2-Clause license the same way.
cat > "$doc/markdig-LICENSE.txt" <<'EOF'
Markdig
Copyright (c) Alexandre Mutel

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
EOF

glibc=$(objdump -T "$app"/KillerNotes "$app"/*.so* | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -1)
# ICU, OpenSSL, PulseAudio and the X11 and Wayland libraries are opened by name while it runs, so nothing in the files lists them.
# The Noto fonts draw Chinese, Japanese, Korean, Hindi, Bengali and Thai, which the fonts inside the app do not have.
cat > "$root/DEBIAN/control" <<EOF
Package: killernotes
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: utils
Priority: optional
Homepage: https://killernotes.net
Installed-Size: $(du -sk "$root/opt" "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= $glibc), libgcc-s1, libstdc++6, ca-certificates, tzdata, libfontconfig1, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70, libssl3t64 | libssl3, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxfixes3, libxi6, libxrandr2, libxkbcommon0, libwayland-client0, libwayland-cursor0, libpulse0
Recommends: xdg-desktop-portal, fonts-liberation, fonts-noto-core, fonts-noto-cjk, xdg-utils, hunspell-en-us, libgdk-pixbuf-2.0-0 | libgdk-pixbuf2.0-0, librsvg2-common, shared-mime-info, libxss1
Description: Searchable, encrypted notes in one file
 KillerNotes keeps rich text and Markdown notes with pictures, tables,
 sketches and recordings in one notepad file, with instant search, groups,
 tags and links between notes. Dictation is transcribed on this computer.
 .
 A notepad can have a password and is then encrypted. It is the same file as
 on Windows. The killernotes command searches and edits notes from a terminal
 or a script.
EOF
(cd "$root" && find opt usr -type f -print0 | sort -z | xargs -0 md5sum) > "$root/DEBIAN/md5sums"
mkdir -p "$output"
package=killernotes_${version}_amd64.deb
dpkg-deb --root-owner-group -Zxz --build "$root" "$work/$package" > /dev/null
cp --no-preserve=all "$work/$package" "$output/$package"
echo "$output/$package"

# The RPM carries the same files. Its libraries are named by soname, which Fedora and openSUSE Leap 16 both provide, and
# rpmbuild adds the glibc and libstdc++ versions it reads from the files themselves. Fedora's tzdata package is
# openSUSE's timezone, so the time zone database is asked for by a file both of them carry.
rpmtop=$work/rpm
mkdir -p "$rpmtop/SPECS" "$rpmtop/RPMS"
icu=$(for n in 78 77 76 75 74 73 72 71 70; do printf 'libicuuc.so.%s()(64bit) or ' "$n"; done)
cat > "$rpmtop/SPECS/killernotes.spec" <<EOF
Name: killernotes
Version: $version
Release: 1
Summary: Searchable, encrypted notes in one file
License: GPL-3.0-only
URL: https://killernotes.net
ExclusiveArch: x86_64
AutoReqProv: yes
%global __provides_exclude_from ^/opt/KillerNotes/.*\$
%global __requires_exclude ^lib(SkiaSharp|HarfBuzzSharp|e_sqlcipher|FLAC|mp3lame|kn_speech|whisper|ggml.*)\\\\.so.*\$
%global debug_package %{nil}
%global __strip /bin/true
%global __brp_strip /bin/true
%global __os_install_post %{nil}
Requires: ca-certificates, /usr/share/zoneinfo/UTC
Requires: (${icu% or })
Requires: libssl.so.3()(64bit), libfontconfig.so.1()(64bit), libX11.so.6()(64bit), libICE.so.6()(64bit), libSM.so.6()(64bit)
Requires: libXcursor.so.1()(64bit), libXext.so.6()(64bit), libXfixes.so.3()(64bit), libXi.so.6()(64bit), libXrandr.so.2()(64bit)
Requires: libxkbcommon.so.0()(64bit), libwayland-client.so.0()(64bit), libwayland-cursor.so.0()(64bit)
Requires: libpulse.so.0()(64bit), libpulse-simple.so.0()(64bit)
Recommends: xdg-desktop-portal, liberation-fonts, google-noto-sans-fonts, google-noto-sans-cjk-fonts, xdg-utils
# Fedora splits Noto by script, so Hindi, Bengali and Thai need their own (Debian's fonts-noto-core holds them).
Recommends: google-noto-sans-devanagari-fonts, google-noto-sans-bengali-fonts, google-noto-sans-thai-fonts
# The file window's icons come from the desktop's theme, read by gdk-pixbuf (SVG through librsvg); drawn ones stand in without them.
Recommends: libgdk_pixbuf-2.0.so.0()(64bit), shared-mime-info
# Spell check's English dictionary: Fedora calls it hunspell-en-US and openSUSE myspell-en_US.
Recommends: (hunspell-en-US or myspell-en_US)
# How long nobody has touched the computer, on X11 outside GNOME. Without it only the app's own window counts.
Recommends: libXss.so.1()(64bit)

%description
KillerNotes keeps rich text and Markdown notes with pictures, tables,
sketches and recordings in one notepad file, with instant search, groups,
tags and links between notes. Dictation is transcribed on this computer.

A notepad can have a password and is then encrypted. It is the same file as
on Windows. The killernotes command searches and edits notes from a terminal
or a script.

%install
cp -a "$root/opt" "$root/usr" %{buildroot}/

%files
%defattr(-,root,root,-)
/opt/KillerNotes
/usr/bin/killernotes
/usr/share/applications/$id.desktop
/usr/share/mime/packages/killernotes.xml
/usr/share/icons/hicolor/256x256/apps/killernotes.png
/usr/share/icons/hicolor/256x256/mimetypes/application-x-killernotes-database.png
/usr/share/icons/hicolor/256x256/mimetypes/application-x-killernotes-note.png
%doc /usr/share/doc/killernotes
EOF
rpmbuild --quiet -bb --define "_topdir $rpmtop" --define "_build_id_links none" --define "_buildhost localhost" "$rpmtop/SPECS/killernotes.spec" > "$work/rpm.log" 2>&1 \
    || { cat "$work/rpm.log" >&2; exit 1; }
rpm=killernotes-${version}-1.x86_64.rpm
cp --no-preserve=all "$rpmtop/RPMS/x86_64/$rpm" "$output/$rpm"
echo "$output/$rpm"

# The tarball is one KillerNotes folder: the app, its libraries, the file type, the icon and the notices. It needs no
# installing; ./KillerNotes starts it where it was unpacked. The packages' menu entry starts /opt/KillerNotes, so here
# it is only the text install-menu-entry.sh works from, which puts the folder's own path in it.
tree=$work/tar/KillerNotes
mkdir -p "$tree"
cp -a "$app/." "$tree/"
cp -a "$root/usr/share/mime/packages/killernotes.xml" "$root/usr/share/icons/hicolor/256x256/apps/killernotes.png" "$tree/"
cp -a "$root"/usr/share/icons/hicolor/256x256/mimetypes/application-x-killernotes-*.png "$tree/"
cp -a "$root/usr/share/applications/$id.desktop" "$tree/menu-entry.txt"
install -m 755 "$source/Linux/Package/install-menu-entry.sh" "$tree/"
cp -a "$doc" "$tree/doc"
tarball=killernotes-${version}-linux-x86_64.tar.gz
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -czf "$work/$tarball" KillerNotes
cp --no-preserve=all "$work/$tarball" "$output/$tarball"
echo "$output/$tarball"

# The AppImage is one file that runs where it is saved: the AppImage starter, then a compressed AppDir holding the same
# app, libraries, menu entry, file type, icon and notices as the packages. The starter is downloaded like the other
# Linux binaries and refused unless it is the one third_party/AppImage/VENDORING.md names.
command -v mksquashfs > /dev/null || { echo "mksquashfs is missing. Install the squashfs-tools package." >&2; exit 1; }
starter=$work/runtime-x86_64
curl -fsSL -o "$starter" https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
echo "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d  $starter" | sha256sum -c --quiet - \
    || { echo "The AppImage starter is not the one third_party/AppImage/VENDORING.md names." >&2; exit 1; }
appdir=$work/AppDir
mkdir -p "$appdir/usr/lib/killernotes" "$appdir/usr/share"
cp -a "$app/." "$appdir/usr/lib/killernotes/"
cp -a "$root/usr/share/applications" "$root/usr/share/mime" "$root/usr/share/icons" "$root/usr/share/doc" "$appdir/usr/share/"
install -m 644 "$source/third_party/AppImage/LICENSE.txt" "$appdir/usr/share/doc/killernotes/appimage-runtime-LICENSE.txt"
# An AppImage has no fixed path, so its menu entry names the program, and the desktop's AppImage tools put the path in.
sed -e 's|^Exec=/opt/KillerNotes/KillerNotes|Exec=KillerNotes|' -e '/^\[Desktop Entry\]$/a X-AppImage-Version='"$version" \
    "$root/usr/share/applications/$id.desktop" > "$appdir/$id.desktop"
cp -a "$appdir/$id.desktop" "$appdir/usr/share/applications/$id.desktop"
cp -a "$root/usr/share/icons/hicolor/256x256/apps/killernotes.png" "$appdir/killernotes.png"
ln -s killernotes.png "$appdir/.DirIcon"
tr -d '\r' < "$source/Linux/Package/AppRun" > "$appdir/AppRun"
chmod 755 "$appdir/AppRun"
# A build that lost any of these would start, or show, nothing.
for part in AppRun "$id.desktop" killernotes.png usr/lib/killernotes/KillerNotes usr/lib/killernotes/libe_sqlcipher.so \
    usr/lib/killernotes/libSkiaSharp.so usr/lib/killernotes/libHarfBuzzSharp.so usr/share/mime/packages/killernotes.xml \
    usr/share/doc/killernotes/copyright usr/share/doc/killernotes/appimage-runtime-LICENSE.txt; do
    [ -e "$appdir/$part" ] || { echo "The AppImage would be missing $part." >&2; exit 1; }
done
grep -q '^Exec=/opt' "$appdir/$id.desktop" && { echo "The AppImage menu entry still starts /opt/KillerNotes." >&2; exit 1; }
mksquashfs "$appdir" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet
appimage=killernotes-${version}-x86_64.AppImage
cat "$starter" "$work/files" > "$work/$appimage"
cp --no-preserve=all "$work/$appimage" "$output/$appimage"
chmod 755 "$output/$appimage"
echo "$output/$appimage"
