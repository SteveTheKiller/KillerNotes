# e_sqlcipher.dll - vendored SQLCipher native (x64)

Replaces the deprecated `SQLitePCLRaw.lib.e_sqlcipher` NuGet package, whose entire line
was marked "legacy, no longer maintained" by its author in 2025. Building from upstream
source keeps us on current SQLCipher releases; the `SQLitePCLRaw.provider.e_sqlcipher`
package (a managed P/Invoke shim) still loads this DLL by name exactly as before. This covers
Windows and Linux. The Android app uses the `SQLitePCLRaw.lib.e_sqlcipher.android` package.

The recipe reproduces SQLitePCL.raw's own build (github.com/ericsink/cb): the SQLCipher
amalgamation compiled with the LibTomCrypt crypto provider and AES-256-CBC, so the file
format, KDF (PBKDF2-HMAC-SHA512, 256000 iterations) and defaults are identical -
databases created under the old package open unchanged. The same DLL is vendored in
Killendar's and KillerShot's `third_party/sqlcipher/`; rebuild once, copy to all three, keep
the hashes equal.

## Current binary

| | |
|---|---|
| SQLCipher | 4.22.0 community (SQLite 3.55.0) |
| LibTomCrypt | 1.18.2 |
| Toolchain | llvm-mingw 20260616 (clang 22.1.8), ucrt |
| e_sqlcipher.dll sha256 | signed `e957232cbdc7c539c1046221ee958fd0e89ad6eb331d071fdea0714a1b781a2a` (unsigned build was `cea00690685a94f1f9cb4d6ebcf3a2e624c1d35b42edfd39b2010695352cf7e2`) |
| Signature | Signed and timestamped 2026-12-22 with the Open Source Developer Stephen Riley certificate. |

Source tarballs (verify before building):

| Tarball | URL | sha256 |
|---|---|---|
| sqlcipher v4.22.0 | github.com/sqlcipher/sqlcipher/archive/refs/tags/v4.22.0.tar.gz | `da37fa00352b7f95fbea49edbe564bceb6279ba780fe011caf6c3bf4d9807089` |
| libtomcrypt 1.18.2 | github.com/libtom/libtomcrypt/releases/download/v1.18.2/crypt-1.18.2.tar.xz | `96ad4c3b8336050993c5bc2cf6c057484f2b0f9f763448151567fbab5e767b84` |
| llvm-mingw 20260616 | github.com/mstorsjo/llvm-mingw/releases/download/20260616/llvm-mingw-20260616-ucrt-ubuntu-22.04-x86_64.tar.xz | `534b92e067b22a6b4441f48ae9240a3341b17825d04d577eab0cf85c44b4deda` |

## Dependency verification, December 23, 2026 (4.22.0)

The DLL is a byte-for-byte copy of Killendar's signed 4.22.0 build.
[SQLCipher 4.22.0](https://www.zetetic.net/blog/2026/12/15/sqlcipher-4.22.0-and-5.0.0-rc.1-release/)
moves to SQLite 3.55.0 and handles errors during a rekey better. `PBKDF2_ITER` is still 256000, so
existing notepads open. SQLCipher 5 changes the defaults and is not a drop-in replacement.

The build now also defines `SQLITE_EXTRA_INIT_MUTEXED`, which SQLCipher strongly recommends since
4.21.0. It finishes setting up before a second connection can start.

`KillerNotes.Tests/Fixtures/sqlcipher-4.19.0-notes.db` is an encrypted database written by
the 4.19.0 build. `SqlCipherUpgradeCompatTests` opens it with the bundled DLL, checks the
note and its FTS search, refuses a wrong password, changes the password and asserts
`PRAGMA cipher_version` reports `4.22.0 community`. A notepad written by the 4.20.0 build
passed the same checks by hand on Windows and Linux. On the next bump, regenerate the fixture
on the old build first (set `KILLERNOTES_WRITE_SQLCIPHER_FIXTURE` and run
`WriteFixtureWhenRequested`), then swap the DLL and update the expected version.

Copying a DLL in keeps its old timestamp, and MSBuild then keeps embedding the previous
one. Touch the file (or rebuild clean) after replacing it.

## Dependency verification, October 20, 2026

The DLL matches KillerShot's 4.19.0 development rebuild by SHA-256. Separate Windows
processes created an encrypted FTS5 database using 4.18.0, then opened and searched it
using this DLL. The content was preserved, the header remained encrypted, a wrong
password returned SQLITE_NOTADB, and cipher_version reported 4.19.0 community.

[SQLCipher 4.19.0](https://www.zetetic.net/blog/2026/09/08/sqlcipher-4.19.0-release/)
fixes export alias quoting and invalid hexkey URI handling. Signing, timestamping,
installer validation and final release review remain open.

## Build (Linux host, cross-compiles to Windows x64)

Extract the three tarballs into one folder. Generate the amalgamation first
(needs tclsh):

```sh
cd sqlcipher-4.22.0 && ./configure --with-tempstore=yes && make sqlite3.c && cd ..
```

Then run `build-e_sqlcipher.sh` (in this folder). It compiles the amalgamation plus the
34 LibTomCrypt files SQLCipher's libtomcrypt provider needs, with the same define set
SQLitePCL.raw used, and strips the result.

## Build for Linux (x64)

The Linux app loads `libe_sqlcipher.so`, built from the same two source tarballs with the same
provider and defines, so a notepad opens on either system. It is not kept in git. On a Linux
host, from the repository root:

```sh
bash third_party/sqlcipher/make-libe_sqlcipher.sh third_party/sqlcipher/libe_sqlcipher.so
```

The script downloads the tarballs, refuses one whose hash differs from the table above, and checks
the KDF iterations and the exports. `Linux/KillerNotes.Linux.csproj` copies the result beside the app.
`glibc-compat.h` keeps it loading on distributions older than the build host.

## Verification checklist (repeat on every rebuild)

- PE32+ x64 DLL; imports limited to KERNEL32, ADVAPI32 and ucrt api-sets
- Exports include sqlite3_key, sqlite3_key_v2, sqlite3_rekey, sqlite3_open_v2
- `PBKDF2_ITER` in src/sqlcipher.c still 256000, or existing databases stop opening
- A native build of the identical sources passes a round-trip smoke test: FTS5 MATCH
  works, the file header is not plaintext, a wrong key fails with SQLITE_NOTADB,
  `PRAGMA cipher_version` reports the expected version
- On Windows: open an existing encrypted database, run a search, change the password

## Licenses

SQLCipher: BSD-style (Zetetic LLC). LibTomCrypt 1.18.2: dual WTFPL/public domain.
Both are GPLv3-compatible. This is SQLCipher Community Edition built unofficially;
it is not a Zetetic-supported binary.
