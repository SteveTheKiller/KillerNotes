#!/bin/bash
# Build KillerNotes natively and pack the same files three ways:
#   killernotes_<version>_amd64.deb      for Debian and Ubuntu, installs in /opt/KillerNotes
#   killernotes-<version>-1.x86_64.rpm   for Fedora and openSUSE Leap 16, installs in /opt/KillerNotes
#   killernotes-<version>-linux-x86_64.tar.gz   a KillerNotes folder that runs where it is unpacked
#   Linux/Package/build-packages.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils, python3, dpkg-deb and rpmbuild. The packages ask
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
# The app needs one font on the system, or its window never shows; it uses the Liberation fonts where a theme or a note names
# a Windows font. The Noto fonts draw Chinese, Japanese, Korean, Hindi and Bengali, which the fonts inside the app do not have.
cat > "$root/DEBIAN/control" <<EOF
Package: killernotes
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: utils
Priority: optional
Homepage: https://killernotes.net
Installed-Size: $(du -sk "$root/opt" "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= $glibc), libgcc-s1, libstdc++6, ca-certificates, tzdata, libfontconfig1, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70, libssl3t64 | libssl3, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxfixes3, libxi6, libxrandr2, libxkbcommon0, libwayland-client0, libwayland-cursor0, libpulse0, fonts-liberation
Recommends: xdg-desktop-portal, fonts-noto-core, fonts-noto-cjk, xdg-utils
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
Requires: ca-certificates, /usr/share/zoneinfo/UTC, liberation-fonts
Requires: (${icu% or })
Requires: libssl.so.3()(64bit), libfontconfig.so.1()(64bit), libX11.so.6()(64bit), libICE.so.6()(64bit), libSM.so.6()(64bit)
Requires: libXcursor.so.1()(64bit), libXext.so.6()(64bit), libXfixes.so.3()(64bit), libXi.so.6()(64bit), libXrandr.so.2()(64bit)
Requires: libxkbcommon.so.0()(64bit), libwayland-client.so.0()(64bit), libwayland-cursor.so.0()(64bit)
Requires: libpulse.so.0()(64bit), libpulse-simple.so.0()(64bit)
Recommends: xdg-desktop-portal, google-noto-sans-fonts, google-noto-sans-cjk-fonts, xdg-utils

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
%doc /usr/share/doc/killernotes
EOF
rpmbuild --quiet -bb --define "_topdir $rpmtop" --define "_build_id_links none" "$rpmtop/SPECS/killernotes.spec" > "$work/rpm.log" 2>&1 \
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
cp -a "$root/usr/share/applications/$id.desktop" "$tree/menu-entry.txt"
install -m 755 "$source/Linux/Package/install-menu-entry.sh" "$tree/"
cp -a "$doc" "$tree/doc"
tarball=killernotes-${version}-linux-x86_64.tar.gz
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -czf "$work/$tarball" KillerNotes
cp --no-preserve=all "$work/$tarball" "$output/$tarball"
echo "$output/$tarball"
