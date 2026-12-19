#!/bin/bash
# Builds libe_sqlcipher.so from verified source, for the Linux packages:
#   third_party/sqlcipher/make-libe_sqlcipher.sh <output file>
# It is not kept in git. The script downloads the SQLCipher and LibTomCrypt tarballs README.md names,
# refuses either one whose SHA-256 differs from the pinned value, generates the amalgamation, and runs
# build-libe_sqlcipher.sh on it. The tarballs are kept in ~/.cache/killer-sqlcipher, so later builds skip
# the download. Needs curl, tar, xz, tclsh, make and gcc.
set -euo pipefail
output=$(realpath -m "${1:?Give the file to write libe_sqlcipher.so to.}")
here=$(cd "$(dirname "$0")" && pwd)
cache=${XDG_CACHE_HOME:-$HOME/.cache}/killer-sqlcipher
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$cache"

# These are the sources and hashes in README.md, the same ones e_sqlcipher.dll is built from.
fetch() {
    local url=$1 sum=$2 file=$cache/$3
    if [ ! -f "$file" ] || ! echo "$sum  $file" | sha256sum -c --status; then
        curl -fsSL --retry 3 -o "$file.part" "$url"
        mv "$file.part" "$file"
    fi
    echo "$sum  $file" | sha256sum -c --status || { rm -f "$file"; echo "$3 does not match its pinned SHA-256. Refusing to build." >&2; exit 1; }
    echo "$file"
}
sqlcipher=$(fetch https://github.com/sqlcipher/sqlcipher/archive/refs/tags/v4.20.0.tar.gz \
    38705f51b61ac0636a5fd064f9a77fafabc7227b2aa2513f1b14c8bb1102affc sqlcipher-4.20.0.tar.gz)
libtomcrypt=$(fetch https://github.com/libtom/libtomcrypt/releases/download/v1.18.2/crypt-1.18.2.tar.xz \
    96ad4c3b8336050993c5bc2cf6c057484f2b0f9f763448151567fbab5e767b84 crypt-1.18.2.tar.xz)

tar -xzf "$sqlcipher" -C "$work"
tar -xJf "$libtomcrypt" -C "$work"
# Existing notepads open only while the key derivation stays at 256000 iterations.
grep -q 'PBKDF2_ITER 256000' "$work/sqlcipher-4.20.0/src/sqlcipher.c" || { echo "SQLCipher's PBKDF2_ITER is no longer 256000." >&2; exit 1; }
(cd "$work/sqlcipher-4.20.0" && ./configure --with-tempstore=yes > "$work/configure.log" 2>&1 && make sqlite3.c > "$work/make.log" 2>&1) \
    || { tail -20 "$work/configure.log" "$work/make.log" >&2; exit 1; }
(cd "$work" && sh "$here/build-libe_sqlcipher.sh")

# The symbol list goes to a file first: grep -q stops reading at its match, which would break nm's pipe.
nm -D --defined-only "$work/libe_sqlcipher.so" > "$work/symbols"
for symbol in sqlite3_key sqlite3_key_v2 sqlite3_rekey sqlite3_open_v2; do
    grep -qw "$symbol" "$work/symbols" || { echo "libe_sqlcipher.so does not export $symbol." >&2; exit 1; }
done
mkdir -p "$(dirname "$output")"
install -m 644 "$work/libe_sqlcipher.so" "$output"
echo "$output"
