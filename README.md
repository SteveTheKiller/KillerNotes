<p align="center">
  <a href="https://killernotes.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="KillerNotes: Free Encrypted Notes with Sync for Windows, Linux, and Android">
  </picture></a>
</p>

A searchable, organized replacement for 80 Notepad tabs: rich notes in tabs, instant full-text search, checked backups, optional AES-256 encryption for the whole database, and optional encrypted sync between Windows, Linux, and Android with no account.

The [help page](https://killernotes.net/help.html) covers workflows and shortcuts, and the [technical page](https://killernotes.net/technical.html) covers storage, rendering, and security.

## Features

- Rich text with images, tables, checklists, line numbers and spell check (on Windows and Linux), or Markdown notes from the same format bar
- Tabs above or below the note, or in the title bar
- Search as you type with filters (tag:, group:, title:, after:, before:, created:, in:trash), saved searches, and find and replace across notes
- Nested groups, colored tags, pinned notes, templates, daily notes, and a group manager
- Wikilinks with backlinks, a note graph, a heading outline, and code highlighting
- Markdown and HTML preview in Source, Rendered, or Split view, with no browser engine
- Autosave, version history, a trash, and scheduled backups that are verified and can be test-restored
- Several databases, each optionally encrypted with SQLCipher, with Lock now, auto-lock, and password-protected .knote and .kndb sharing
- Sync between your computers and phones, off until you turn it on: end-to-end encrypted, with no account, paired by a code and brought back with a recovery code
- Offline dictation, SketchPad drawings, recordings, and the Killculator
- Quick note from the tray, the jump list or Win+Alt+N, and Super+Alt+N on Linux
- Import from Obsidian or any Markdown folder, open .md, .txt, .rtf, .log and .html files, and export everything as Markdown
- Screen reader support, whole-app scaling, and an F1 shortcut list with a keyboard map
- A command line for search, editing, sharing, export, groups, tags, recovery, and backups (`KillerNotes --cli --help`)
- Twenty-eight languages, with Arabic, Hebrew, Persian and Urdu laid out right to left, and fourteen themes

## Requirements

- Windows 10 or 11 (x64)
- Nothing else to install on Windows. The app is one exe on .NET Framework 4.8, which is part of Windows 11 and of Windows 10 since version 1903.
- Linux: 64-bit Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 and newer, or Tumbleweed. No .NET install needed.
- Android 10 or newer, on a 64-bit phone or tablet

## Download

WinGet:

```powershell
winget install killernotes
```

Chocolatey:

```powershell
choco install killernotes
```

- Prebuilt binary: <https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes.exe>
- Source (GPL3 corresponding source for this release): <https://github.com/SteveTheKiller/KillerNotes/releases/latest>

### Linux

64-bit only, for Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 and newer. Add the Killer Tools repository once, and KillerNotes installs and updates with the rest of your system.

On Ubuntu and Debian, with apt:

```sh
sudo wget -nv -NP /usr/share/keyrings https://packages.killertools.net/killertools.gpg
sudo wget -nv -NP /etc/apt/sources.list.d https://packages.killertools.net/killertools.sources
sudo apt update
sudo apt install killernotes
```

On Fedora, with dnf:

```sh
sudo curl -fsSL -o /etc/yum.repos.d/killertools.repo https://packages.killertools.net/killertools.repo
sudo dnf install killernotes
```

On openSUSE Leap 16 or Tumbleweed, with zypper:

```sh
sudo zypper addrepo -f https://packages.killertools.net/killertools.repo
sudo zypper --gpg-auto-import-keys refresh killertools
sudo zypper install killernotes
```

You can also download a package and install it from the folder you saved it in. Use the [.deb](https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes-linux-amd64.deb) with `sudo apt install ./KillerNotes-linux-amd64.deb`, or the [.rpm](https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes-linux-x86_64.rpm) with `sudo dnf install ./KillerNotes-linux-x86_64.rpm` on Fedora and `sudo zypper install --allow-unsigned-rpm ./KillerNotes-linux-x86_64.rpm` on openSUSE. On any other distribution, unpack [KillerNotes-linux-x86_64.tar.gz](https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes-linux-x86_64.tar.gz) and run `KillerNotes` from its folder. Its `install-menu-entry.sh` adds it to your menu.

To run it without installing anything, download [KillerNotes-x86_64.AppImage](https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes-x86_64.AppImage), make it executable with `chmod +x KillerNotes-x86_64.AppImage`, and start it. It's the same app in one file.

Either package installs in `/opt/KillerNotes`, adds the `killernotes` command and a menu entry, and needs no .NET install. Remove one with `sudo apt remove killernotes`, `sudo dnf remove killernotes` or `sudo zypper remove killernotes`. Your notes stay.

KillerNotes checks GitHub for a new version as it does on Windows. The AppImage downloads the new one, checks it against the release's signed SHA256SUMS.txt, and swaps itself. A .deb or .rpm shows the one command that upgrades it and adds the repository if it isn't set up yet, after which it updates with the rest of the system. The .tar.gz opens the release page.

### Android

Download [KillerNotes.apk](https://github.com/SteveTheKiller/KillerNotes/releases/latest/download/KillerNotes.apk) on the phone and open it. Android asks once to allow installs from the app you downloaded it with. The app doesn't check for updates, so install a newer .apk over the old one. Your notes stay.

It is a full editor, with encrypted notepads, groups and tags, Markdown, sketches, recordings, dictation on the phone itself, and the same themes and languages as on Windows. The note graph, templates, saved searches, folder import and the Markdown export of a whole notepad are only in the desktop apps. Sync keeps the phone and your computers the same. Without it, the phone opens a copy of a notepad from your PC, and changes stay in that copy.

## Screenshots

<table>
<tr>
<td width="50%"><img src="notes-landing/screenshots/01.png" alt="Cyanotic theme with a client review, system status table, editor card with table actions, and nested groups"><br><sub>Cyanotic: a system status table, its editor card, and nested client groups.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/03.png" alt="Sepulchre theme with the sidebar on the right and a Markdown runbook in Split view"><br><sub>Sepulchre, sidebar on the right: Split view shows Markdown source and the rendered page side by side.</sub></td>
</tr>
<tr>
<td width="50%"><img src="notes-landing/screenshots/04.png" alt="Dark theme with a teal accent, tabs on the bottom, and the tab card open"><br><sub>Dark in teal, tabs on the bottom: the tab card moves the tabs or closes the others.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/05.png" alt="Black theme with a red accent showing one note highlighted in thirteen languages with line numbers"><br><sub>Black in red: one note highlighted in thirteen languages, with line numbers.</sub></td>
</tr>
<tr>
<td width="50%"><img src="notes-landing/screenshots/09.png" alt="Dark theme with a purple accent, tabs in the title bar, and the sidebar hidden"><br><sub>Dark in purple: tabs in the title bar and the sidebar hidden.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/07.png" alt="98SE theme with a Markdown runbook in Source view and the editor card open"><br><sub>98SE: a Markdown runbook in Source view with the editor card.</sub></td>
</tr>
<tr>
<td width="50%"><img src="notes-landing/screenshots/06.png" alt="Malaise theme with SketchPad, Dictation waveform, and speech model chooser"><br><sub>Malaise: a rack diagram, recording waveform, and offline speech model chooser.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/14.png" alt="KillerNotes unlock screen with a password visibility control"><br><sub>Unlock an encrypted notebook or choose another database.</sub></td>
</tr>
</table>

## Dependencies

| Package | Why |
|---------|-----|
| Microsoft.Data.Sqlite.Core | ADO.NET SQLite wrapper (managed) |
| SQLitePCLRaw.provider.e_sqlcipher | Managed P/Invoke shim to the SQLCipher native (static provider - the bundle's dynamic loader breaks under Costura) |
| SQLCipher + LibTomCrypt (vendored) | The encryption native on Windows and Linux, built from upstream source in `third_party/sqlcipher/` after the NuGet lib package line was deprecated |
| SQLitePCLRaw.lib.e_sqlcipher.android | The encryption native on Android |
| Avalonia | The interface of the Linux and Android apps (MIT) |
| Markdig | Parses Markdown for native preview and rich text conversion (managed, MIT) |
| PolySharp | net48 polyfills for modern C# syntax (compile-time only) |
| libFLAC | Lossless storage for embedded recordings (native, BSD-3-Clause) |
| libmp3lame | MP3 export only, never storage (native, LGPL-2.1 - source shipped with every release) |
| whisper.cpp (+ ggml) | Offline speech recognition for dictation (native, MIT; downloaded on first use on Windows, included in the Linux and Android apps) |

The audio natives are built from their upstream release tarballs. The tarballs, hashes and build commands are in `third_party/audio/README.md`. Speech models download on demand from whisper.cpp's Hugging Face repository. On Windows the engine downloads from this repository's `speech-engine-1.9.5` release, hash-pinned in `Services/SpeechEngine.cs`. With `third_party/audio/` empty the Windows app still builds, and stores recordings as WAV. The Linux and Android builds need it.

Every release runs `dotnet list package --vulnerable --include-transitive`. Costura.Fody embeds every managed dependency and a self-extracting bootstrap carries e_sqlcipher.dll, so the release ships as one signed exe.
