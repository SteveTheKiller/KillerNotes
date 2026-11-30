<p align="center">
  <a href="https://killernotes.net"><img src="docs/wordmark.png" height="180" alt="KillerNotes - Free Encrypted Notepad"></a>
</p>

Notes that keep up. A searchable, organized replacement for the 80-tab Notepad workflow:
rich notes in tabs, instant full-text search, checked backups, and optional AES-256
encryption for the whole database.

Target: .NET Framework 4.8, x64, WPF. See the [help page](https://killernotes.net/help.html) for workflows and shortcuts, and the [technical page](https://killernotes.net/technical.html) for storage, rendering, and security details.

## Features

- Rich text with images, tables, lists, checkboxes, spell check, fonts, title colors, and line numbers, or Markdown notes driven by the same format bar
- Notes open in tabs above or below the note, or in the title bar (Ctrl+W closes, Ctrl+PgUp and Ctrl+PgDn switch)
- Search as you type with filters (tag:, group:, title:, after:, before:, created:, in:trash, "phrases"), saved searches, and find and replace across notes
- Nested groups, colored tags, pinned notes, drag-and-drop ordering, templates, daily notes, and a group manager (Alt+Shift+O)
- Wikilinks with backlinks, a note graph, a heading outline, and code highlighting
- Native Markdown and HTML preview in Source, Rendered, or Split view (F4), with no browser engine
- Autosave, version history, a trash, and scheduled backups that are checked before they count and can be test-restored
- Multiple databases with optional SQLCipher AES-256 encryption, Lock now (Ctrl+Shift+U), auto-lock, and password-protected .knote and .kndb sharing
- Offline dictation (F10 or Ctrl+M) that never leaves the machine, SketchPad drawings (F7), floating images and recordings, and the Killculator (F9)
- Quick note from the tray, the jump list or Win+Alt+N
- Import from Obsidian or any Markdown folder, open .md, .txt, .rtf, .log and .html files, and export everything as Markdown
- App Settings (Ctrl+,), an F1 shortcut list and keyboard map, screen reader support, and whole-app scaling
- A command line for search, editing, sharing, export, groups, tags, recovery, and backups (`KillerNotes --cli --help`)
- Twenty-two languages and fourteen themes; eight accents on Dark, Light, Black, 98SE, and Trash Polka give 49 looks

## Requirements

- Windows 10 or 11 (x64)
- No runtime install. Everything needed is inside the EXE (targets .NET Framework 4.8, which ships with every supported Windows release).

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

The three audio natives are cross-compiled from their upstream release tarballs rather than
taken from a mirror; the tarballs, hashes and exact build commands are in
`third_party/audio/README.md`. Speech models are downloaded on demand from whisper.cpp's model
repository on Hugging Face, and the whisper.cpp engine from this repository's `speech-engine-1.9.5`
release (hash-pinned in `Services/SpeechEngine.cs`); neither is bundled. All of it is optional at build time - with `third_party/audio/`
empty the app still builds and runs, storing recordings as WAV and transcribing with the
Windows engine.

Run `dotnet list package --vulnerable --include-transitive` as part of every release checklist.
Single-exe packaging: Costura.Fody embeds every managed dependency and a self-extracting
bootstrap carries the native e_sqlcipher.dll, so the release ships as one signed exe.
