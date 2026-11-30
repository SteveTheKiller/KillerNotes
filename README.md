<p align="center">
  <a href="https://killernotes.net"><img src="docs/wordmark.png" height="180" alt="KillerNotes - Free Encrypted Notepad"></a>
</p>

A searchable, organized replacement for 80 Notepad tabs: rich notes in tabs, instant full-text search, checked backups, and optional AES-256 encryption for the whole database.

The [help page](https://killernotes.net/help.html) covers workflows and shortcuts, and the [technical page](https://killernotes.net/technical.html) covers storage, rendering, and security.

## Features

- Rich text with images, tables, checklists, spell check and line numbers, or Markdown notes from the same format bar
- Tabs above or below the note, or in the title bar
- Search as you type with filters (tag:, group:, title:, after:, before:, created:, in:trash), saved searches, and find and replace across notes
- Nested groups, colored tags, pinned notes, templates, daily notes, and a group manager
- Wikilinks with backlinks, a note graph, a heading outline, and code highlighting
- Markdown and HTML preview in Source, Rendered, or Split view, with no browser engine
- Autosave, version history, a trash, and scheduled backups that are verified and can be test-restored
- Several databases, each optionally encrypted with SQLCipher, with Lock now, auto-lock, and password-protected .knote and .kndb sharing
- Offline dictation, SketchPad drawings, recordings, and the Killculator
- Quick note from the tray, the jump list or Win+Alt+N
- Import from Obsidian or any Markdown folder, open .md, .txt, .rtf, .log and .html files, and export everything as Markdown
- Screen reader support, whole-app scaling, and an F1 shortcut list with a keyboard map
- A command line for search, editing, sharing, export, groups, tags, recovery, and backups (`KillerNotes --cli --help`)
- Twenty-two languages and fourteen themes

## Requirements

- Windows 10 or 11 (x64)
- Nothing else to install. The app is one exe on .NET Framework 4.8, which ships with Windows.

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

## Screenshots

<table>
<tr>
<td width="50%"><img src="notes-landing/screenshots/01.jpg" alt="Cyanotic theme with a client review, system status table, editor card with table actions, and nested groups"><br><sub>Cyanotic: rich text, a system status table, its editing card, and nested client groups.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/08.png" alt="98SE theme with Markdown source tools and the editor card"><br><sub>98SE: the familiar tools insert Markdown source, including links and pipe tables.</sub></td>
</tr>
<tr>
<td width="50%"><img src="notes-landing/screenshots/09.png" alt="Group manager with a searchable nested group tree and note list"><br><sub>Group manager keeps nested groups and note filing together.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/10.png" alt="Black theme with the sidebar on the right and two notes selected with the multi-note card open"><br><sub>Black, sidebar on the right: change color, tags, and group for several notes together.</sub></td>
</tr>
<tr>
<td width="50%"><img src="notes-landing/screenshots/06.png" alt="Light theme with SketchPad, Dictation waveform, and speech model chooser"><br><sub>Light: a rack diagram, recording waveform, and offline speech model chooser.</sub></td>
<td width="50%"><img src="notes-landing/screenshots/11.png" alt="KillerNotes unlock screen with a password visibility control"><br><sub>Unlock an encrypted notebook or choose another database.</sub></td>
</tr>
</table>

## Dependencies

| Package | Why |
|---------|-----|
| Microsoft.Data.Sqlite.Core | ADO.NET SQLite wrapper (managed) |
| SQLitePCLRaw.provider.e_sqlcipher | Managed P/Invoke shim to the SQLCipher native (static provider - the bundle's dynamic loader breaks under Costura) |
| SQLCipher + LibTomCrypt (vendored) | The encryption native itself, built from upstream source in `third_party/sqlcipher/` after the NuGet lib package line was deprecated |
| Markdig | Parses Markdown for native preview and rich text conversion (managed, MIT) |
| PolySharp | net48 polyfills for modern C# syntax (compile-time only) |
| libFLAC | Lossless storage for embedded recordings (native, BSD-3-Clause) |
| libmp3lame | MP3 export only, never storage (native, LGPL-2.1 - source shipped with every release) |
| whisper.cpp (+ ggml) | Offline speech recognition for dictation (native, MIT; downloaded on first use, not bundled) |

The audio natives are built from their upstream release tarballs. The tarballs, hashes and build commands are in `third_party/audio/README.md`. Speech models download on demand from whisper.cpp's Hugging Face repository, and the engine from this repository's `speech-engine-1.9.5` release, hash-pinned in `Services/SpeechEngine.cs`. With `third_party/audio/` empty the app still builds, stores recordings as WAV and transcribes with the Windows engine.

Every release runs `dotnet list package --vulnerable --include-transitive`. Costura.Fody embeds every managed dependency and a self-extracting bootstrap carries e_sqlcipher.dll, so the release ships as one signed exe.
