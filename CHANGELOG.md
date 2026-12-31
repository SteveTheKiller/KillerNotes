# KillerNotes Changelog

All notable changes to KillerNotes are documented here.

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.1.0] - Unreleased

2.1.0 takes voice recordings along in exports, lets Android show HTML notes, convert notes and export them, and adds Dutch and Thai.

### Fixed

- A PC whose disk was copied no longer syncs twice as the same device, where one of two changes could be lost without a word. One of them stops, says so and can be added as a new device.
- Damaged data from one device no longer stops sync on the others. The Sync window names the device it came from.
- On Windows, the Sync window no longer loses its Close button in German at 125 percent.
- On Windows and Linux, the Sync window in Arabic, Hebrew, Persian and Urdu shows times and device names with brackets, such as Laptop (2), in the right order.
- On Android, dates with a time and the question mark or period after a name stand in the right place in Arabic, Hebrew, Persian and Urdu.
- On Linux, the sync keys stay protected when the key ring isn't available for a moment.
- On Windows, when the graphics driver hangs as KillerNotes starts, KillerNotes starts again without the graphics card instead of staying invisible and keeping the processor busy.
- On Windows, Ctrl+Z in a note with syntax highlighting takes back what you typed instead of its colors first, and Ctrl+Y still works after a pause.
- On Windows, text copied from a dark theme into another program is black instead of almost white.
- On Windows, Rich Text exports and copies keep table lines, bullets, quote bars and picture sizes.
- On Windows, exporting a Markdown note to Rich Text or a web page keeps its tables.
- Joining a line of code to a plain line no longer leaves old syntax colors in the middle of a word.
- The command line and KillerMCP write a nested group as `Work / Home` and accept it that way. It used to come out with a control character, and a group created under another one landed on its own.
- The command line's trash list shows when each note was created and changed, and answers no longer carry empty fields.
- When a conversion to Markdown would lose formatting, the command line says in words what would be lost.
- In the color picker, Cancel is no longer cut off in Ukrainian, Urdu, Kazakh and other languages.
- On Windows, a window that opens maximized shows the Restore button right away.
- The Maximize button's tooltip and its name for screen readers say Restore while the window is maximized, and the tooltip keeps its shortcut.
- On Linux and Android, the numbers of an English list no longer cover its text when the app is in Hebrew, Arabic, Persian or Urdu, and a Hebrew or Arabic list in an English app has the period on the correct side of its numbers.
- On Linux, locking after idle time works on KDE, where it measured the time wrong, and counts the time the computer was asleep.
- On Android, the New note button shows all of its words on narrow phones.
- `<sub>` and `<sup>` in Markdown and HTML notes show as lowered and raised text.
- Converting a rich note that has Markdown typed in it keeps its bullets, numbers and bold text, and the command line keeps its Markdown signs too.
- On Linux, About says so when KillerNotes was updated while its window was open, and how to get to the new version.
- A file name typed with a dot at its end is saved with one dot before its type instead of two.
- On Windows, Chinese, Japanese, Korean, Arabic, Hebrew, Persian, Hindi, Bengali and Thai no longer look oversized in the footer, in every theme but 98SE.
- On Windows and Linux, the selected note's title in Light is dark and easy to read instead of gray.

### Changed

- On Windows and Linux, the icons beside the note list are larger, sharper and easier to press, and come in three sizes, from a right-click there or with Alt+Shift+Plus, Minus and 0. A click in the free space above them opens or closes the sidebar.
- On Windows and Linux, buttons, tabs, tags, text fields, list rows and the notes in the graph look cut from paper, corners are square, the open tab's name stands on a highlighter stroke, and group names are in Killer Sans, in every theme but 98SE. A font you picked for group names stays.
- New icons with a white outline on Windows, Linux and Android. On Windows and Linux, panes and the open tab have a light and a dark edge like a sheet of paper, and the database name in the title bar is as large as the tab names. 98SE keeps its look.
- On Windows and Linux, the keyboard map and the shortcut list have keys of cut paper, each action stands on a stroke in its group's color, and no name is cut off, in every theme but 98SE.
- On Android, the icons in the side panel are about twice as large and stand further apart, the lock and the list of notepads are among them, and its buttons look cut from paper. Group names and New note are in Killer Sans. The app's name stands on a brush stroke, corners are square, main buttons have the color of what is selected, and only buttons you can't press have film grain. 98SE looks as before.
- On Windows and Linux, right-click cards and menus grow with the app size.
- On Windows and Linux, headings in Trash Polka stand on a highlighter stroke in a bold color, which makes them easy to read over the artwork.
- On Windows and Linux, the convert button on a note's card shows what the note becomes, Markdown or rich text, with an icon for each.
- The Sync window's messages are shorter and in plain words. On Windows and Linux, its headings are in Killer Sans, as on Android.

### Added

- Voice recordings go along when you export or copy a note: as sound in a web page and, on Windows and Linux, beside a Markdown file, or as their transcription in any kind of file and in other programs.
- A long recording shows its words as they are recognized, with the percentage, and starts a new paragraph after a long pause. Stop keeps the words so far, and closing the window or leaving the app doesn't lose the recording. On Windows and Linux, the dictation window grows with the text and remembers a size you give it.
- Android shows HTML notes, and rich notes with Markdown or HTML in them, the way they look. The button for it is in the note's top corner, and App Settings can turn the detection off.
- Android shows a Markdown or HTML note's source and its rendered look side by side on a phone held sideways or on a tablet. The outline scrolls to a heading in both.
- Android converts a rich note to Markdown and back from the note's card, and says first what would be lost.
- Android exports a note as text, Rich Text, a web page or Markdown, from Share on the note's card.
- Dutch and Thai, which makes 30 languages.

## [2.0.2] - 2026-12-28

2.0.2 adds encrypted sync between your computers and phones, stops Windows from wearing down a note's photos with every save, and makes large notepads much faster.

### Security

- An imported or pasted note that can't be fully checked for outside pictures is refused. A paste keeps its plain text.

### Fixed

- On Windows, saving a note no longer lowers the quality of its JPEG photos or stops its animated GIFs, and undo brings a deleted picture back instead of an empty space.
- On Windows and Linux, undoing a link made from an unlinked mention, or a conversion while a search hides the note, also changes the open note. The next save brought the old text back. Undoing a replace in all notes no longer drops what you typed just before.
- On Linux, KillerNotes no longer closes when the file picker shows a very thin or very large picture, or when a font is dropped on the Fonts card from a phone. On GNOME, it no longer stops responding when its window closes to the tray just before a tooltip shows. With Wayland, it still takes clicks and keys after a dialog opens while the mouse is moving.
- On Windows and Linux, the window keeps working during a scheduled backup and after `Shift+F6`. With a large notepad it stopped responding for several seconds.
- On Linux, exporting all notes works. It stopped with an error before it wrote anything. Code in a note has a fixed-width font also where Liberation Mono isn't installed.
- On Linux, the mouse works on every button of the sketch pad, where only drawing did, and a small sketch shows whole when you open it again.
- On Android, the side panel shows all of your notes the first time it slides in after a start. It showed only the first one until you opened it again.
- On Android, a note whose sketches come from a version before 1.6.0 can be edited once the PC has saved it. It stayed view only.
- On Windows, the file picker no longer downloads pictures that OneDrive keeps online only. On Windows and Linux, it turns phone photos the right way up.
- On Windows, the file picker lists your pinned folders and drives as soon as it opens. One slow network drive kept the list empty for 8 seconds and then left most of it out. On Linux, folders bookmarked in KDE are listed too.
- On Windows and Linux, closing KillerNotes in the Trash Polka theme also ends the copy of it that draws the theme's pictures, instead of leaving it running without a window until it's done.
- On Windows and Linux, a web page export keeps the colors and highlights that came from Word or a Rich Text file, and the colors behind table cells.
- On Linux, Rich Text exports and copies keep picture sizes, nested tables, column widths, colors, right-to-left text and spacing. Part of a line no longer adds a line break where it's pasted. On Windows, tables and lists in a Rich Text export have the note's font in Word instead of Georgia.
- On Linux and Android, bold, color, alignment, lists and other formatting change only the table cells you selected. They also changed cells beside them. A merged cell at the edge of the selection is selected, copied and cleared whole.
- On Linux, the pointer is a hand only where a click does something, a touchpad scrolls a wide note both ways at once, the speech model window keeps your size after a language change, and the startup question about an update no longer opens on top of a dialog.
- On Linux, the window opens where it was closed, and comes back from the tray or the dock as it was, maximized or in full screen too. If its screen is gone, it opens on one that is there.
- On Windows, the window keeps its size when KillerNotes is closed. After closing it minimized, the app opened tiny, and after closing it maximized, Restore did nothing.
- On Windows with monitors of different sizes, a maximized window fits the one it is on. On a bigger monitor its close button was out of sight.
- On Linux, Exit closes KillerNotes when Close to system tray is on. It went back to the tray.
- On Linux, typing goes where it should: into the password prompt after Unlock in the quick note window, into a text box while another window closes, and with Wayland into an open dialog after a click on the window behind it. `Ctrl+,` opens App Settings again right after you closed it, where it took a second press. A password box no longer opens an input method's list of characters. Paste a password that has such characters.
- On Linux, the F1 keyboard map shows the shortcuts of Ctrl, Shift or Alt while you hold the key. They appeared only once you let go, and stayed.
- On Linux, a screen reader says what the lock, language, search filter and replace buttons do, not only their shortcuts. It also names each control as you move to it with the keyboard, and with Wayland Orca finds KillerNotes. The arrow keys walk the language and theme menus from the first press. On Windows and Linux, screen readers are told about messages, such as why a quick note can't be saved, and `Tab` walks the keyboard map's shortcuts, which only the mouse could explain. On Android, a screen reader says which item of a list and which color is chosen.
- On Windows and Linux, a new graph opens with linked notes near each other and unlinked groups side by side, instead of in a tangle. In a graph you already have, press `R` to arrange it.
- In Arabic, Hebrew, Persian and Urdu, a dialog's title no longer covers the wordmark. On Linux, menus open beside their buttons there instead of partly off the screen. On an Android phone on its side, the back button no longer lies under the camera there.
- On Windows, choosing another note font changes every note, and the headers of tables from web pages and imported Markdown are bold.
- On Windows and Linux, the lists of backups and earlier versions can be read in dark themes, the chosen row of the group manager in 98SE, and the title bar's buttons under the mouse in light themes. The red of delete buttons and errors is easier to read in most themes.
- On Linux, words you select in a text box can be read in every theme. In the dark themes the selection was so strong that it hid them. On Windows and Linux, selected numbers in the color picker have the theme's own selection color.
- With a Windows contrast theme on, the Caps Lock warning under the password box is in the theme's text color. On white it was hard to read.
- On Windows, a fast spin of the mouse wheel scrolls the whole way. On Linux, the wheel moves dialogs, menus and cards as far as on Windows.
- On Windows, the top few pixels under the title bar take clicks again. They dragged the window.
- On Windows and Linux, a second click on a button that opens a menu closes the menu instead of opening it again, as does a second right-click beside the sidebar's icons, and a new notepad in the Databases window can be named right away, without clicking its name first.
- In Arabic, Indonesian, Persian and Urdu, a voice recording in a note is called a recording. It said that one was being made.
- After a language change, the save state, the linked notes and an untitled note's tab switch right away, and on Windows and Linux a collapsed sidebar keeps its width. Theme names are translated in every language.
- On Windows and Linux, a large app size no longer cuts off New note, dates, group names, tab names, the search box's hint or the plus of the new tab button, and the sidebar's icons stay below its arrow. Trying one no longer leaves the sidebar wider or, on Windows, the letters less sharp at 100%.
- On Windows and Linux, a tag's new color shows in the notes list right away.
- On Linux, a tooltip at the bottom of the screen no longer covers its button, a drop-down list left open when its window hides opens again on the next click, and a closed one changes its text with the language.
- On Linux with Wayland, such as on GNOME, the window has a shadow around it, as on Windows.
- On Linux with X11 and no compositor, menus and dialogs no longer have a white box around them.
- On Linux, dragging an edge or corner of the window sizes it. Only the dots in the bottom corner did. `Alt`+right-drag sizes it on X11 too, and on GNOME it stops when the button is let go. After Size in the window menu the arrow keys work too, and on X11 after Move. With Wayland, right-clicks work after the window was dragged by its title bar, without a left click first.
- On Linux, the update command works on Ubuntu without curl installed, and on openSUSE the repository it adds refreshes itself.
- On Windows and Linux, About says when the update check fails, and the check works where GitHub turns it away because a whole office shares one address. On Windows, a window that was open during an update says to close it and open KillerNotes again.
- On Windows, uninstalling the copy for your account no longer keeps a copy installed for everyone from starting with Windows, and the desktop icon stays when a copy for everyone replaces your own. It was deleted.
- On Windows, the install question lists what it adds on two lines. On Linux, the open tab matches a format bar docked under it, and the F1 card's search box is tall enough for its magnifier and shows when it has the keyboard.
- On Windows and Linux, a translation file opened with `--lang-file` still loads when some of its texts are no longer in the app, and a message names the ones left out. On Linux, KillerNotes no longer crashes with that option when your account has no file watchers left.
- On Windows and Linux, the command line's `tag-definitions` says how many notes have each tag. It said 0 for all of them.
- On Windows and Linux, the focus ring no longer lies around a whole note, sketch or list after you press a key. Buttons, boxes and the selected row keep theirs, and high contrast keeps every ring.
- On Windows and Linux, gray buttons such as Cancel and the calculator's keys stand out from the pane, card or window behind them, and every button changes under the mouse, in every theme. In most themes, gray buttons had the same color as the pane they were on, and some buttons hardly changed. In the Trash Polka theme, the sketch pad marks the tool you chose.

### Changed

- Large notepads are much faster: the list, search and autosave with thousands of notes, saving a note with a long recording, and the graph. On Windows, exporting all notes takes about half as long.
- The Light theme's accent colors are highlighter inks. Buttons, switches and selected rows are filled with the ink, headings, the open tab's name and the app's name stand on a marker stroke, and links, icons and small text are dark, so every accent is easy to read. Text boxes and drop-downs are paler than the window around them.
- On Windows and Linux, a window's main button, such as OK, Save or Download, is filled with the accent. An answer that deletes or replaces is red, and where nothing brings the old state back, `Enter` cancels.
- On Android, the answer that deletes something is a red trash can alone at one side of the card, with the others at the far side, and holding an icon shows its word. In 98SE menus and questions no longer have a shadow. The settings have more room and lines you can see.
- On Windows and Linux, the encrypted database engine is updated to SQLCipher 4.22.0 (SQLite 3.55.0). Existing notepads and passwords open unchanged.
- On Windows and Linux, the title bar, the footer, dialogs, tooltips, the group manager and the sketch and dictation pads grow with the app size in every theme. They stayed small.
- On Windows and Linux, 98SE has its search box and note tabs in the title bar like the other themes, its buttons fill the bar and are sharp at every display scaling, drop-down lists look like Windows 98's, and the footer's version and copyright are darker.
- On Windows and Linux, the file picker shows Killer icons for folders, drives and common file types, drawn in pixels in the 98SE theme. A switch in the theme menu brings back your system's own.
- On Windows and Linux, many icons show better what they do, such as linked dots for the graph, a stack of notes for groups, 1 and 2 for a numbered list and a trash can for deleting a tag or database.
- Updated the SQLite bindings to 10.0.16 and Markdown processing to Markdig 1.8.0, and Avalonia to 12.2.2 on Linux and Android.
- The app has a new icon, with matching ones for shared notes (.knote) and databases (.kndb). On Windows, Markdown, HTML and text files that KillerNotes opens by default each have their own.
- On Windows and Linux, one soft shadow runs around the note and its open tab, over the title bar too, and it's lighter in Light.
- On Windows and Linux, Film Grain in the 98SE theme is on every white area instead of only the page.

### Added

- Sync keeps a notepad the same on your Windows and Linux computers and Android phones. It's off until you turn it on with the button beside the lock, or beside the number of notes on a phone. You pair a device with a code, and a recovery code brings everything back if you lose them all. Notes, pictures and recordings are encrypted on your device before they're sent, and the server can't read them.
- On Windows and Linux, the sidebar's right-click card has Autohide rail: a collapsed sidebar's icons slide away and come back over the note when the mouse rests at that edge.
- On Windows and Linux, a note's tab fades in and out, and the other tabs slide over. App Settings has an Animations switch, on by default. With it off, tabs, menus, sidebars and dialogs change at once.
- App Settings, and the Speech model page on Android, list the voice models you downloaded with their language and size, and remove the ones you don't need.
- On Linux, right-clicking the dock or taskbar icon also offers New note, Today's note and Search all notes, and the tray menu has icons.
- On Android, About links to the privacy policy.

## [2.0.1] - 2026-12-21

2.0.1 adds spell check on Linux, a Linux AppImage and `Ctrl+Shift+V` for plain text, makes web pastes keep their structure without the page's look, and brings dozens of Linux fixes for parity with Windows.

### Fixed

- On Linux and Android, a sketch or recording that is cut from one note and pasted into another keeps its drawing or sound.
- On Linux and Android, pasting copied text with a picture into a Markdown note no longer stops that note from saving.
- On Linux and Android, cutting text leaves it in the note when the clipboard can't take it.
- Subscript and superscript show smaller and lowered or raised on Windows and Linux, where the note's font has no letters for them, and stay subscript and superscript in HTML and Markdown exports. Older notes show theirs too, and keep them when opened in any version.
- A note title too long for the room beside the format bar ends in "..." instead of being cut off, and shows whole while you type in it. In a narrow window it goes under the bar, which covered it.
- With the format bar docked at the top, the dotted outline around the note shows whole below the bar instead of running up under it.
- On Linux, the note shows the dotted outline when Tab moves into it, as on Windows, and a click hides it.
- The dotted outline around the note goes away once you start typing, and comes back the next time Tab moves into the note.
- On Linux, Tab with lines selected moves them in, and Shift+Tab moves them out, instead of replacing them.
- On Linux, more of the editor's keys work as on Windows: `Ctrl+L`, `Ctrl+E`, `Ctrl+R` and `Ctrl+J` align, `Ctrl+]` and `Ctrl+[` change the text size, `Ctrl+=` marks subscript, `Ctrl+Space` clears formatting, `Ctrl+Up` and `Ctrl+Down` move by paragraph, `Insert` types over, `Shift+Insert`, `Ctrl+Insert` and `Shift+Delete` paste, copy and cut, and `Ctrl+S` saves from anywhere in the window.
- On Linux, Trash Polka's artwork shows in dialogs and menus, and dialogs have the theme's round corners.
- On Linux in 98SE, the open tab runs straight into the note at every app size, with no faint line under it.
- In 98SE, drop-down boxes and their lists have square corners, as the rest of the theme does.
- On Linux, the Databases window's folder button and Show in folder open the desktop's file manager, with the file picked out where it can do that.
- On Linux, Alt+drag moves any of the app's windows from anywhere inside it, and Alt+right-drag sizes it, as on Windows.
- On Linux, App Settings says when the desktop shows no tray icons, as plain GNOME does, and that its AppIndicator extension brings them.
- On Linux with Wayland, opening KillerNotes from the tray or launching it again brings back a minimized window, including one that started minimized, and a maximized one comes back maximized.
- On Linux, copied text keeps its formatting, tables and pictures when pasted into other apps, as on Windows.
- On Linux, the app checks for new versions as on Windows, and Update and Ctrl+F1 work. A .deb or .rpm install gives the one command that upgrades it and sets up the Killer Tools package repository if it isn't yet. A copy unpacked from the .tar.gz opens the release page.
- On Android, the bold and italic keys of a keyboard type the Markdown signs in a Markdown note, instead of a format that was gone after the next save.
- On Android, a group with no notes of its own shows no number beside its name instead of a 0, as on the desktop.
- On Linux, a text box's right-click card opens on the first right-click instead of the second.
- On Linux, text pasted from an app that offers RTF but no HTML keeps its formatting, as on Windows.
- On Linux, a window saved on a bigger screen opens no bigger than the screens it opens on, as on Windows.
- On Linux, the color picker's eyedropper also works on X11 desktops that have no screenshot portal.
- On Linux, HTML and RTF exports and copies write a recording as its name and length, as Windows does in HTML, instead of a picture of its player.
- On Linux, a paragraph draws its background, border and padding, as on Windows, so code in the Markdown preview sits on the code tint.
- On Linux, a paragraph's first-line indent is drawn, as on Windows.
- A one-line code block in the Markdown preview is one line tall, on Windows and Linux, without an empty line under it.
- On Linux, the wordmarks and accented headings have the raised lettering they have on Windows.
- On Linux, a notepad started at login is put away before it shows, and comes back maximized if it was saved that way.
- On Linux, the mouse wheel and drags follow the desktop's own scroll-lines and drag-distance settings.
- On Linux, the sketch pad's pen shows the desktop's own pencil pointer, as Windows shows its pen, and tooltips open just below the desktop's pointer, so a large one doesn't cover them.
- On Linux, 98SE shows selected text as a solid block with white letters, as on Windows.
- On Linux, the file window shows the desktop's own icons for files, folders and disks, names disks by their volume names, and lists only the disks people use.
- On Linux, the tray menu shows the Open and Quick note shortcuts where the desktop draws them, as the Windows tray card does.
- On Linux, Alt+Space then R, M, S, N or X carries out the window card's command, as on Windows.
- On Linux, the idle lock counts input anywhere on the computer, as on Windows, so working in another app no longer locks the notepad.
- On Linux, a table cell that spans rows keeps its column in the rows below, as on Windows, and dragging a wall under it sizes the right column.
- On Linux, the file manager tells KillerNotes databases and shared notes apart, with their own icons.
- On Linux, dictation listens in the app's language, with the speech models for that language, as on the phone.
- On Linux, tilting the mouse wheel scrolls a wide note sideways, as on Windows.
- On Linux, TIFF pictures show in notes and can be inserted, dropped or imported, as on Windows.
- On Linux, a note with sketches and recordings from before 1.6.0 opens to be edited, as on Windows: each sketch is back on its picture and the recordings come back at the end. A note with ink from those versions still opens view only.
- On Linux, turning animations off on the desktop (GNOME or KDE) keeps the long tab titles and the replace row still, as Windows' animation effects switch does.
- On Linux, the group manager's divider is dragged to share the room between groups and notes, and a long title stops at the date.
- On Linux, holding Ctrl over a web link shows the hand, as it already did over a link to a note.
- On Linux, a drag that goes on from a double click selects whole words, and from a triple click whole lines, as on Windows.
- On Linux, a table column is sized by dragging its wall, as on Windows, and one undo puts it back. A selection from one cell to another takes the block of cells between them, which copies as a table and empties with Delete.
- On Linux, selected text can be dragged to another place in the note, or copied there with Ctrl held, and out to other apps. Text dropped in from other apps lands where it's let go, with its formatting, as on Windows.
- On Linux, when the desktop turns on high contrast, the app shows Black with no grain, and it goes back to your theme when high contrast goes off. Neither is saved.
- Pasting from a web page keeps its headings, lists, bold and italic, subscript and superscript, links, code, quotes and tables, and leaves the page's fonts, colors, backgrounds and layout behind, the same on Windows and Linux. A page laid out with tables comes in as its text and links instead of a grid of cells.
- Rows and columns pasted into a table with merged cells, or copied from one on a web page, land in the right columns, and an HTML export keeps merged cells merged.
- On Windows, a table inserted with the caret in a list goes right after the list, as on Linux, instead of at the end of the note.

### Changed

- Note tabs in the title bar fill its height and are wider, up to 165px. As the bar fills up, the tabs and the note search get narrower, then the rest of the tabs go in the overflow menu, then the search folds to its icon, and the tabs take their own row only when not even one fits. With one note open there is no tab strip. App Settings no longer has Tabs in title bar whenever they fit. Tabs in title bar in the window menu still turns them off.
- The keyboard focus outline is a thicker accent ring with black and white edges, as Windows 11 draws it, and a click hides it.
- A text box's right-click card shows its six tiles in two rows of three: Cut, Copy and Paste over Undo, Redo and Select all.

### Added

- Spell check on Linux, for one note at a time as on Windows (`Ctrl+Shift+P`). It uses the hunspell dictionaries installed on your system, in the languages of the app and the desktop, and the .deb and .rpm bring the English one along.
- A Linux AppImage, KillerNotes-x86_64.AppImage, that runs without installing and updates itself, taking only releases signed with the Killer Tools package key.
- `Ctrl+Shift+V` pastes as plain text on Windows and Linux: just the words, in the look of the line they land in. It's in the shortcuts list and the keyboard map.

## [2.0.0] - 2026-12-20

2.0.0 brings KillerNotes to Linux and Android, puts note tabs in the title bar when they fit, and fixes Greek search, checks on shared notes and right-to-left arrows.

### Fixed

- Searching in Greek finds words that end in ς whichever case you type, so ΣΊΣΥΦΟΣ finds Σίσυφος, in the sidebar, in Find and in wikilinks.
- A crafted shared note can no longer hide a picture on a network share or web address from the check that removes those on import, and one made to unpack to gigabytes is turned away instead of filling the computer's memory.
- An export finishes while notes are being saved, instead of starting over with each save until it gives up.
- A title color picked from the sidebar stays on the note's title when you leave the note and come back, instead of turning white until the second visit.
- The tab overflow list shows colored notes in their colors, like their tabs.
- A group name too long for the sidebar ends in "..." like a note title, with its count still showing, instead of running off the edge.
- In the medium sidebar view, the open-tab dot sits under a markdown note's M↓ mark instead of on top of it.
- A window snapped to half the screen keeps its 1px edge on Windows 11, so it stands out from the window beside it.
- In the right-to-left languages, the sidebar, Linked from, submenu, menu tile and calendar arrows point the way they open, a right-click card opens to the left of the pointer, a long note title in English or made only of digits shows its beginning on its tab, shortcuts such as (Ctrl+,) on menu tiles, drive names and the About card keep their punctuation in place, and the What's new notes, which are in English, read left to right.
- The "This notepad is empty" page goes away when a quick note, the command line or an assistant adds the first note.
- On a computer with no Windows speech recognizer, Transcribe in the dictation window works and offers a speech model to download.
- The find bar's whole word button shows its icon.
- In 98SE, the note search stays clear of the icon rail, whichever side the sidebar is on.
- The file picker shows pictures as thumbnails, names your folders in the app's language, no longer cuts off the bottom of letters and icons in its list view, and ends a name too long for its column or its icon in "...".
- Ctrl+Shift+0 puts the app back to 100% size. Windows kept the key for switching keyboard languages, so it did nothing.

### Changed

- Note tabs sit in the title bar whenever the open ones fit, and in their own row when they don't. Clear Tabs in title bar whenever they fit in App Settings and they wait for room for three, so the note doesn't move as you open and close them. Tabs in title bar in the window menu still turns the whole thing off.
- The open notepad's name and its icon in the title bar are one outlined button that opens Manage databases, set apart from the note tabs, and the padlock beside it sits level with the icon.
- Pointing at a note tab that isn't open draws a faded gray line where the open tab's accent line goes.
- In the Black theme, panes are lighter than the window behind them and menus are lighter than the panes, so each one stands out.
- On a right-click menu with five tiles, the last two spread across the card instead of leaving a blank spot, and a menu of one or two tiles is only as wide as they are.

### Added

- KillerNotes for Linux, as a 64-bit .deb for Ubuntu 22.04, Debian 12 and newer, an .rpm for Fedora, openSUSE Leap 16 and Tumbleweed, and a .tar.gz that runs from any folder. Both packages install in /opt/KillerNotes. It has the Windows app's layout and features, except spell check, and opens the same notepads.
- KillerNotes for Android, for phones and tablets with Android 10 or newer. It is a full editor and not just a viewer: encrypted notepads, groups and tags, sketches, recordings and dictation on the phone itself, Markdown, themes and every language. It opens a copy of a notepad from Windows, and the two do not sync.

## [1.8.2] - 2026-12-09

1.8.2 adds six languages, four of them right to left, lets new notes start in the body, and fixes App Settings' layout and CJK text sizes.

### Fixed

- App Settings lines up again: every label, box and list starts at the same left edge, and the three lists are the same width.
- Chinese, Japanese and Korean characters in titles and headings draw at the size of the Latin text around them, and 98SE shows them in the language's own font.
- In the file picker, New folder frees its name box when the folder list changes, and opens a folder a slow network share makes late.
- Português (Brasil) shows Brazil's flag in the language menu, a card's flyout with one or two tiles is only as wide as its tiles, and 98SE's theme menu names sit level with their rings.
- Right-click cards open 5px from the pointer, like the rest of the family, including a card that flips up or sideways at a screen edge, which used to land about 40px away.

### Changed

- With the toolbar docked, the note's title scrolls with the note instead of staying pinned under the bar. A floating toolbar keeps it in place.
- The language menu stays open after a pick, so you can compare a few, and moves to the rail's new side when the reading direction flips.
- Note tabs have rounder top corners, and the X on About and the other cards sits in the file picker's corner.
- "Keep deleted notes (days)" moves from Manage databases to App Settings, under its own Trash heading, since it applies to every notepad.

### Added

- Arabic, Hebrew, Persian, Urdu, Hindi and Indonesian, machine translations to start, for twenty-eight languages. In the first four the interface reads right to left, while each line of a note reads the way its first letter does.
- App Settings has a "Start new notes in the body" box, off by default, so Ctrl+N puts the cursor in the note and a paste lands there (#33).
- The file picker lists OneDrive below Pictures with Explorer's own icon.

## [1.8.1] - 2026-12-05

1.8.1 is a small fix release that brings back the note card's Rename tile, dims Cut and Copy when nothing is selected, and lets you turn note tabs off.

### Fixed

- The note's right-click card has its Rename tile (F2) again (#32), and Template starts in the card's Hidden drawer so the tiles fill three even rows.
- Cut and Copy on right-click cards are dimmed when nothing is selected, instead of grabbing the whole line in a note or disappearing from a text box.

### Changed

- Shortcuts match KillerPDF: Ctrl+Tab and Ctrl+Shift+Tab move between note tabs, and F9 shows and hides the sidebar. The calculator moves to F5, and F3 still takes you from the note to the notes search. In the F1 list, Ctrl+Shift+F1 and Ctrl+Shift+F2 now say what they do.

### Added

- App Settings has an "Open notes in tabs" box, on by default. With it off, notes open one at a time and the tab strip stays hidden.

## [1.8.0] - 2026-11-30

1.8.0 opens notes in tabs, adds App Settings and Swedish and Korean, makes the whole app work with screen readers, and gives 98SE Windows 98's own tabs, buttons and window frames.

### Security

- Backup, share and export commands from KillerMCP or the command line write only to this computer's own drives, and KillerMCP's image and folder imports read only from them. Network shares and mapped network drives are refused before they're touched.
- Speech models are checked against their published SHA-256 after download, and the speech engine's files against their pinned hashes before every load. Only the CPU build picked for this processor loads, and a changed file is downloaded again.
- An imported or pasted rich note keeps only the pictures it carries itself. A picture that points at a network share or web address is dropped, however the note spells it.
- The crash log masks file paths, so a pasted log doesn't show note titles, folder names or your user name.
- Automatic lock keeps trying every 2 seconds while a system dialog is open, instead of giving up after a few tries.

### Fixed

- Release automation uses the required commit format and stops when staging, fetching or tag creation fails.
- Silent installation works when the installer is first started through an 8.3 short path, as winget can do.
- Dropping a dragged image or recording no longer crashes the app.
- Screen readers such as JAWS, NVDA and Narrator read the note tabs, Killculator keys, accent dots, languages, color swatches, password boxes, the note title and the file dialog by name, and can switch tabs (#22). The footer links and the About card's version read as links and show the family focus ring, and the footer's version, PORTABLE and copyright links are tab stops that open with Enter or Space.
- Copied notes paste into tickets, mail and web pages with their lines together, instead of a blank line after every line.
- Reopening a card no longer stacks up another set of its mouse and keyboard handlers.
- One mouse wheel notch scrolls 120 pixels at the Windows default in cards, dialogs and the preview, up from 48. It follows the Windows lines-to-scroll setting.
- Locking closes an open What's new card, and the lock screen shows the theme's artwork, including Trash Polka's ink.
- The delete confirm names the trash period set in Manage databases, instead of always 30 days.
- In the file dialog, Enter opens a highlighted folder or accepts the highlighted files, and F4 or Alt+Down opens the recent locations.
- In the group manager the search hint lines up with the caret, and the groups column widens to fit deep groups instead of scrolling sideways.
- The format bar's dropdowns open 4px under their own button and stay inside the window, instead of up to 22px off to the side.
- A floating format bar pushed against the note's side shares the note's edge instead of drawing a second one beside it, and its corners on that side are square.
- A tab joins its page without a seam at app sizes other than 100%, and a Trash Polka tab keeps its ink after it moves.
- Dialogs sit 8px from the window's sides, under the title bar and above their buttons, instead of up to 24px.
- The keyboard shortcuts card fits its list and keyboard map, and its window menu section is headed Window.
- The database name in the title bar draws with ClearType on the baseline of "Killer" in the wordmark, and dialog titles match it.
- A card tile's arrow is as bright as its label, and a turned-on tile under the 98SE Yellow accent shows dark text.
- In 98SE the note search sits at the top of the sidebar as one sunken box, level with the tabs when they're on top, and hiding it removes the row. Tabs below the note open onto the page in its own color and grain.
- In 98SE the floating format bar casts no shadow and has one flat frame, the note's raised edge is a single white line along its top and left, and the file dialog's path row sits under the caption band.

### Changed

- The window menu (Alt+Space, or a right-click on the title bar) is a card of tiles with Close last, and it adds Full Screen, Tabs in title bar and showing or hiding the search bar.
- Right-clicking a table cell, an image or a recording opens a card for that item, as in KillerPDF. A markdown note's card groups its tools under Format, Insert and View, and text boxes add Undo and Redo.
- Cards leave off tiles that can't act instead of graying them, so several selected notes show Pin, Tags and Group.
- The note card opens with nine tiles, adding Template, and the group card with six, with Templates and Daily notes in its drawer. Both show their colors right under the header.
- The note card's Group list ends in a row of Remove from group, New group and Group manager tiles. A long list scrolls under them with its edges shaded while more groups sit past them.
- The format bar's color dropdown is a card of Text and Highlight swatch rows that end in the full picker, and the editor card's Width tile opens a row of four widths.
- A tile caption with a word too long to wrap widens the card instead of breaking the word, and a card with one or two tiles is only as wide as its tiles. The card customize drawer closes with the small X.
- Format bar buttons wear their on face while that format is on at the caret, and neighboring buttons always keep a 1px gap. The bar is 27px tall, 31px in 98SE, with KillerPDF's hover and pressed faces.
- The color picker has the dialog title bar and KillerPDF's even rows of fields, and its hue strip reaches the right edge.
- A right-hand sidebar mirrors its rows: group lines run down the outer edge, badges sit on the inner edge, and every note title starts in one column.
- In 98SE push buttons are raised and sink while pressed, icon buttons are flat toolbar buttons, lists sit in a two-line sunken edge, and dialogs have the full Windows 98 window frame. The theme and language menu rows have a little more room between them.
- The title bar is 29px, as in KillerPDF, so the wordmark's drips meet the toolbar. In Light the wordmark and title text cast a fainter shadow.
- The editor pane, About card and What's new notes sit 4px in from the edge, the sidebar 4px from the window's edge, and dialog buttons are 26px tall with less padding at their sides.
- The file dialog puts File type on the File name row, and its recent locations open as a dropdown under the path box.
- The Trash Polka Yellow accent is a bright yellow with dark text on selected rows and turned-on tiles, instead of a brownish gold.
- In Blood, Greed and Cyanotic panes are a shade lighter with brighter borders, and in Light text fields have a darker edge.
- Checkboxes sit in a darker well, an open dropdown hangs straight off its box, and card dividers and the sidebar's resize grip fade out at both ends.
- The PORTABLE link sits in the footer between the version and the copyright as text. Footer links turn a lighter gray under the pointer and red while clicked.
- In Manage tags the name box is seven digits wide, and the list shades its edge while more tags sit past it.

### Added

- Notes open in tabs, as in KillerPDF, and a note that's already open switches to its tab. Ctrl+W closes a tab, Ctrl+PgUp and Ctrl+PgDn move between them, and the tabs reopen with the notepad. A tab drags along the strip while the others slide out of its way, and out of the overflow list or into it through its chevron.
- The tab strip sits above or below the note, picked from a tab's right-click card. With the tabs on top, the window menu's Tabs in title bar moves them into the title bar.
- A tab takes its note's title color, and its right-click card shows the note's format and title and can close the others. Sidebar rows of notes open in other tabs carry a dot under the M↓ badge's spot.
- The active tab opens into a docked format bar with no edge between them.
- In 98SE the tabs are Windows 98's tab control, above or below the note. The tabs, the note and a docked or floating format bar are one raised surface.
- App Settings opens with Ctrl+, or the gear at the bottom of the sidebar rail. It holds the startup, tray, lock, global shortcut, tips and Markdown detection options.
- After an update, a What's new card shows that version's changelog once. App Settings can turn it off.
- Swedish and Korean interface languages. Both start as machine translations for native speakers to refine.
- Alt+right-drag anywhere in a window resizes it from the nearest edge or corner, and the keyboard shortcuts card lists it beside Alt+drag.
- Card layouts can be customized from the keyboard: Enter on the pencil starts, Tab moves through the tiles, and Enter or Space moves a tile.

## [1.7.1] - 2026-11-22

1.7.1 adds the Trash Polka theme, a docked format bar and a New folder button in the pickers, takes the latest KillerUI cards and menus, keeps one installation per account, re-encrypts backups with the password, and tightens update, signature and pipe checks.

### Security

- Update and signature checks read the publisher from the signature Windows verified, never from the file a second time, and the installer's lock can only be opened by the current user, administrators and the system.
- KillerNotes no longer installs a per-user copy beside an all-users one. The repair for a PC that has both keeps the all-users copy without admin rights, and that copy still opens the file or quick note the launch asked for.
- The app's pipes accept only the account running KillerNotes, and the command line refuses to send anything to a copy running as another account.
- The uninstall cleanup runs Windows' own cmd from System32 and calls its commands by full path.
- Backups are re-encrypted in the background when the password is set, changed or removed, and quitting waits for that to finish. The status line says how many backups the previous password couldn't open, or that the backup folder couldn't be read.

### Fixed

- Theme and language menu labels line up with their radio buttons and check boxes again, instead of sitting a pixel high.
- The theme and language menus keep 8px between their rows and the card edge on every side, and the language menu's divider has the same gap on each side.
- The Mourning theme highlights selections in its original peach with dark text again, instead of pink.
- A second Enter in the file dialog's name box waits for a slow folder check instead of running twice.
- A translation file that fails to load reports through the app's own dialog.
- Chinese and Japanese interface text draws in that language's own Windows font (Microsoft YaHei UI, Yu Gothic UI) instead of a Traditional Chinese face.
- On the 98SE theme the dialog close buttons draw the Win98 pixel X, and the System menu's Close glyph stays readable on the Light and 98SE menus.

- Pasting rich text that contains links, such as a draft copied from the Claude desktop app or a browser, keeps its headings, bulleted and numbered lists, code blocks, inline code, and the spacing between paragraphs. Code blocks keep every line and their indentation in a monospace font, and links still work.
- On the 98SE theme the format bar's raised frame runs along its top edge too, so it is framed on all four sides.
- The note card's Tags tile lists tags that are assigned to the note but no longer defined, in gray, so they can still be seen and removed.
- Switching Trash Polka accents waits at most one second in total for the ink, even when several pieces are slow.
- Markdown notes export rendered. Lettered and Roman lists export as numbered lists, and floated content and recordings reach the HTML.
- Nested checklists stay nested on export, and a numbered checklist item keeps a single marker.
- UTF-16 text files import with their front matter, and a sketch with missing parts still opens.
- Importing an image through MCP checks the group before it adds a note.
- A crash is logged once, and trimming the crash log keeps the newest entry.
- A tag whose stored color is unreadable falls back to the default color.

### Changed

- The encrypted database engine is updated to SQLCipher 4.20.0 (SQLite 3.54.1). Existing databases and passwords open unchanged.
- Backing up the database right away moved from Alt+B to Shift+F6.
- Menus and cards draw their text in the full text color in Dark, Black, Light and Trash Polka, keep an even 8 px edge, and show tile shortcuts on a second line. The theme and language rows center their content, and dialog captions match ConfirmDialog's.
- The preview's right-click menu, the lock button's menu, the Trash header's menu and the sidebar side menu are KillerUI tile cards, with each tile's shortcut under its caption.
- The note, group and editor right-click menus, the New note menu and the format bar's own menu are KillerUI tile cards too, each tile showing its shortcut. The note, group and editor cards can be customized: tiles you seldom use move into the card's drawer.
- The tray icon, sort button, search icon, dictation button, mentions strip, text boxes and the unlock dialog's "Use another database" now open tile cards too. The tray card is one row of Open, Quick note and Exit, with their shortcuts, under the KillerNotes logo and wordmark. Small cards keep every row full: four tiles sit two by two. The Databases card puts Delete in its header over four tiles, and the tag card keeps Delete in its header over Rename and Color. Color slides the tag's swatch row out under the tiles.
- The dictation waveform, sketch pad and graph right-click cards are tiles now, with no text rows. Every row is full, and five tiles sit three over two. A sketch object's card keeps Delete in its header, and the graph's Shape, saved arrangement and Forget lists open beside their tiles.
- The rule flyout's choices and the calculator keys draw the film grain over their hover fill, as menu rows and card tiles do.
- On Trash Polka, check boxes and radio wells are solid black, so the ink never shows inside them.
- Trash Polka's ink is kept in a disk cache per screen size, so the first switch to it decodes in about a second instead of rendering. A background builder at idle priority fills the cache after startup, and the ink is released when another theme is chosen.
- The preview's view and title pickers draw on the KillerUI dropdown field again.
- The format bar and its grips keep the arrow pointer. The grab hand shows only while dragging.

### Added

- The calendar's month buttons have tooltips.
- While customizing a card, Alt+arrow keys move the focused tile one place or one row, and a screen reader hears its new position.
- The save and folder pickers have a New folder button (Ctrl+Shift+N). Type a name and press Enter to create the folder and open it; a name Windows won't accept is explained under the box.
- Trash Polka, a new theme under 98SE: black with a tattoo-style ink background in your accent color, from eight accents with Blood red as the default. The ink runs through the note pane, the About and Keyboard shortcuts cards, the calculator readout, dropdown lists, flyouts, the format, find and mention bars, and the preview and outline panes. Under a Windows high contrast theme the ink steps aside for the system colors.
- The format bar can dock in a row of its own above the note instead of floating over its top edge. Switch it with Docked toolbar or Floating toolbar on the format bar's right-click menu, or with Alt+B, as in KillerPDF. Floating stays the default, and a quick drag of the floating bar lands where it is released, from its grip or from any empty space on the bar.
- On Trash Polka, the ink shows at 13% behind the note and 19% behind its rendered preview.
- A global shortcut brings KillerNotes forward, from the tray too. It is Win+Alt+O by default, and the About card can change it to one of four other Win+Alt keys or turn it off.

## [1.7.0] - 2026-11-14

1.7.0 adds context cards and a group manager, improves large notepads, and strengthens copying, exports, and recording edits.

### Fixed

- Undoing a duplicate or template creation cannot delete a newer note, including after a password change. Later Templates and Daily group choices survive template Undo.
- Template copies preserve sketch-label search and leave no partial note or group after failure. Unreadable source content reports an error instead of creating an empty copy.
- Markdown exports preserve user-created and modified files in their media folder.
- Recording edits wait for transcription, and completed transcripts stay with their original recording.
- Editing or converting imported PCM recordings handles metadata chunks and 8-, 16-, 24-, and 32-bit samples correctly. Simultaneous audio startup no longer reports an available codec as missing.
- Read-only notepads reject tag changes without altering displayed tags or reporting a save.
- Multi-note Delete confirms and deletes the whole selection in both the sidebar and Group manager. Deleting notes and undoing deletion keep the sidebar's scroll position.
- Switching notes and refreshing the sidebar avoid rereading or rewriting large pictures. Existing notepads receive a one-time layout update and remain compatible with older versions.
- Imported groups appear in every picker immediately, and nested groups stay under their parents regardless of alphabetical order.
- Detected Markdown shows its sidebar symbol, and converting existing source preserves its syntax without adding escapes.
- The group manager's custom color picker changes the intended note. Open managers refresh after note edits and language changes, and note rows expose their titles to accessibility tools.
- Fast clicks no longer start unintended note or group drags.
- Keyboard context menus follow the current editor selection and focused folder. Group cards open on the first keyboard request. Sketchpad and dictation cards support keyboard opening and focus return.
- Mouse-wheel scrolling follows Windows' line and page settings.
- Rendered notes use localized Copy and Select all commands with properly spaced shortcuts.
- Context cards hide irrelevant sections and unnecessary trailing dividers. Menu icons, shortcut alignment, compact-sidebar dates, dialog close buttons, the footer note-count inset, and the doubled left border in Rendered view are corrected.
- Dialog close glyphs stay centered at different display scales.
- Group manager panes use the theme's pane background and grain instead of the window gradient.
- Graph windows no longer show a gray resize patch in modern themes.
- SketchPad keeps its pane border when clicked and shows keyboard focus separately.
- Scrolled keyboard shortcuts keep a single rounded border.

### Changed

- Notes and groups use context cards with color swatches, matching title colors, larger color markers, and common actions. Multi-note cards apply color, tags, group, pin, and delete to the selection.
- Editor, graph, sketch, recording, database, and tag menus use matching cards with actions appropriate to the selected object.
- The unlock screen groups database choices, shows password errors below the field, and adds Caps Lock and password-visibility controls.
- The sidebar combines sort controls, shows group counts, and uses a compact New note button, distinct Group manager and export icons, and a larger Markdown symbol. Empty sidebar space no longer opens a menu.
- Note creation and folder import live beside New note; whole-notepad export runs directly from the library rail, and Markdown and HTML detection live in About settings.
- Preview uses a compact family dropdown that fits translated labels and blends with its surface, with a code icon for Source; F4 cycles through Source, Rendered, and Split.
- Group manager uses KillerShell folder artwork, matching group and note title colors, and a compact folder-plus New group button.
- SketchPad groups Undo/Redo and evenly spaced Copy/Print actions in its toolbar, with matching-height Zoom and Clear all at the right. Translated controls fit narrow windows, the resize grip has room, and blank pads open without scrollbars or a white corner.
- Dictation actions pair icons with translated captions, including playback and recording edit states.
- Table Style uses a compact two-column layout with its default choice beside Cancel and OK. The table picker also opens Table Style for the current table.
- The New note card groups rich text, Markdown, and today's note as quick actions.
- README, landing screenshots, help, technical documentation, and all translations cover the current Markdown tools, menus, and group workflows. The landing shortcut list matches the in-app overlay.
- Context cards fit their contents and use family menu fonts and selection colors. The Light color picker's caption stays sharp.
- Buttons use flat styling without shadows.
- The Databases dialog uses tighter spacing around its list and controls.
- Manage tags uses tighter spacing and puts Done beside the add controls.
- The copyright at the right end of the footer ends 8 px before the corner grip, the same gap in every Killer app.

### Added

- Group manager (Alt+Shift+O) with a searchable group tree and sortable note table, drag-and-drop organization, shared context cards, rename, delete, and undo.
- Markdown toolbars and context cards insert source syntax for formatting, headings, lists, links, pipe tables, and horizontal rules.
- Duplicate note (Alt+Shift+U), Save as template (Alt+Shift+T), New note in this group (Alt+Shift+H), and Collapse all groups (Alt+Shift+Z).
- A New note in group submenu lists every group and starts a note there.

## [1.6.2] - 2026-11-10

1.6.2 adds page width and table controls, horizontal rule styles, and a pause button for dictation, and strengthens note saving, imports, exports, recordings, and installation.

### Security

- Update signatures must pass a revocation check, falling back to an offline check only when the revocation server cannot be reached. Update metadata downloads are capped at 1 MB, and an install and an update of one folder lock each other out.

### Fixed

- Undo after opening a Markdown note can no longer bring another note's content into it.
- Whole-notepad exports keep each note's content and details together even if the live note changes during export, finish while you keep typing in a large notepad, and clear their temporary copy on the next start if it was still held. Markdown exports also retain pictures and recordings inside table cells and report missing media.
- A failed command-line note update keeps the previous content, format, links, and history together; an invalid group color no longer leaves a new group behind.
- Quick notes save to the selected destination and keep failed appends from duplicating text on retry.
- Changing the file type in the save picker while the name box holds characters no file name can carry no longer crashes KillerNotes; the name keeps its text and shows the invalid-path message.
- Stopping a recording keeps the final audio buffers even if device cleanup needs a retry, while canceling still discards the take. Closing Dictation after a stop whose cleanup failed now releases the microphone.
- A per-user or portable update that fails now reopens KillerNotes instead of leaving it closed, including when antivirus or a locked-down PowerShell stops the update helper from loading, and a published copy that fails its final check is swapped back for the previous version and never started. An update that another install is blocking, or whose installed copy changed, also reopens the copy that is there, and the update report keeps its warning when KillerNotes cannot be reopened afterward.
- An update started from an administrator's copy reopens KillerNotes at normal rights. An update that is applied but cannot record its version in the registry now finishes and reopens instead of reporting failure, and putting the previous copy back after a failed update retries a busy file and survives a leftover from an earlier attempt.
- Update downloads stream to disk with a size cap and an overall deadline, a download refused by its checksum or signature is reported apart from a network failure, and the update check reads only the release's own fields, so release notes that quote them cannot confuse it.
- Updating KillerNotes no longer removes a relaunch another Killer app scheduled for its own update.
- Installing a portable copy refuses to overlap an install or update, and uninstalling preserves other apps' file associations.
- Background imports stop when their notepad closes, even when another notepad has the same filename.
- Canceling or failing a shared-note import no longer blocks an immediate retry.
- Template and daily-note group choices stay with their own database across moves and password changes. Ambiguous older choices need to be selected again.
- A locked notepad set aside by the unlock screen's New database is named with the Gregorian year on Thai, Arabic and Persian region settings instead of a year like 2569.
- The table picker stays open for selection or custom insertion. Table grids remain visible across themes, and insertion moves into the new table. Tables keep their style across inserted rows and columns and when copied within KillerNotes, fit formatted content and pictures, and reject invalid widths before resizing.
- The file picker no longer stalls on a disconnected network folder when it opens, a relative or malformed path typed in the path box is refused instead of being looked up against the wrong folder, a pattern such as *.log typed in the name box filters the list, and a full path typed in the name box can be accepted even when the shown folder failed to list.
- The file picker loads icons and picture previews in the background, refreshes overwritten previews, and restores its position on any monitor. It tries a picture that will not open only once and no longer keeps it locked, enables its button as you type a full path, and changes the file type of a name pasted in quotes without failing.
- A folder typed into the file picker that cannot be opened keeps its reason on the status line after the picker goes back to the last folder that listed.
- About opens at once instead of waiting on the signature check, which can stall for many seconds on a network that drops revocation traffic; the publisher and thumbprint fill in when it finishes.
- Hiding shortcut hints removes the hints the app adds to tooltips in every language, including translated keys such as (Strg+D).
- The Dictation, Sketch Pad and graph windows have their rounded corners, border and shadow again on every theme except 98SE, the Dictation pad's caption no longer shows a doubled texture, and its Print to note and Embed buttons sit on the left so the resize grip keeps its corner. The graph window's close button shows its X, the Backups dialog's buttons no longer overlap each other, and on 98SE the close button on dialogs no longer runs into the window frame. The About card no longer leaves extra space below its options.
- The unlock field's dots and caret sit in the middle of the box.
- The database name in the title bar sits level with the library icon beside it again instead of three pixels low.
- Release preparation stops when package restore or vulnerability checks fail.

### Changed

- Table shortcuts use Alt+Shift with a letter for the action: A and B insert a row above or below, L and R insert a column left or right, and D, C and X delete the row, the column or the table. They replace Ctrl+Shift+1 to 4 and 7 to 9.
- Updated the SQLite bindings to 10.0.15 and Markdown processing to Markdig 1.6.0.
- Single-line text fields are as tall as the dropdowns beside them, so form rows line up instead of the text boxes standing oversized.

### Added

- Table Style (Alt+Shift+S) groups solid, dotted and dashed borders, line layout and thickness, spacing, row and column headers, and column sizing in one dialog. Changes preview on the note; Cancel restores it, OK makes one undoable change, and an optional default applies to new tables. (#31)
- Page width presets in the footer and the editor menu: Full, Wide, Medium and Narrow (Alt+Shift+W, E, M and N) cap the text column and keep it centered, so a table no longer stretches across a wide window. The choice is remembered. (#31)
- Dictation can pause mid-recording: while recording, the Play button becomes Pause and Resume (Alt+P), nothing is captured while paused, and Stop ends the take as usual.
- Horizontal rules can be solid, dotted or dashed, thin, medium or thick, and any color. Hovering the rule button opens the style flyout (or press Down on it); the next rule takes the style picked, rules inside the selection change with it as one undoable step, and HTML export keeps the look.

## [1.6.1] - 2026-11-01

1.6.1 keeps locked work with its own notepad, makes failed exports and imports leave nothing broken, hardens updates, fixes folder picking, and moves KillerNotes onto the shared Killer Tools kit.

### Fixed

- Keyboard focus cues respect the theme, Windows contrast refreshes are coalesced and restore frame colors, and picker selections keep text and icons shadow-free.
- Edits held through a failed automatic lock stay with the database they came from, recordings included. A same-named file in another folder cannot receive them, a second failed lock no longer replaces the first one's edits, and Windows sign-out, updates and installs stop for them instead of losing them.
- An open sketch or recording waits behind a lock for its own notepad, so opening another notepad from the locked screen no longer shows it. Search text is cleared at the lock, and the quit prompt no longer names held notes from a notepad that is not open.
- A Markdown export that fails partway no longer changes the previous export's pictures or recordings, and exports now include a note's recordings. The new files land under their own names, and the old ones leave only after the new text is in place.
- Exporting a whole database as .kndb writes to a staged copy first, so a copy that fails partway leaves the previous export as it was.
- A document import that fails leaves no empty note behind, so retrying no longer stacks up placeholders.
- KillerNotes can no longer end up with no notepad open and no locked screen after a failed open or a canceled unlock, which could crash it. Canceling the password prompt for another notepad now returns you to the one you were in without locking it first.
- Edits held through a lock whose note was since deleted or changed come back as a new note in their own notepad, so they can no longer refuse a Windows sign-out forever.
- Backing up the open notepad no longer shares its live database connection with autosave and the lock timers, and Done and Esc wait for the copy.
- Restoring a backup copies to a staged name first, so a full disk leaves nothing half written.
- A quick note whose save fails leaves no empty note behind, and an open quick-note draft stays hidden behind a lock and comes back after its notepad unlocks.
- A read-only notepad refuses delete, restore, pin, new note, group changes and Empty Trash with its reason, where several of these did nothing or quietly cleared the Templates and Daily notes settings.
- Trashed notes refuse table edits, floating object drags, recording re-embeds, auto-links and Replace, as their other edits already did.
- The Templates and Daily notes groups follow a group that is renamed, moved or deleted, and dropping a group on its own header leaves it alone.
- Mid-gray text colors you chose survive reopening the note. Only black, white and theme text tones follow the theme.
- An all-users update reopens KillerNotes for the signed-in user at normal rights, whether it finishes or stops early. Windows was refusing that relaunch, so the app stayed closed. Files left behind by earlier failed updates are cleared when the next update is staged.
- Update helpers load PowerShell modules only from Windows' own folder, so a module planted in your Documents cannot run inside them as administrator; an all-users uninstall writes its cleanup script to a folder only administrators can open; an uninstall stops with the retryable code 1618, removing nothing, while KillerNotes is still running; a stalled update says so instead of silently doing nothing; and the window no longer freezes while an update is handed off.
- The elevated part of an update compiles its helper code in a folder only administrators can open, so another program running as you cannot slip code into it, and an update that finished is no longer reported as failed when the app cannot be reopened afterward.
- Updates keep working after the publisher's code signing certificate is renewed. A release must still carry a valid signature naming the same publisher, but no longer the exact certificate of the installed copy.
- An update that cannot finish because the app did not close says so in its recovery report, the Update button stays off once an update has started, and a translation file can no longer give a setting the wrong kind of value.
- Uninstall stops and says so while KillerNotes is still running, where it used to remove the Add/Remove entry and leave the exe behind. It keeps your settings and takes the files an interrupted update left in the folder.
- An all-users uninstall reports the elevated copy's real result, so package managers see a declined prompt or a running copy instead of success, and its script runs from a folder only administrators can open.
- An update that cannot start says why instead of just showing the Update button again. A declined UAC prompt stays quiet.
- The Databases button works on the locked screen, so another notepad can be opened, or a new one made, without the locked one's password. The locked notepad stays closed until its own password is given.
- Exit from the tray icon brings the window back and closes it the normal way, so the prompt about a locked note's unsaved edits can call the exit off. Before, KillerNotes quit whatever the answer.
- Picking a folder to import, to export the vault into, for backups or for the data folder takes the highlighted folder, as Explorer does. In 1.6.0, Open did nothing while a folder was highlighted, so Import a folder of notes could not be finished from a folder that held only subfolders.
- Blood, Cyanotic and Greed load again after their rows took a cream selection gradient.
- F3 and Shift+F3 navigate global search matches and continue between matching notes, preserving the active match through editor refreshes, and the find bar's F3 no longer loads every result on the way to the next match. (#18)
- File dialogs stay responsive on slow or crowded folders, cancel stale loads and identify incomplete listings.
- Dialog title bars match the rest of the dialog in every theme except 98SE. They had their own band, a lighter strip in Light and a gradient in several dark themes, and the title bar painted its film grain twice.
- The tray icon's menu opens from the pointer upward, out of the notification area, the same way in every Killer app. A short menu no longer covers the tray icons and a taller one no longer floats about 40 pixels above them.
- The locked screen keeps film grain when it is enabled.
- Black table headers match the content surface, softer grain keeps dark surfaces from looking gray, and a faded theme-menu divider separates Film Grain from Fonts.
- The file picker's recent locations and places lists are named for screen readers again, as they were in the old picker.
- Markdown and HTML export keep what the note holds: spacing around bold text, encoded link addresses, nested lists, headings, checkboxes, strikethrough, a numbered list's starting number, several paragraphs in one list item or table cell, and literal *, _ and backticks. Wiki links in rich notes stay live links, and a link the app will not open is written as its label and address in plain text.
- Folder import applies the preview's size limit when the note is built, reads FLAC recordings of any bit depth, lists junctions, links and folders it cannot read instead of stopping, and does not follow a link back up the tree. Online-only OneDrive folders still come in.
- Record stops playback of the old take and clears its undo step and slice marks. Embed after an edit replaces the recording it placed instead of adding a second one, and a further Save changes works.
- Speech model downloads can be canceled on a stalled connection, leave no partial file, and a download that is cut short is reported and not installed. Scrubbing the waveform seeks once when the mouse settles.
- The sketch pad's eraser follows arced lines and arrows, a busy clipboard no longer crashes it, a window change mid-gesture ends the gesture cleanly, and large pictures no longer slow every redraw.
- In the note graph, By connection leaves locked notes where they are, Color by group keeps their outline, Show labels survives clearing an isolation, a saved arrangement fits the current window, and single-letter shortcuts ignore Ctrl and Shift.
- Regex find treats ^ and $ as line ends, pasting a picture survives a clipboard held by another program, line formatting stops at the end of the selection, and moving the mouse over long notes with tables, checklists or Ctrl held no longer stalls.
- Preview opens in the mode you last picked on any note that can preview. A blank note or a note opened during a search opens in Source, Find brings the editor back from Rendered, and a markdown note's title row carries the preview chip, since a markdown note has no format bar.
- Ctrl+N then Alt+Left returns to the note you left, following a wiki link works while a search filter hides the target, tag shortcuts stay correct after the list refreshes, and the sort menu matches the sort buttons.
- Double-clicking a scroll bar or empty space in a list no longer opens or restores the selected row. Esc cancels the input dialog, rename errors show, a case-only rename works, Enter moves from the first password box to Confirm, and a window saved while minimized remembers it was maximized.
- Holding F5 no longer records a collapsed sidebar as its width, and Enter in an empty F1 search no longer runs the first shortcut.
- The HTML preview reads hyphenated attributes and a stray less-than sign correctly, and a horizontal rule reads as a rule on export. Comments in HTML, XML and Markdown code blocks highlight as comments even after an apostrophe.
- The command line accepts --json after a flag, counts tags and matches wiki links across accents and special characters, cuts --max-chars on a whole character, gives whole-notepad export and import ten minutes to finish, and resolves a relative path on a second launch. The bridge agrees on one size limit and says when a request is too large.
- Notes dragged out of a locked notepad and working dictation audio are removed from TEMP at lock, a note titled like a Windows device name exports safely, and the app no longer spins a processor core when its command pipe's name is taken.
- Tooltips made of one key-like word stay readable with shortcut hints turned off.
- Website carousel and slide descriptions are translated in every supported language.

### Changed

- The About card's Quick note shortcut moves to the left column, which evens out the two columns of options.
- Self-update runs on the family update code, which adds signature checks inside the update helper, pinned publication folders, same-publisher replacement and stable-only releases to every check KillerNotes already made. Installed paths, registry keys and the exe name are unchanged, and the About card keeps its keyboard focus behavior through the shared About code.
- KillerNotes takes the family theme engine, control styles and palettes from the KillerUI template, so its buttons, captions, menus and dialogs match the other Killer apps, and Alt+drag moves any window.
- KillerNotes takes the family language manager, app size and more kit files from the KillerUI template, dialog confirm buttons show the family accent outline at rest, and dragging uses the family hand cursors.
- Confirmation prompts use the family dialog frame, and the tray, system menu, About card and region formats run on the shared family code with the same behavior as before.
- Rail menus open beside the button that opened them, while the theme and language menus keep the pane corner, using the family flyout placement.
- Every open, save and folder prompt uses the family file picker card, and choosing a folder gets its own Select folder button instead of a file list workaround.
- The window chrome and caption centering come from the shared KillerUI template code. Fullscreen, corners and window placement behave the same, and caption text can sit about one pixel differently.

### Added

- Explorer's Open with and command-line file opening support RTF, LOG, HTML and HTM files, using the same import behavior as Ctrl+O. (#29)
- About groups settings in two columns and can hide shortcut hints in menus and tooltips without disabling keyboard shortcuts. Hover tooltips clear large pointers while preserving custom placement.

## [1.6.0] - 2026-10-21

1.6.0 makes saves, backups, updates and recordings safer, speeds up offline transcription, and adds Lock now, Quick note, folder import, search filters and backup checks.

### Fixed

- Failed saves preserve unsaved edits for retry or text/RTF export, block actions that would discard them, and save note content, links, history and sketches together.
- A failed password change keeps the original database and complete recovery copies, reports temporary copies it cannot remove, and can be retried right away.
- Reordering or canceling a note drag no longer leaves an unencrypted copy of the note in the temp folder; files for drags out of the app are cleared on the next start.
- Sketches and recordings stay editable and playable through saving, floating, printing, copying and pasting into any note or database, and when other images are added or removed. Restoring a version brings back the drawings and takes it was saved with, and recordings lost by earlier versions reappear at the end of their note.
- Install, update and uninstall keep databases and other files inside the installation folder. Self-updates no longer run a script from the temp folder: administrator updates show KillerNotes in the approval prompt and verify the update in protected staging, a failed update keeps complete copies of the program and a recovery report, install handoffs wait for the previous app to exit, and silent installs and updates return retryable code 1618 while KillerNotes is running.
- Backups: each notepad keeps its own last-backup time and retention, even when two share a name, ambiguous older backups are kept, and long database names work. Before, switching notepads made the other one look never backed up, so it backed up again at once.
- Offline transcription is several times faster again: the speech engine update had shipped a baseline-only CPU build. The engine is no longer inside the app; it downloads with the first speech model, in the build for the processor (AVX2, AVX, SSE4.2 or baseline), checked against pinned hashes. Transcription starts correctly, keeps its settings, and opens models from folders with non-English names, and models downloaded by earlier versions are moved into one shared folder instead of downloaded again.
- A failed export leaves the file already at that name untouched instead of a partial copy. HTML export and rich copy encode link addresses safely and keep only web and email links live; other links keep their text.
- Renaming or deleting a tag updates every note or none of them when a write fails.
- Replace and Replace All preserve formatting, embedded content and regex captures across paragraph breaks, support one-step undo, and reload the open note even when it leaves the search results. (#14)
- Formatting shortcuts, inserts and dictation no longer change notes in the Trash or in a database open read-only, and say why.
- Search, Find in this note, the title-bar match count, wikilinks and the CLI all match text the same way: case and how a letter was typed never matter in any language, accents always do. "café" finds "CAFÉ", and Greek or Cyrillic titles link regardless of case. Regex Find stops a runaway pattern after one second and says so, without changing the note.
- Markdown notes keep list and table text when saving, keep tables as tables when converted to rich text, and paste rich content as plain text.
- Pasting tidies only the pasted content, leaving the rest of the note's spacing and table colors alone, and HTML with a cut-off script or style tag no longer freezes the app. Highlighted text keeps its dark text on yellow after reopening or pasting, in every theme.
- Delete and Backspace remove a selected image, inline or floated, instead of the character beside it.
- Imported notes show their links, backlinks and graph edges right away, and notes imported earlier are indexed on the next open.
- Switching databases clears Back and Forward history; reopening the same database preserves it.
- CLI and MCP: a client that stops reading a large reply no longer blocks later clients, values that look like options (such as content of "--title") stay values, repeated options are rejected, and write commands wait at most 30 seconds before exiting with code 3, meaning the change may or may not have been made. A stalled connection to the single-instance channel is dropped after five seconds, so opening files from Explorer keeps reaching the running app.
- Cached native libraries are checked against the app's own copies by hash and replaced when they differ, and a database engine that fails to load is reported instead of failing later.
- Keyboard focus is visible on check boxes, radio buttons, combo boxes, theme swatches and the caption buttons in every theme, instead of Windows' black dotted box that disappeared on dark themes. Screen readers name the color picker's Red, Green, Blue and Hex fields, the find bar's close button and the file picker's Up and Recent locations buttons. Dialog buttons grow with their caption, so Cancel is no longer cut off in German, Kazakh and Ukrainian.
- Wheel input over the logo adjusts app size even when the editor or note list has focus, and Ctrl+wheel over the sidebar adjusts note density.
- The speech-model menu opens beside the microphone button while keeping its 8px side inset.
- Preview sizing respects the current monitor's work area and relaxes split-pane limits on constrained displays.
- File pickers use theme content colors and app icons; 98SE dialogs have full bevels and compact fields. Menus, search, buttons, SketchPad, Dictation and shortcut labels use embedded Killer Sans. The database name uses KillerPDF's filename font, aligns with the database icon, and uses dark text on the 98SE Yellow title bar. Sidebar fades stop at scroll limits and stay off in 98SE, shortcut and font cards show overflow with scrollbars clear of Close, and the footer copyright sits further from the corner grip.
- Website: the screenshot viewer has a Close button and keeps keyboard focus inside while open, and the install notes say /silent installs for all users only when run as administrator.

### Added

- Lock now ends an unlocked session without quitting: the lock button's menu or Ctrl+Shift+U saves the open note, hides every note and closes the notepad until its password is entered again. A notepad with a password also locks when Windows locks or sleeps, and optionally after the computer has been idle for 5 to 60 minutes (About card). An unfinished sketch or recording waits behind the lock, and edits that could not be saved before an automatic lock come back after the unlock.
- Backups are checked before they count, and a footer warning stays up while a notepad's backups are failing or overdue, with the reason. Manage databases shows when each notepad was last backed up, and Test restore in Backups reads a backup back from a temporary copy, checking every note and attachment, without touching your notepads.
- Quick note: a small box for a thought, opened from the tray icon's menu, the taskbar icon's right-click menu, KillerNotes.exe --quick-note or Win+Alt+N, which the About card can change to one of four other Win+Alt shortcuts or turn off; shortcuts another app holds are greyed out. It saves a new note to Inbox or another group, or adds to today's note, without touching the open note, and keeps the draft when closed or while the notepad is locked. The About card can keep the tray icon while the window is open.
- Import a folder of notes (Alt+Shift+I, and import-folder for the CLI and MCP) brings in a KillerNotes export, an Obsidian vault or another app's Markdown export: folders become groups, front matter gives titles, tags, dates, pins and colors, links point at the imported notes, and local pictures and WAV or FLAC audio come with them. A preview shows what will happen and what is skipped before anything changes, the import lands in one step or not at all, and importing the same folder again skips what already came in.
- Search filters: tag:, group: (with subgroups), title:, after:, before:, created: and in:trash, plus "quoted phrases". The filter button beside the search box (Alt+Shift+F) inserts them and saves or recalls searches, which are kept in the notepad. The status line and the match count's tooltip say what was searched.
- KillerNotes appears under Open with for .md and .txt files without becoming their default app. Opening one, or picking it with Ctrl+O, imports it with the folder import's rules, and opening the same unchanged file again opens the note it became.
- The footer shows whether the open note is saved and, with a padlock, whether the notepad has a password; the padlock stays open until the latest changes are in the encrypted file. Lock now, the first backup, an export, an import and a quick note each explain themselves once in the status line; About turns these tips off.
- A notepad with no notes offers three ways to begin: start writing, open the sample notebook (its own notepad, Sample notes, never mixed into yours), or import a folder of notes.
- F1 opens the shortcut list on a search box marked with a magnifying glass: type to find an action by name or keys, and Enter runs it. The list includes Win+Alt+N for Quick note and the link graph's keys.
- The link graph and recordings work from the keyboard. In the graph, Tab and Shift+Tab move between notes and announce each one, Home and End jump to either end, the Apps key opens a note's menu and Enter opens it. With the caret beside a recording, Alt+Shift+P plays or pauses it and Alt+Shift+Up and Down change its volume, also on the note's context menu.
- Added Slovenian across the app, installer, help, website, and keyboard shortcuts, including startup installation and removal prompts. Corrected punctuation in app and website translations.

### Changed

- Export all notes as markdown makes a dependable copy to leave with: each export gets its own dated folder, pictures, sketches and recordings are written beside each note (floated ones included), links whose file name had to change are rewritten so they still land, each note carries its KillerNotes id, pin and title color, and killernotes-export.json lists every note and its files. export-report.md is always written, says what was lost or could not be carried and what is never exported, and reports a read-back check of every file. The export runs in the background with Cancel, a canceled export leaves nothing behind, and exporting a password notepad warns that the files are plain text.
- The link graph opens about four times faster in large notebooks, the backlinks strip refreshes about twice as fast, and title-bar search counts its matches in seconds instead of minutes.
- KillerNotes is per-monitor DPI aware, like KillerPDF: with two monitors at different scales it stays sharp on both instead of blurring on one.
- Buttons and menus follow one style per theme: only + New and a dialog's main action are filled with the accent, with text in the theme's own dark tone, and + New has a soft bevel that sinks when pressed. In 98SE, + New stays gray until pressed and menu highlights follow the chosen accent. Other buttons keep the plain face, an active sort button shows the accent on its edge and icon, hovered menu and list items show their text in the accent (adjusted only as far as needed to stay readable), and focused text fields brighten their own edge instead of turning the accent color.
- Theme colors: Light is shades of gray with nothing white. Menus, the format bar, the links strip and the preview and outline panes sit darker than the panes and the background in Dark, Decay, Ectoplasm, Malaise and Mourning. Greed and Cyanotic use their cream accent instead of white, Sepulchre's accent buttons are brown with teal-edged neighbours, Ectoplasm's menus hover in its yellow with dimmer separators, and the Dark theme's red accent is the brand red again instead of a pink tint.
- Wordmarks and headings are raised with a subtle bevel in their own color, over their soft shadow. Film grain has crisper specks; Black shows only its bright specks at half the strength and Dark's grain is slightly lighter, so menus, panes and the background stay distinct. The About, Fonts and Keyboard Shortcuts cards' edges and the Shortcuts list's top rule follow gradient themes, and the larger Lacquer + NEW label fills its button and becomes a large plus sign on narrow sidebars.
- Note text runs the full height of the pane and fades out at the top and bottom while there is more to scroll that way, like the note list, with the keyboard focus outline just outside the text. Clicking a heading in the outline scrolls the preview to it, side by side or preview only, and the outline and preview panes run square up to the title rule.
- Title-bar search highlights each word and shows body-match and matching-note totals. Its icon's menu or Alt+F3 collapses the field to one icon; clicking it or pressing F3 temporarily expands it. With Hide Searchbar selected, clearing the search and clicking away collapses it again. Search highlights stay beneath overlay cards. Find in this note stays local; confirmed cross-note Replace opens in the same solid, grained panel without moving the search box, and closes when clicking elsewhere.
- The About card's options sit in two columns, app options on the left and tray and Quick note on the right, with the two lock options underneath, and its content sits 8px from its side edges. Manage databases lists each database on two lines, with the retention help and data folder in tooltips. The lock button's menu opens in the note pane's top-right corner, and the caption buttons are 1px shorter so the red Close hover no longer touches the edge below.
- Updated SQLCipher to 4.19.0, FLAC to 1.5.0, Whisper to 1.9.5, SQLite bindings to 10.0.13, and Markdown processing to Markdig 1.4.2. Release builds refresh the CLI's dependencies to prevent SQLite version conflicts.
- Refreshed the demo notebook with public app screenshots, linked workflows, release boards, editable table examples and highlighted AMORT/WURSA code excerpts.

## [1.5.1] - 2026-10-19

### Added

- Added a right-hand position for the sidebar and its rail, picked from the rail's right-click menu or with Alt+Shift+Left and Alt+Shift+Right. The arrow of the side the sidebar is already on collapses or expands it.
- Rail buttons can be dragged into any order, which is remembered. Theme, language and shortcuts stay together at the bottom of the rail.
- The `create` and `update` commands take `--content-file` for Markdown longer than a command line can hold.
- Installed copies add their folder to PATH, so commands such as `killernotes list` run from any new terminal. `killernotes --help` lists commands, and `--cli` stays compatible. Portable copies run from their folder or full path. Uninstalling removes the installed PATH entry.
- Added Start with Windows to the About card. It starts KillerNotes minimized on the taskbar when you sign in, and stays off until you turn it on.
- Added Close to system tray to the About card. With it on, closing the window keeps KillerNotes running in the notification area, where its icon brings the window back or exits; it stays off until you turn it on.
- The shortcuts overlay lists Ctrl+Tab, which moves keyboard focus out of the note while Tab keeps typing in it.
- Alt+Shift+G turns Film Grain on or off. It is listed in the shortcuts overlay, and the keyboard map has a new Alt+Shift layer for it.
- The website's top bar has a Microsoft Store button on every page, and the MCP page has a Microsoft Store button for KillerMCP.
- The website's About page lists KillerBench and KillerShot under Also try, with larger app icons.

### Changed

- Film grain is softer and shows on every theme, Black included. Its specks come in many shades, and some lean toward a color opposite the theme accent, such as purple on green and orange-brown on blue and red.
- Rail buttons and the collapse arrow sit centered across the rail on either side, with the same space toward the sidebar and the edge, and the arrow is larger. The side choices in the rail's right-click menu show a picture of each position.
- Note titles in the sidebar are slightly larger, so they stand apart from the preview line and date under them.
- The New note button is filled with the theme accent so it stands out from the quieter sort buttons, and shrinks to + before the sort buttons would wrap under it.
- The sidebar starts 20px wider, and the width you drag it to is remembered the next time KillerNotes opens.
- The website's top bar Download button uses the same font and height as the other top bar buttons.
- The keyboard focus outline is a thin one-pixel dotted ring in the theme accent instead of a thick dotted line, and uses the text color where the accent would be too faint to see.
- Primary, outline and secondary buttons sit raised on a soft shadow that lifts on hover and sets down when pressed. 98SE keeps its flat beveled buttons.

### Fixed

- Shared notes and imported databases keep editable sketches and embedded audio; notes made from templates keep their audio too.
- Editing a recording stays with its original note, even after switching notes, and cannot replace audio in another database.
- Network databases reserve one writer before changes begin, and a crashed app releases the reservation.
- Backups made in the same minute keep separate snapshots, and a failed backup does not replace an earlier copy.
- Importing a shared note or database is all or nothing, so a file that fails partway no longer leaves some of its notes behind.
- Malformed MCP requests no longer crash the app, and a client that stalls mid-request no longer blocks later CLI and MCP commands.
- Windows contrast themes now use system colors, including custom note and group titles, without changing saved colors or theme preferences.
- The cursor can no longer land inside a horizontal rule, so text typed after moving up or down past a rule no longer comes out tiny (#28).
- The window opens fully on screen on a small or high-scaling display, or when its saved size came from a bigger monitor, instead of running off the edges.
- The command line accepts an optional trailing --json while keeping its existing JSON output.
- In a note that mixes languages, syntax highlighting colors each line in its own language. A `# comment` line no longer switches the whole note to markdown, comments inside a script stay comments, and a shell line such as `export PATH=$HOME/bin` reads as Bash instead of PowerShell.
- On the Light theme's Yellow and Orange accents, buttons, links, tabs and accent icons keep their color with a thin gray outline around accent text and icons, instead of turning near-black or brown.
- Gray, menu and accent text reads at 4.5:1 contrast or better in every theme and accent, and the footer's version and copyright are slightly dimmed.
- The Dark theme's Red accent stays a true red on buttons, lines, scroll bars and the website's accent swatches, and only small red text uses a lighter red.
- The website's text and accent colors read at 4.5:1 contrast or better in every theme, and a narrow top bar shrinks the Microsoft Store and MCP buttons to their logos and moves links into a More menu instead of wrapping.
- On the website's Light theme with the Yellow or Orange accent, links, headings and labels keep their color with a thin gray outline instead of turning olive or brown.
- The exe's file properties show Steve the Killer as the copyright holder instead of leaving it blank.
- Screen readers no longer read toolbar, format bar, menu and title bar icons as unreadable symbols, and every part of each scroll bar now has a name. File-picker rows announce folder and file names.
- Tab no longer stops on hidden links, which screen readers announced as the window.
- Screen readers and accessibility checkers no longer report empty text or the hidden parts of scroll bars as items on screen.
- Each group of option buttons is one Tab stop that lands on the selected option, and the arrow keys move between its options.
- Turning off Film Grain removes the grain from the note pane too.
- The file picker's close button turns red on hover without filling a red block, like every other dialog's close.
- Group and Trash headings in the sidebar sit centered in their row and its highlight instead of low against the bottom edge.
- The format bar's top corners are square where it hangs from the top of the note pane, and round only when the bar sits flush in a corner of the pane.
- The website top bar no longer leaves extra space under the wordmark and buttons.
- Theme and language radio buttons and the Film Grain checkbox line up with their labels again.
- On the website, text on accent-colored buttons, tabs and highlights switches to white or near-black for contrast, so it is never white on yellow.
- Theme names, the preview modes, the unlock dialog buttons and other labels that were still in English are translated in every language, and the Hungarian Open dialog lists file types correctly again.
- The website's MCP page, release details, contact cards, carousel controls and remaining labels are translated in every language.
- On phones, the website's logo, download hash, Technical model table and file paths fit the screen instead of making the page scroll sideways.
- The database name in the title bar sits on the baseline of Killer in the wordmark instead of 1px below it.

## [1.5.0] - 2026-10-15

### Added

- Pasting tab separated, space separated or CSV data into a table fills its cells from the caret, adding rows and columns as needed.
- Right-clicking in a table opens a Table menu to insert rows above or below, insert columns left or right, and delete a row, a column or the whole table. Each action also has a shortcut, Ctrl+Shift+1 to 4 for inserting and Ctrl+Shift+7 to 9 for deleting.
- Added a Film Grain switch to the theme menu. It is on by default, and turning it off removes the grain texture from every surface.
- Added the Windows 11 snap layouts menu to the maximize button.
- KillerNotes checks for updates on startup and offers a newer release in a dialog with an Always check on startup box. A Check for updates on startup checkbox on the About card turns the check back on.

### Changed

- The wordmarks use Punktype and Lacquer, the sidebar group and Trash headings use Lacquer, and the interface text and footers use Killer Sans, in place of the typewriter font in the app and on the website.
- Confirm, install and uninstall dialogs use the family setup dialog layout, with a notice icon, a larger Lacquer heading and evenly sized buttons.
- The Malaise theme's note pane is a shade darker than the window around it, in the app and on the website.
- Every context-menu action shows an icon beside its keyboard shortcut, including the graph, SketchPad, recording, format bar and file picker menus, and the syntax, word wrap and spell check rows keep their icon in the same column as the rest.
- The Light theme draws a softer shadow under the toolbars.

### Fixed

- On the 98SE theme, the interface, sidebar, menus and dialog captions use Microsoft Sans Serif instead of Killer Sans and Tahoma.
- Cut and copy finish as soon as the text is on the clipboard instead of stalling for seconds and reporting a busy clipboard, and right-clicking a large selection opens the menu promptly (#19).
- A table copied from a web page, Excel or Word pastes as a table with all of its rows, instead of as lines of text.
- Selecting a table and pressing Delete or Backspace removes the table instead of leaving an empty grid behind.
- In Split preview the window can no longer be made narrow enough to push the preview past its right edge at larger app zoom levels or with the sidebar and outline open.
- Silent installs refuse an exe without a valid signature and exit with a specific Windows code when another install is already running, access is denied, the disk is full or the install is cancelled, instead of always exiting with 1.
- A silent install started without admin rights, as the Microsoft Store runs it, installs for the current user with no prompt instead of failing.
- Chocolatey uninstalls run the silent uninstaller and fail with its exit code instead of opening the uninstall prompt.
- Icon-only buttons give screen readers the name from their tooltip, including tooltips with formatted text, and controls reached with the keyboard show a dotted focus outline, drawn just outside small icon buttons so it no longer covers the icon.
- Search highlights stay visible after replacing a match without needing to scroll (#27).
- Kept app icons sharp at fractional display DPI and app zoom by caching exact pixel sizes from a covering source and aligning the final draw to device pixels.
- Mixed notes highlight commands independently of prose and separators, including pasted lines within one paragraph.
- Submenus attach consistently to their opening rows, with native direction and screen-edge placement.
- The active sort button is filled with the selection color, so it stands out in the Light, 98SE, Greed and Cyanotic themes (#25).
- Installed Apps lists Steve the Killer as the publisher after an update, instead of keeping the old "Steve / thekiller.net" label from the first install.
- Dialog title wordmarks keep the main window's dark halo behind the app name on the Light theme's Yellow accent, so the yellow no longer fades into the title bar.
- Active and hovered sidebar rail icons show the yellow accent with a dark halo on the Light theme's Yellow accent, instead of near-black.
- The wordmark has a soft shadow on the Light theme too, so it no longer looks thin on the light title bar, and the dark themes use the same lighter shadow as the rest of the Killer Tools family.
- "Killer" in the title bar wordmark uses the main text color, so it reads as strongly as in the rest of the family.
- The title bar icon is 27px and has its own 27px image, so it is a little larger and sharper.
- Button gradients start at the outline color and darken toward the bottom, so a hovered button no longer looks darker than its border.
- Long checkbox labels in dialogs wrap instead of running past the edge.
- Centered website logos with space above and below and corrected current features, runtime requirements and documentation.
- Menu separators draw their divider line instead of leaving an empty gap.
- Context menus use Killer Sans UI like the rest of the interface instead of Segoe UI.
- The format bar no longer covers the note title when it is moved to the left or the middle of the pane, and a long title stops short of the bar instead of running under it.
- The outline lists the # headings of a note detected as markdown, not only of notes saved as markdown.
- Line numbers sit beside the text on heading lines and no longer crowd the next line after a horizontal rule.
- The current find match is as see-through as the other matches and is marked by its outline, so the word it points at stays readable.
- The keyboard shortcut categories on the 98SE theme use the darker Light theme colors, so the headings and keys are readable on the gray background.

## [1.4.3] - 2026-10-08

### Fixed

- Switching notes or themes with search open stays responsive, and the current match has a visible outline (#26).

## [1.4.2] - 2026-10-07

### Fixed

- Cross-note find skips results without a matching body hit, including title-only matches and unreadable notes (#18).
- Font-size slider drags apply the final size once on release, keeping large selections responsive while dragging (#19).
- Sidebar sort mode and direction are remembered between launches and kept when creating notes (#25).
- Moving notes between groups keeps the sidebar at its current scroll position (#17).
- Light wordmarks match the family shadow settings. Only the yellow accent keeps its shadow.
- Rail right-click menus align 8 pixels from the side and bottom content edges.

## [1.4.1] - 2026-10-07

1.4.1 improves keyboard access, note scrolling and theme contrast.

### Fixed

- Trash retention is configurable in Manage Databases, including an option to disable automatic cleanup (#20).
- Dialog fields, tag controls, Help, About, Fonts, the outline, templates and table picker support keyboard and screen-reader use, with focus restored on close (#22). (Thanks @digitaldarragh)
- Note scrolling matches the sidebar's wheel speed, including at different editor zoom levels.
- Shared theme colors, dropdown highlights, footers, title styling and shadows match the family palette, including cream Blood, Greed and Cyanotic wordmarks. Database selection text stays readable across gradient fills. Rail flyouts sit 8 pixels from the rail and bottom content edges.
- Light/Yellow uses true yellow for the wordmark, accent lines and radio buttons, with neutral dark text instead of olive brown. Only the yellow wordmark accent has a shadow.
- 98SE Red is a true maroon again, so it no longer looks like Magenta.
- Moved the shortcuts guide link away from the close button.
- Technical diagrams remain readable in the two-column layout and when enlarged (#23).

## [1.4.0] - 2026-10-06

1.4.0 replaces the legacy preview engine, adds outgoing links and code highlighting, and improves editing, recovery, and navigation.

### Added

- Keyboard access now covers note actions, dialogs, and tools, including database context menus, with matching menu hints and a synchronized shortcut guide; the CLI adds sharing, export, templates, recovery, groups, tags, and backups.
- The note's link strip now includes outgoing links, including targets that do not exist yet.
- Fenced Markdown code blocks use their declared language for syntax highlighting.
- A dimmed loading overlay shows while the startup database and initial note open, hiding the empty-note prompt until loading finishes.
- Dragging a note to the top or bottom edge of the notes list scrolls it, so groups out of view can be reached.
- Ukrainian, Norwegian (Bokmål), and Brazilian Portuguese localization.
- Added a silent uninstall, `/uninstall-silent`, registered as the quiet uninstall so WinGet and other package managers can remove KillerNotes without a prompt.
- Added yellow and magenta accents to the neutral and 98SE themes.
- Syntax audit logs include timing for tokenizing, resolving positions, painting, and complete highlight passes.

### Changed

- The markdown and HTML preview is now drawn by the app itself instead of the Internet Explorer engine, so it follows the theme and grain and keeps its rounded corners.
- Hover descriptions and shortcuts appear on separate wrapped rows; the format bar has a right-click menu, with heading levels available directly.
- The language menu shows its 19 languages in two columns with a faint divider that fades at both ends.
- Selected states, accent picker pills, and filled or hovered buttons use gradients outside 98SE; accent swatches lift subtly on hover, Light buttons have softer gray borders, and yellow wordmarks match their accent.
- Menu rows now show accent text and icons on the theme's hover color.
- Line numbers use a numbered-row icon to distinguish them from the heading outline.
- Toolbar and link-strip chevrons match the sidebar's color-only hover; the link-strip chevron reverses when folded.

### Fixed

- Pressing F4 to leave the preview no longer crashes with an "Unknown Hard Error".
- Cross-note replacement handles formatted text correctly and keeps links accurate through undo (#14).
- Read-only notebooks reject checklist and heading changes.
- Restoring the oldest saved version works when history is full.
- Restoring an older note title offers to update incoming links through the rename dialog.
- Templates and daily notes use the latest title edits immediately.
- Previews render Markdown and HTML together and preserve angle-bracket placeholders and code examples.
- Removed the preview's inset frame and restored dragging its split-view divider.
- The mouse wheel scrolls the notes list a full step per notch again and scrolls the note under the pointer after sidebar selection.
- Text stays sharp at app sizes other than 100%.
- Pinned places in the file picker can be dragged into a new order.
- Ctrl+wheel changes picker views and icon sizes, and image previews keep their texture and thumbnail shadow.
- Fixed picker, dialog, Graph, and SketchPad frame corners, close-button hover contrast, and the corner alignment of SketchPad and Dictation close buttons.
- Restored slider tracks and corrected note and group title, database, dialog, menu, toolbar, and footer contrast, with quieter themed footers and subtle gray Delirium dividers.
- The notes list keeps rounded selection corners at narrow widths and no longer fades its last row at the bottom.
- The shortcuts list uses the keyboard map's category colors throughout, with the in-note find section in the left column and an aligned online help link in both views.
- Selected language and theme rows keep the active accent on hover.
- The theme picker's divider updates when switching themes.
- The theme menu's Fonts row has compact spacing and a faint fading divider; 98SE keeps flat accent swatches, a beveled link strip, and About panel edges matching the sidebar.
- The uninstaller has its own taskbar button, labeled "Uninstall KillerNotes", with the app icon.
- Install and uninstall windows now show the film grain and the app icon in the title bar.
- Main window and dialog title bar icons now use sharp size-matched images.
- The portable footer button reads PORTABLE, like KillerPDF and KillerScan, and its tooltip offers the install.

## [1.3.2] - 2026-09-30

1.3.2 polishes copy and paste, markdown conversion, the markdown and HTML preview, and undo.

### Added

- A mode button on the format bar shows whether the preview is in Source, Rendered or Split view, and cycles it like F4.
- The divider between the note and the preview in Split view can be dragged to change their widths.
- A chevron on the linked-from strip folds it into the corner of the note with a short slide, leaving its count to reopen it.
- Home, End, Page Up, Page Down and the arrow keys scroll the rendered preview. Ctrl+Home / End now appears in the F1 shortcut list.

### Fixed

- Copied text now keeps its links, lists and emphasis when pasted into browsers, mail clients and Office.
- Pasting web or chat text with links now keeps its paragraphs instead of joining them into one.
- Converting a note to markdown no longer puts a backslash before every underscore, asterisk and bracket.
- Holding Ctrl+Z no longer undoes several organizational actions at once.
- Markdown notes always offer the preview and F4, even when their text has no headings, links or bold.
- F4 now works after clicking into the preview.
- Copy on a note image now places the image on the clipboard.
- The preview now fills its pane to the edges, with rounded corners, film grain and a slim scrollbar that match the editor.
- The outline pane now runs to the edges of the note with film grain and a rounded bottom corner like the rest of the editor.
- SketchPad no longer opens with a horizontal scrollbar. The blank sheet fills the window it opens in.
- On Greed, Blood and Cyanotic, menus and the format bar now sit a clear step darker than the window instead of blending into it.
- The boxes inside About now use the same color as the note pane, so About reads like the app: dark frame, lighter content.
- The database name in the title bar is white in the 98SE theme.

## [1.3.1] - 2026-09-27

1.3.1 adds backups and recovery, version history, trash, reusable note workflows, and deep KillerMCP integration.

### Added

- Scheduled backups: Manage databases gains a Backups dialog to pick a folder, an interval and how many copies to keep. Copies are the database as it is, password and all, and one can be restored as a new database. Alt+B takes a copy right away.
- Version history: earlier versions of a note are kept as you work, one per sitting plus one before any conversion or replace-all, up to 50. Alt+H or the right-click menu shows them with a preview and puts one back.
- Deleted notes now go to a Trash section at the bottom of the sidebar, where they open read-only and can be restored or deleted permanently. Anything left there for 30 days is purged. Alt+Delete opens the trash (#20).
- Note templates: mark a group as the templates group from its right-click menu, and every note in it appears under "New note from template" and on Alt+T. {date}, {time}, {datetime} and {weekday} in a template are filled in on the way.
- Daily notes: Alt+D opens the note titled with today's date, creating it in a daily notes group of your choosing and from a template named Daily when you have one.
- Headings and an outline: Alt+1, 2 and 3 make a line a heading, Alt+0 puts it back, and the H button on the format bar steps through them. Alt+O opens an outline of the note's headings beside it; click one to jump there. Headings now export to markdown as headings.
- KillerMCP can search, inspect, create, edit, organize, color, import, and export notes through the open app.
- Italian, Russian, Kazakh, and Vietnamese localizations bring the complete app interface and killernotes.net to 16 languages.
- Checkbox lines: Alt+C or the format bar puts a box at the start of the line, a click ticks it, and Enter carries on to the next one. They export as markdown task lists and import back.
- Notes can be pinned to the top of their group or of the loose notes, from the right-click menu or Alt+P.
- F3 and Shift+F3 now continue through matching notes instead of wrapping inside one note (#18).
- The title bar now shows which notes database is open.

### Changed

- Technical page diagrams now use portrait layouts so their labels stay readable in the two-column page.
- On first launch, the interface follows the Windows display language when it is supported.
- An open Markdown or HTML preview now refreshes as its source changes without losing its scroll position.
- The shortcut list now focuses on app-specific commands instead of repeating standard Windows editing keys.
- Standalone install and uninstall dialogs use Black/Purple; installer errors use themed dialogs. Installed Apps identifies the publisher as Steve the Killer.

### Fixed

- Screen readers now identify the note list, editor, title, window controls, icon buttons, sorting controls, and custom dialog controls instead of announcing unlabeled glyphs or model class names (#22).
- Chocolatey package now installs the app instead of leaving the download in the Chocolatey tools folder.
- Maximizing or restoring the window now keeps the same part of a long note in view (#21).
- The font-size slider now stays responsive while formatting large selections (#19).
- Dropping a note directly onto a group now always moves it into that group (#17).
- Import, export, sharing and database export now use the family file picker, with complete filename tooltips.
- On the Sepulchre and Mourning themes the theme picker's radio ring, dot and label no longer vanish into the row's hover highlight; they turn white while hovered.

## [1.3.0] - 2026-08-26

1.3.0 is the release where notes start pointing at each other - wikilinks, backlinks and a graph - alongside markdown notes with a whole-database markdown export, search and replace, and two more languages.

### Added

- Hungarian and Polish localization for the complete app interface and killernotes.net, the eleventh and twelfth languages. Every one of the twelve now carries all 682 interface keys, so search and replace, the network-lock warnings, markdown notes, the markdown export, wikilinks and the link graph read in your own language rather than falling back to English.
- A network data folder now warns once, and a lock file beside the database guards concurrent use: a database in use on another computer opens read-only instead of competing for SQLite's single writer, with the owning machine named. A clean close clears the lock.
- Text labels inside sketches now feed the search index, so a label like "IDF-2, port 14" makes its note findable.
- Search and replace (#14): Ctrl+H adds a replace row to the find bar with match-case, whole-word and regex options; Replace All in a note is a single undo step. The sidebar gains replace-across-all-notes behind a confirmation naming each note and its match count, committed in one transaction and undone with one Ctrl+Z.
- Notes can now be markdown instead of rich text. A markdown note stores its source text, edits as plain text with markdown syntax highlighting, and converts to and from rich text from the note menu; converting to markdown lists what will not survive before it runs. Images, tables, sketches and embedded recordings are refused in a markdown note rather than being dropped at the next save.
- Export all notes as markdown writes the whole database to a folder of .md files, groups as subfolders and tags in YAML front matter. Rich-text notes convert on the way out and nothing in the database changes.
- Grab cursors sized to match the standard Windows pointers: an open hand over anything that can be picked up and a closed hand while it is being carried, on the format bar, the find bar, floated images, the SketchPad's select tool and the dialog title bars.
- A crash now leaves a log behind, appended to crash.log under %APPDATA%\KillerNotes.
- Notes can link to each other. Type [[ and pick a note from the list, Ctrl+Click to follow the link, and a link to a note that does not exist yet offers to create it. A strip tucked into the bottom right of the note lists everything pointing at it, alongside notes that name it without linking it - click one of those to make the link, Ctrl+Click to just go there. Alt+M hides the strip.
- A graph of every link in the notebook, on the sidebar rail. Nodes are colored by their group and sized by how much links to them; titles that are linked but not yet written show as outlines. Drag one node or a whole selection and the rest move out of the way while you hold them. Five arrangements: by connection, in a circle, in a grid, by group, and rings by distance from a chosen note. Pin all Notes (P) keeps every note where it is put; turn it off and the notes it links to move out of the way as you drag. Visualizer (V) leaves the graph drifting and slowly turning on its own, shuffling between six shapes as it goes; N skips ahead, and a Shape menu appears in the right-click menu while it runs to pick one directly. Right-click for the rest, including "show only what links here".
- The SketchPad opens a large image scaled to fit instead of at full size, and gains zoom (a magnifier in the top bar for 100% and fit, Ctrl+Wheel for anything between) and crop (C, drag a box to keep). The select tool's icon is a hand rather than a marquee.
- Back and forward through the notes you have visited, so following a chain of links is not a one-way trip. Alt+Left and Alt+Right, the mouse thumb buttons, or the first two rows of a note's right-click menu.
- F11 fills the whole screen, taskbar included. Esc leaves it as well.
- Renaming a note offers to update every [[link]] that named it, across the whole notebook, naming each note and its link count first. Rich text and markdown notes both, in one step that a single Ctrl+Z undoes.
- Notes can be locked in place in the graph, from the right-click menu or with K: nothing moves a locked note, not an arrangement and not its neighbors. The graph also reopens exactly where you left it, and an arrangement can be saved by name from the Arrange menu and applied again later.

### Changed

- The SQLCipher encryption native is now built from upstream source (SQLCipher 4.18.0, SQLite 3.53.4) and vendored in the repo, replacing the deprecated SQLitePCLRaw.lib.e_sqlcipher package.
- Internal cancellation resource keys now use the same American spelling as their displayed text.
- Line numbers moved off F11 to Alt+L. The keyboard shortcuts overlay gains an Alt layer to match.
- Markdown notes now store their source inside a XamlPackage rather than as raw bytes, so a database or a shared note carrying one can still be opened by releases older than 1.3.0. Notes written by earlier 1.3.0 builds are converted the first time the database is opened, so a database does not stay a hazard to older builds just because nobody edited the note.

### Fixed

- The linked-from strip now squares its corners on 98SE like every other surface, instead of keeping rounded ones. The twelve rounded themes are unchanged.
- A comment block at the top of a script is now colored. Language context was only carried forward from the first line that could be identified on its own, so a PowerShell file opening with a `<# .SYNOPSIS #>` header left that header, its `#region` and every standalone `#` line plain while comments further down came out right. Block comments now carry across lines, so the prose inside a help header reads as comment rather than having words like "for" colored as keywords.
- A note with markdown pasted into it is now highlighted as markdown throughout. Language was detected per paragraph, so prose lines came back plain and uncolored, a line like "- Local-only: no account, no telemetry" was indistinguishable from YAML and colored its "no" as a boolean, and links were colored in some paragraphs and not others.
- Ctrl+Shift+H now highlights in yellow with the text set to black, so it reads as a highlighter on every theme. It used to paint a dark olive and leave the text alone, which was the only way one background color could survive light text, and it never matched its own caption.
- The keyboard shortcuts overlay no longer leaves a tall empty area below the keyboard. The card stretches for the list, which needs the height, and sizes to the board in keyboard view.
- The shortcuts list now covers the graph window and the SketchPad, in their own sections. Their keys belong to those windows, so they are listed but not painted on the drawn keyboard.
- Graph: F now shows only what links to the selection. The key was named in the menu and on killernotes.net but nothing was listening for it.
- Graph node titles, the "Linked from" and "Mentioned in" labels, and the strip divider now follow theme changes. They were painted once at startup, so switching to 98SE and back left them the wrong color everywhere.
- Submenus now match the menu that opened them. They kept rounded corners and their own bevel on square themes, so on 98SE a submenu came up shaped differently from its parent.
- The graph window now follows the 98SE theme like the rest of the app: a window frame, a white work surface with a sunken edge, a title bar on the caption band, minimize and maximize icons matching the main window, and a gray corner behind the resize grip. The twelve rounded themes are unchanged.
- The visualizer no longer jolts several times before settling into its spin. The fit that sizes the graph for turning and the simulation's own target link length now agree, and the forces ease in over the first half second.
- Converting a note to markdown could take the app down. A run containing nothing but spaces crashed the converter, which is an ordinary shape in a rich-text note - a gap between two formatted words is enough.
- Text now renders with ClearType instead of grayscale antialiasing, matching KillerScan and KillerShell. It shows most on small Consolas type, which is why the footer's version and copyright looked heavier and softer than the same line in the other apps.
- The content pane no longer casts a shadow down onto the footer. The 20px band it hung into a 24px footer row made the footer read as almost twice its height and darker than the rest of the family; KillerScan and KillerPDF cast nothing there, and KillerNotes now matches them. Card shadows on the Dictation, Whisper, graph and SketchPad windows are unchanged.
- Syntax highlighting no longer colors partway into words, covers far more of a line, and survives closing and reopening a note. The per-note toggle is stored with the note's metadata now, so it also travels with shared .knote and .kndb files.
- Context menus now open at the pointer instead of an inch away from it when the app zoom is not 100%.
- Menu icons and check marks stay readable on a highlighted row instead of disappearing into the selection color.
- The resize cursor stays put for the whole drag when resizing an image, instead of reverting the moment the pointer leaves the corner.
- A note whose stored content will not load no longer takes the app down at startup. It is left unopened with the reason in the status bar, and saving is blocked so the content on disk is not overwritten.
- The Killculator's Print Equation keeps the whole running calculation when you continue from a result with an operator, instead of restarting the tape at that result.
- Dragging a note while sorted by time or alphabet now really does keep what is on screen (#4). The drop was landing against the stored order rather than the visible one, reshuffling the sidebar. The sort button still leaves a saved arrangement untouched.
- Theme names in the picker and find-in-note's match counts, tooltips and shortcut labels are translated in all twelve languages instead of falling back to English.
- A failed unlock no longer leaves the database reporting itself as open; a wrong password now cleanly returns to the prompt.
- Cut no longer sometimes leaves the text in place: the selection is only deleted after the clipboard write has succeeded, and the write retries while another app briefly holds the clipboard (#16, thanks MrPapaya-JRR).
- Install and uninstall are correct for both scopes. Machine-wide uninstall elevates and actually removes the Program Files copy, Common Start Menu shortcut and HKLM registration instead of reporting success after permission failures; all-users installs register .kndb and .knote in HKLM for every account with Default Apps entries; each uninstall removes only its own scope; a dual per-user and all-users installation is detected and offers to remove the copy that is not running; and self-update keeps the Add/Remove Programs version current.
- Keyboard Shortcuts is now bounded by the app window and scrolls internally. Its generated list rows receive wheel input through the overlay's own scroll host, and the two list columns flex with the available width instead of forcing the card beyond a narrow window.
- Every dialog and card in the app now uses the family's close X - only the glyph reddens on hover - instead of the main window's filled caption button, which had drifted into the About card, the unlock and Manage tags dialogs, New group, Databases, the file picker, SketchPad, Dictation and the Fonts card, and was why those sat a pixel low. About and Keyboard Shortcuts also pick up KillerScan's card padding.
- Themes are now complete, app-owned resources with no private template overlay or external build dependency.
- KillerNotes no longer closes while an image is being dragged inside a note; autosave was serializing the note mid-drag.
- Various theme and UI tweaks: the About card takes its colors from the app frame and the context-menu surface rather than an About-only override, Ectoplasm selects with its signature yellow instead of a muddy fill, the Databases dialog's selected row is legible on bright-accent themes, the Dictation panels carry the same film grain as every other pane, and a floated image keeps its drag cursor after the note is reopened.

## [1.2.1] - 2026-08-10

1.2.1 adds find within the open note, on Ctrl+F, and fixes the themes around it: legible text on filled accent buttons, dark card borders and a real drop shadow on the Black theme, and context menus that cast a shadow again.

### Added

- Find in the open note, on Ctrl+F. A small card fades in over the note with the match count, next and previous, and wrap at either end. Drag it by the grip on its left to put it wherever it suits you and it opens there next time, staying inside the note whatever the window is doing; F3 and Shift+F3 step while it is open, Enter and Shift+Enter do the same from the box itself, and Esc closes it. Selected text seeds the box, so Ctrl+F on a word searches for it straight away. Matches are drawn over the text rather than into it, so nothing about finding touches the note, the undo stack or autosave. The sidebar box is unchanged and still searches across every note; F3 still goes there when the find bar is closed.

### Fixed

- Context menus cast a drop shadow again. The shadow layer was still in place but its blur and depth had drifted to about a quarter of the size every other flyout in the app uses, so on a light background there was nothing to see and the menu sat flat on the page.
- The Black theme draws its card borders dark instead of ringing every card and dialog in a mid-gray box. Black is built so that things read by their background rather than by bright edges, and a mid-gray hairline on a near-black surface was the one edge in the app fighting that.
- Selected text is highlighted in the accent color you actually chose. Every theme carries a default accent, and the selection color was being copied from it before your choice was applied on top - so on Black the selection stayed the theme's terminal green whether you had picked orange, purple, red or blue, and the same in every other theme. It looked random; it was each theme's own default, frozen a moment too early. The Windows 98 theme keeps its period navy selection, which it states outright rather than inheriting.
- Various UI and theme consistency tweaks, including legible accent buttons and matching selection treatments across the theme families.
- Line numbers use a monospace font, so the gutter no longer shifts sideways as you scroll between narrow and wide numbers.

## [1.2.0] - 2026-08-08

1.2.0 adds dictation with offline speech recognition, code-aware notes with syntax highlighting, freely placed images and recordings, and seven new themes, alongside big-note performance fixes (#16), a markdown detection fix, interface refinements, and an installer fix.

### Added

- Dictation (Ctrl+M, or the microphone on the sidebar rail): record, transcribe, then print the text at the caret or embed the recording as a playable inline chip. Everything runs locally; nothing is uploaded.
- Offline speech recognition via whisper.cpp, with three downloadable model sizes. Right-click the rail microphone to change models; without one, transcription falls back to the Windows engine.
- Recording editing: right-click an embedded recording > Edit to slice the waveform and copy, delete, or paste segments, with undo. Saving replaces the original in place.
- Recording sharing: save an embedded recording as a file (FLAC, WAV, or MP3) or copy it as a file to paste elsewhere.
- Recordings are stored as FLAC, roughly half the size, losslessly. Existing WAV recordings keep working.
- Images and recordings can be placed anywhere in a note: drag one out of the text and the paragraph wraps around it. Dropping onto a table cell places it in that cell.
- Optional per-note syntax highlighting (note right-click menu). Language is detected per paragraph, so one note can mix prose with PowerShell, HTML, XAML, XML, Vue, JSON, YAML, Markdown, SQL, C#, Python, JavaScript, TypeScript, CSS, and Bash.
- Seven new themes: 98SE, Ectoplasm, Decay, Mourning, Sepulchre, Delirium and Malaise.
- The file picker shows image thumbnails, and inserting a picture opens with a preview pane.

### Changed

- Line numbers count logical lines: a wrapped paragraph carries one number, and a table numbers as one line.
- The SketchPad and dictation pads are independent windows: the main window can be brought in front of them, and their rail icons light while open and close them when clicked again. The Killculator icon lights the same way.
- Warmer accents for Cyanotic, Greed, Blood and Decay: buttons, icons, selection washes, and highlights use each theme's tan accent instead of white.
- Interface brought in line with the KillerUI family standard: 24px icon rail, shared resize grabber, overflow fades, pane-anchored theme and locale flyouts, normalized menus, themed radio buttons, draggable table walls, and a font-size slider. Editor options (syntax highlighting, word wrap, spell check, preview) moved to the note right-click menu.
- Every window draws its title bar, caption close button, dialog card, and edit fields from one shared definition, themed for all thirteen themes. The separate folder picker dialog is gone; folders use the same picker as files.
- Spell check declines notes over 50,000 characters instead of hanging the app.
- The app-size readout clears after five seconds, matching KillerScan and KillerPDF.
- Internal: the codebase follows the family `Shell/` / `Features/` / `Services/` / `Models/` / `Controls/` layout, oversized files were split, and the F1 shortcut list and keyboard map generate from one shared table. No behavior changes.

### Fixed

- Large notes no longer freeze the app when line numbers are on; the gutter only measures the lines actually on screen (#16, thanks MrPapaya-JRR).
- Position memory now restores correctly on large notes instead of stopping about a quarter of the way in (#16, thanks MrPapaya-JRR).
- Pasting a very large script into a highlighted note no longer crashes or stalls the app; highlighting paints the visible area first and keeps up with scrolling, as do the line numbers.
- Code lines without language tells of their own (a bare `}`, `base.OnStartup(e);`) now color with the block above them; PowerShell detection covers far more cmdlets, C# detection recognizes method signatures, and Markdown highlights whole bold/italic/strikethrough spans and list markers.
- Switching themes no longer bakes the previous theme's text color into a highlighted note (white-on-white on 98SE), and the waveform recolors on a live theme change, in two shades of the accent.
- The color picker's OK now applies the picked color everywhere it is used (tags, groups, note titles, text, pen color).
- The main window no longer drops behind other applications after closing the SketchPad's color picker.
- The SketchPad can no longer print a drawing into the wrong note; a pad session belongs to the note it was opened from.
- Resizing an image can no longer trap it small: the no-upscale cap reads the bitmap's pixel size, not its DPI-scaled size.
- Switching notes no longer carries a ghost selection into the newly opened note.
- The editor's right-click menu matches what was right-clicked, and linking an image reports it cannot be linked instead of crashing.
- Text and images dropped onto a table no longer disappear; they anchor just above it.
- Plain-text notes with dividers are no longer mistaken for markdown, and the markdown toggle is one checkable item on the note menu (#14, thanks MrPapaya-JRR).
- An image that fails to load reports the problem instead of showing an internal key name.
- A machine-wide install no longer shows the PORTABLE badge or offers a second per-user install. KillerPDF, KillerScan, KillerShell and Killendar already had this fix.

## [1.1.6] - 2026-07-24

### Fixed

- A new note's title now appears in the sidebar right away instead of staying "Untitled" until the app is restarted (#13, thanks Dantex). The sidebar row's title, snippet, and date are notifying properties now, so the in-place update on save repaints the row immediately. Previously the 2s autosave's in-place update also matched the freshly rebuilt list, so the reconcile saw no change and never regenerated the row, and the non-notifying title binding held the stale "Untitled" until a full reload.

## [1.1.5] - 2026-07-24

### Added

- SketchPad, a built-in drawing pad for notes (F7, Ctrl+Shift+D, or the pencil on the sidebar rail). It opens as a modeless window that stays up beside the note while you switch back and forth, with a pen, straight line, arrow, rectangle, ellipse, polygon, paint bucket, text labels, and an eraser, plus a color palette with a custom-color picker, stroke width, fill, and fill opacity, and full undo/redo. Every tool has a single-key shortcut (V select, P pen, L line, A arrow, R rectangle, O ellipse, G polygon, B bucket, T text, E eraser, I add image), and the eraser draws a ring the size of the area it will clear so you can see its reach. Print to note (Ctrl+Enter) flattens the drawing to an image stamped inline at the caret without closing the pad, and Copy to clipboard puts that same image on the clipboard for any other app. A printed sketch stays editable: double-click it to reopen the exact drawing, and Print replaces it where it sits. The canvas is the window, so dragging the corner grip grows the drawing area 1:1, and a reopened sketch returns at the size it was made. The whole pad tracks the app theme live, including a theme change made while it is open.
- Getting a picture into a note is easier: a picture button on the format bar opens a file picker and inserts the image at the caret, next to the paste and drag-and-drop that already worked. And double-clicking any image in a note - not just a printed sketch - now opens it in the SketchPad to draw on, with Print stamping the marked-up version back over the original in place.
- Czech (cs-CZ) is now a full interface language, bringing the count to ten and matching KillerPDF's set. Pick it from the language menu in the title bar; the whole UI - menus, dialogs, tooltips, status messages, and the shortcuts overlay - is translated, with English as the automatic fallback for any key a locale leaves out.
- Right-click any of the sidebar sort buttons for a menu that names each sort next to its glyph - by creation time, alphabetical, and custom order - so you can pick one without decoding the icon strip. The active sort is accent-colored and shows its direction arrow, and a Reverse order item flips the current direction (hidden for custom order, which has none). Picking a sort mode does exactly what clicking its button does, including reversing direction when it is already active.
- The Killculator can print the whole equation, not just the total. The single Print button is now two: Sum (Ctrl+Enter) drops the readout as before, and Equation (Ctrl+Shift+Enter) drops the running equation - "12 + 5 = 17 × 3 = 51" - which spells out each step's intermediate result so the pad's strictly left-to-right math (no operator precedence) reads without ambiguity. Suggested on #8.

### Changed

- Right-click menus now carry an icon in the left gutter beside each action - cut/copy/paste, share, export, tags, group, colors, rename, delete, and the rest - the same treatment as the KillerPDF context menus. The toggle rows (tag and group assignments) keep their existing check-and-swatch layout.

### Fixed

- Right-clicking the sidebar search box popped the stock Windows cut/copy/paste menu, bright and unthemed against the dark UI. A text box's built-in editing menu ignores the app's implicit menu styles, so it always renders unthemed; the search box now carries its own themed cut/copy/paste menu with icons, matching the note title box.
- With word wrap off, the editor's horizontal scrollbar ran backwards - scrolled fully to the left, the thumb sat on the right. The themed scrollbar template shares one Track between both orientations with `IsDirectionReversed` set for the vertical bar (value 0 = top), and the horizontal bar inherited it, so offset 0 put the thumb at the far end. The horizontal bar now turns that off.
- The little square where the horizontal and vertical scrollbars meet showed as a bright white block on the dark theme. It was the stock WPF ScrollViewer corner, which fills with the system control color; scoped to the editor, that corner is now transparent so the note pane shows through instead.
- The editor's scrollbars sat inset from the note pane, floating in from the edge. The editor's 8px inset moved from its outer margin to inner padding, so the bars now hug the rounded pane's edge - the same "scrollbar flush inside the pane" treatment the website uses - while the text keeps its breathing room.

## [1.1.4] - 2026-07-22

### Added

- Click the note title to jump back to the top of the note (thanks Dantex). The click still edits the title exactly as before; only the view moves.
- Collapsed groups now lay their line flat: the colored spine that runs down an open group's notes turns into a short horizontal dash when the group is closed - open runs down, closed lies flat, so a tree of collapsed subgroups reads like a dashed outline. Expanded subgroup spines also got a trim: the line now starts just above its own group's name instead of stretching up toward the parent's.

### Fixed

- The sidebar could keep showing a note's old title and snippet after an edit if you switched notes or apps within a couple of seconds of typing. The note itself was saved correctly; only the list row went stale. Latent since the 1.1.0 sidebar rework - the scroll-preserving list keeps its existing row objects, and the quick-save path was updating a different copy of the row than the one on screen.
- Undoing a note delete now restores the reading position too. The row snapshot Ctrl+Z restores carried everything except the remembered caret and scroll, so an undone note reopened at the top instead of where you left off.

## [1.1.3] - 2026-07-22

### Added

- Hyperlinks. Notes can finally hold real links: Ctrl+Click opens them in the browser, Ctrl+K (or the right-click menu) links the selected text or edits the link under the caret - clearing the address removes it. Links pasted from CherryTree, browsers, and Word keep working instead of arriving as dead text, typing a URL followed by a space links it automatically, and the HTML export writes real anchors. Links are colored by the theme accent and only http, https, and mailto ever open - a shared note can't hand your shell anything else.
- Tilt-wheel horizontal scrolling (#9). WPF never delivers the horizontal wheel on its own, so the window now catches WM_MOUSEHWHEEL directly and scrolls whatever is under the mouse - with word wrap off, wide tables and images pan without touching the scrollbar. Shift+wheel does the same for mice without a tilt wheel; Ctrl+wheel stays zoom.

### Fixed

- The sidebar toolbar squeezes gracefully instead of jumping straight to two rows. The New note button now steps its label down as space runs out - "+ New note", "+ New", then a bare "+" (translated at every step) - and the sort buttons only drop underneath when even the "+" cannot share the row, snapping back the moment there is room. In 1.1.2 the sorts ducked below immediately while the top row sat half empty.
- The sidebar no longer jumps back to an old width when switching languages (or changing the app zoom) after a splitter resize. Splitter drags were never recorded, so the next internal width refresh re-asserted the stale remembered value.

## [1.1.2] - 2026-07-22

### Added

- Custom fonts. A Fonts dialog (theme flyout, "Fonts...") swaps three slots independently: Headers (group titles and the Killculator title), Sidebar (note titles in the list), and Note text (the editor default). Pick from any installed font or drop a .ttf/.otf file straight onto the card - it is copied into your data folder so it survives moves. A readability guard keeps symbol fonts like Wingdings out, changes apply live, and one click resets all three slots to the killer defaults.
- Note text now defaults to Bahnschrift, the DIN engineering face that ships with Windows 10/11 - more character next to the typewriter headers, with Segoe UI as the automatic fallback. The sidebar keeps Segoe UI for maximum legibility at its small row sizes; both are just defaults for the Fonts dialog and swap like anything else.

### Fixed

- The icon rail no longer clips its buttons at larger app sizes. The rail column now widens with the app zoom so its icons scale up with everything else - bigger zoom, bigger click targets - instead of overflowing a fixed-width strip and getting cut off. The strip is also trimmed to hug its icons, so high zoom grows the buttons instead of blank space next to them.
- The sidebar toolbar no longer clips at high app zoom. The sidebar keeps its on-screen width while the UI scales, which squeezes its usable width - the sort buttons now drop to a second row under the New note button when one row stops fitting, and snap back when there is room again.
- "Subgroups on top" in the group right-click menu now shows a check mark when it is on. The themed menu template never rendered a check glyph for checkable items, so the toggle gave no visual feedback.
- The F1 keyboard map now covers every shortcut that works in the editor, including the built-ins that were never listed: Ctrl+Home/End (top / end of note), Ctrl+Left/Right (word jump), Ctrl+Backspace/Delete (delete word), Ctrl+L/E/R/J (paragraph alignment), Ctrl+]/[ (text size), and the Menu key. The shortcut list view gained the same entries, translated into all nine languages.
- Editing-category keys on the keyboard map (Ctrl+X/C/V/Z/Y/A and the new built-ins) now light up in their own color. The map referenced a KnCatEdit brush that no theme defined, so those keys drew without a category color.
- Demo mode no longer duplicates its notes when two demo windows run at once. A second instance could not delete the locked scratch database, then seeded a full extra copy into it on every launch; a stale database is now reused as-is, and the fresh-roll cleanup also removes SQLite's -wal/-shm sidecars.

## [1.1.1] - 2026-07-22

### Added

- Notes remember where you left off: switching back to a note restores the cursor position and scroll instead of starting at the top, so a long running note (a log, a journal) reopens right at the spot you were working. The position survives restarts - it is stored per note in the database.

### Changed

- Subgroups now sit at the top of their parent group, above the group's own notes, so nested structure stays visible without scrolling past the notes. A "Subgroups on top" toggle on the group right-click menu restores the old notes-first order, and the group's colored line stays continuous in either arrangement.
- The collapsed group's short colored pill now centers itself on the header text instead of stretching the row, so it lines up with the larger group title font at every density.

### Fixed

- Creating a subgroup no longer snaps the sidebar back to the top - the list holds its scroll position, since the new child appears right where you right-clicked. The same fix covers renaming, coloring, and deleting a group.
- The Killculator no longer swallows the keyboard for the whole app while open: focus decides who gets the keys. Opening the pad (or clicking anywhere on it) points the number and operator keys at the calculator; clicking into the note hands typing back to the editor with the pad still open. This also stops Backspace and digits from vanishing into the calculator while writing a note with the pad up.

## [1.1.0] - 2026-07-22

### Added

- Word wrap toggle (#9): a new button on the format bar, and Ctrl+Shift+W, turns word wrap on or off for the editor. With wrap on (the default) text flows to the pane as before. With wrap off, long lines and anything wider than the pane - a large pasted image, a wide table - stop wrapping and can be reached with the editor's new horizontal scrollbar. The choice is remembered across launches.
- App-wide size control for accessibility: scroll the mouse wheel over the KillerNotes logo in the title bar to scale the app content - sidebar, toolbar, and editor - up or down in fine steps, from 70% to 250% (or with Ctrl+Shift and the +/- keys, and Ctrl+Shift+0 to reset); the size is remembered across launches. It uses a layout scale so text stays sharp rather than blurring, and it is separate from the per-note Ctrl+wheel editor zoom, which still scales only the note body. The title bar and footer stay a fixed size, so the logo you scroll over never moves, and the sidebar holds its on-screen width while its text grows.
- Optional line-number column: a toggle in the icon rail (or F11) shows line numbers down the left edge of the editor, like a code editor, so you can count lines at a glance. The choice is remembered across launches.
- Subgroups: groups now nest to any depth. Right-click a group header and choose New subgroup (or Ctrl+Shift+G) to add a child inside it. The sidebar indents each level, and a parent's colored line runs down the left of its child subgroups so the nesting reads as one contained tree. Collapsing a group hides its whole subtree. Renaming a group carries its subgroups and their notes along, and deleting a group removes its subgroups too (the notes are kept and just leave the group). Notes can sit at any level, and the right-click Group submenu lists every group by its full path (Parent / Child).
- Keyboard shortcuts for group actions on the selected note's group: Ctrl+Shift+G adds a subgroup and Ctrl+Shift+K opens the group color picker. Both are listed in the F1 shortcut overlay and shown, right-aligned, on the group header's right-click menu.
- Drag groups to reorder or re-nest them: press and drag a group header to move it. Drop it on the top or bottom edge of another group to reorder it among that group's siblings, drop it on the middle of a group (or onto one of that group's notes) to nest it inside, and drop it in the empty space below the list to lift it back to the top level. A plain click still toggles collapse.
- Killculator: a themed calculator that slides up from the sidebar footer - press F9, or click the calculator icon in the icon rail. It sits in a row below the notes list so the list stays visible and scrollable above it. Basic four-function math with percent, sign flip, and backspace; while it is open the number and operator keys drive it, so you can type an equation. Its Print key (or Ctrl+Enter) drops the current result into the open note at the cursor, for jotting a total without copy and paste. Opening it while the sidebar is collapsed pops the sidebar out to show it and tucks it back when you close it.
- Sidebar row density: a control in the icon rail (or Ctrl+D) cycles the note list through three densities - full (title, snippet, date, tags), compact (title and tags), and minimal (title only) - so you can fit more notes on screen. The compact modes tighten the group headers too. Scroll the wheel over the icon to step through them, and the choice is remembered across launches.
- Keyboard shortcuts for everything: new group (Ctrl+G), cycle the sidebar sort (F10), title color (Ctrl+Shift+C), spell check (Ctrl+Shift+P), insert table (Ctrl+Shift+T), the theme flyout (Ctrl+T), sidebar density (Ctrl+D), and word wrap (Ctrl+Shift+W). Every function now has a key, and all of them are listed in the F1 overlay and on the visual keyboard map.
- Undo (Ctrl+Z) now reaches sidebar actions, not just editor text: moving a group, changing a group or note color, adding or removing a tag, filing a note into or out of a group, reordering a note, and deleting a note (one or a whole multi-selection). Ctrl+Z reverts the most recent action; a sidebar action like a group drag is undone even while the editor holds focus, and the moment you type in the editor Ctrl+Z goes back to undoing text. The delete-note confirmation now says it can be undone.

### Changed

- Convert to list now also handles a single sentence: highlight a run of words on one line and Convert to list (Ctrl+Shift+J) splits it on spaces, commas, and semicolons into PC1,PC2,PC3, instead of leaving the line as one item. Selections spanning multiple lines still split by line as before.
- Picking a group's color now previews live: right-click a group header, choose Group color, and the group's name and the connector line down its notes recolor as you drag in the color picker, so you see the result before committing. Cancel restores the previous color.
- The sidebar now slides open and closed when you collapse or expand it with the chevron, instead of snapping instantly.
- Group titles now use the KillerNotes typewriter wordmark font at a larger size, and sit closer to the notes beneath them.
- The right-click color option on a nested group now reads "Subgroup color..." rather than "Group color...", so it is clear which level you are coloring.
- Choosing a note's title color now previews live in the sidebar as you drag in the color picker, the same way group color already did, and a selected note keeps its title color instead of being forced to white.
- Each note in the sidebar shows its full title as a tooltip on hover, so a long title that is trimmed in the list is still readable.
- With word wrap on, an image can no longer be dragged wider than the editor pane, where it would be clipped with no way to scroll to it; turn word wrap off to size it up to full resolution and reach it with the horizontal scrollbar.

## [1.0.3] - 2026-07-20

### Added

- Convert to list: select lines (or a table column) in a note and Convert to list - right-click, or Ctrl+Shift+J - turns them into a comma-separated list like PC1,PC2,PC3 for pasting into scripts. Blank lines are dropped and each value is trimmed. A plain-text selection is rewritten in place; a table-cell selection is copied to the clipboard instead, since cells can't be replaced with a single value.
- Color a group's name in the sidebar: right-click a group header > Group color... (or Reset color), the same picker used for per-note title colors. The color is stored per database, travels inside shared .kndb files, and stays with the group when it is renamed.
- Grouped notes now carry the group's color as a connector line down the left edge of the sidebar, so a group reads as one set at a glance and a colored group stands out. The line runs from the group header down through its notes and caps cleanly at the top and bottom; a collapsed group shows a short colored pill that grows down through the notes when the group is expanded. The line itself is now the expand/collapse indicator in place of the old chevron.

### Changed

- Groups now sit at the top of the sidebar, pinned above the ungrouped notes, so they stay reachable instead of scrolling off the bottom as loose notes pile up (issue #8). Dragging a note to the very top files it into the first group.
- The note list now runs flush to the footer instead of stopping about 8px short. When the list is longer than the sidebar its bottom edge fades into the chrome to hint at more below; the fade clears once you scroll to the end, and the scrollbar itself never fades.
- The New note button now steps its label down as the sidebar narrows - "+ New note" to "+ New" to "+" - taking the widest wording that fits, and the sidebar no longer narrows past a clean "+" button (collapse it fully with the chevron instead).
- The keyboard shortcuts overlay (F1), both the list and the visual keyboard, now include the standard editing shortcuts that were always active but undocumented: Undo / Redo (Ctrl+Z / Ctrl+Y), Cut / Copy (Ctrl+X / Ctrl+C), and Select all (Ctrl+A). The keyboard map also marks the Ctrl+1-9 tag toggles.
- The About window description is a little longer, spelling out what KillerNotes is rather than a single line.

### Fixed

- Pasting from Excel (or any app that carries its own colors) dropped black text into the note, which vanished in the dark themes. Pasted content is now normalized to the live theme the moment it lands - neutral black/white/gray text follows the theme like typed text does, while deliberately colored text and highlights are left untouched (the same rule the app already applies when opening a note).
- Tables pasted from Excel arrived with bright gridline cell walls that clashed with the dark themes. Pasted tables now take the app's own table styling (theme card-border color, single-line grid, no cell spacing) so they match tables inserted from the format bar.
- Multi-line text pasted from Notepad (or any plain-text source) arrived with extra line spacing, because the text-to-document paste converter bakes a paragraph margin onto every pasted line that the editor's own typed lines do not carry. Pasted paragraphs now drop that baked margin so they match the editor's default spacing (horizontal rules keep theirs).
- The film grain was almost invisible in the Black theme: its grain opacity was half that of the other dark themes (0.12 vs 0.24) while sitting on the darkest background, so it never read. Black now uses the same grain strength as the Dark theme.
- Filled in the missing translations: 87 strings added over the recent releases (note groups, tags, per-note and per-group colors, spell check, convert-to-list, zoom, the data-folder setting, and the keyboard-shortcut labels) had been falling back to English in the non-English builds. They are now translated across all eight bundled languages - Spanish, French, German, Turkish, Chinese (Simplified and Traditional), Japanese, and Bengali.

## [1.0.2] - 2026-07-20

### Added

- Reorder notes by drag and drop (#4): a third sort button (grip icon) activates custom order, and dragging a note up or down the sidebar arranges it by hand - an accent line shows where it will land. Dragging while sorted by time or alphabet keeps what is on screen and switches to custom order automatically. New and imported notes append at the bottom, and dragging a note out of the app into Teams/Outlook/Explorer still shares it as a .knote exactly as before.
- Note groups (#4): named sections in the sidebar ("House", "University", ...). Right-click a note > Group files it into an existing group, a new one, or back out; dropping a note onto a group header (or between its notes) moves it there too. Headers collapse on click (state remembered per database), and right-clicking a header renames or deletes the group - deleting a group keeps its notes. Groups travel inside shared .kndb files; search results stay flat while a search is active.
- Choose where your databases live (#6): Manage databases gains a "Change data folder" button that repoints storage to any folder - a synced folder, a second drive, or the folder next to the exe for a portable setup. Picking a new folder offers to move the existing .db files along ("Move") or just switch ("Leave them"). The default stays %APPDATA%\KillerNotes.

### Fixed

- Tagging with several notes selected applied the tag to the first note only (#7). The right-click Tags submenu now acts on the whole selection: the check mark means "every selected note has this tag", and toggling a mixed state tags the notes still missing it (a second toggle untags them all).
- On international keyboard layouts AltGr combos were read as Ctrl shortcuts, so AltGr+O (ó on Polish) triggered Ctrl+O Open files instead of typing the character (#5). AltGr arrives as Ctrl+Alt on Windows; those combos now pass through to the editor untouched so AltGr characters and dead keys type normally.
- Further hardening of the password-change file swap (#3): straggler native SQLite handles are forced closed before the swap (a finalizer-held handle kept the old file mapped, which no amount of retrying could outwait), the retry also covers access-denied errors, and if the atomic replace still cannot win, a move-based swap takes over and restores the original database if it fails partway. Notes keep saving in every outcome.
- In the Light themes, accent-filled controls kept text of the same hue, so the "New note" button read as a solid block with no label and the selected row in Manage databases was unreadable. Outline buttons are now a true outline at rest (accent border and text, filling solid only on hover), and the selected database row uses white text like the note list.
- Right-click menus drew a hard rectangular box instead of a soft drop shadow, and correcting that exposed the shadow being clipped at the menu edge. Menu popups are now transparent with a correctly sized soft shadow that sits at the click point without being cut off.

## [1.0.1] - 2026-07-19

### Added

- Color-coded tags (Outlook-style): tag any note with one or more colored labels via right-click > Tags. Tags show as colored pills on the sidebar cards, and clicking a pill filters the list to that tag. Tag definitions (name + color) live per database, so they travel inside shared .kndb/.knote files; a new database starts with a basic six-color set. Manage tags (right-click > Tags > Manage tags...) adds, renames, recolors (via the full color picker), and deletes tags, with deletes and renames rippling through every note. Tag search is instant (the existing full-text index).
- Font size controls (#1): a size dropdown on the format bar shows the selection's size - hover it and scroll to change size (no clicking), or click it for the full list (10-48). Ctrl+Shift+> and Ctrl+Shift+< also grow/shrink the selection from the keyboard, and Ctrl+mouse-wheel zooms the whole editor view (50-300%, remembered across launches, Ctrl+0 resets).
- Full color picker (#1): "More..." in the text color flyout opens the family KillerPDF-style picker - saturation/value square, hue strip, RGB and hex fields, a desktop-wide eyedropper, and 9 customizable saved swatches - for both text color and highlight.
- Per-note title colors (#1): right-click a note > "Title color..." colors that note's title in the sidebar and the editor, "Reset title color" returns it to the theme. Colors travel inside shared .knote/.kndb files.
- Per-note spell check: the abc button on the format bar toggles spell checking for the open note (off by default, remembered per note, lights in the accent while on). Uses the Windows spell checking engine, so it follows your installed Windows languages.
- The notes database gains two columns for these (title_color, spellcheck), added automatically on first open; 1.0.0 databases and shared files keep working unchanged, and old .knote/.kndb files still import.

### Changed

- Sidebar toggle moved from F9 to F5, so the two pane toggles sit together (F5 sidebar, F6 format bar). Tooltips, the F1 overlay, and the keyboard map follow.
- The minimized format bar strip is slimmer so it never overlaps long note titles, restores with a single click (F6 and drag-to-move unchanged), and no longer steals clicks to the title bar or jumps to the left edge on a plain click.
- Right-clicking the markdown/HTML preview no longer pops the IE engine's native context menu - the one piece of the app that could not be themed - it is suppressed instead (Ctrl+A / Ctrl+C still work).
- The app no longer creates an empty "Untitled" note at startup when the database already has notes (#2). Launch reopens the note that was open last time (remembered per database, falling back to the most recently modified), and deleting the open note lands in the most recently edited remaining note instead of spawning a replacement. A fresh empty Untitled is only created when the database has no notes at all, so the undeletable phantom "Untitled" row is gone.

### Fixed

- Password protection could fail with "The process cannot access the file because it is being used by another process" and, worse, leave the app running without an open database, so the next autosave crashed and the session's edits were lost (#3). The rekeyed file swap now retries through transient locks (antivirus and indexer scans of the freshly written file), and if the swap still fails the original database is reopened with the old password and the error is reported in the status bar - notes keep saving.
- Only one KillerNotes instance now runs per desktop session. Two instances sharing the same notes.db was the deterministic way to hit the password-change failure above. A second launch hands its command line (a double-clicked .knote/.kndb) to the running window over a named pipe and exits, so share files still import as before; the running window is brought to the front. --demo launches are exempt, since they only ever touch the scratch demo database.

## [1.0.0] - 2026-07-18

### Added

- Rich text notes: inline image paste, drag-and-drop for text, image files, and raw bitmaps, real FlowDocument tables, and autosave (2s debounce, note switch, alt-tab, and close) plus Ctrl+S.
- SQLite storage at `%APPDATA%\KillerNotes\notes.db` (XamlPackage blobs plus a plain-text index) with FTS5 search-as-you-type.
- Optional whole-database password protection: SQLCipher AES-256, set/change/remove from the title-bar lock button. If a password is forgotten, the unlock screen offers "New database", archiving the locked file (kept on disk, unlockable later) and starting fresh - the encrypted data itself is unrecoverable by design.
- Sharing between techs: right-click a note > "Share note..." saves a .knote (a one-note KillerNotes database, optionally protected with a share password); Manage databases > "Export as .kndb..." shares a whole database (its encryption travels with it). Double-clicking either file opens KillerNotes: .knote imports into the current database (prompting for the share password), .kndb is added to the data folder and switched to. HKCU file associations register on launch - deliberately not .kdb, which belongs to KeePass.
- Drag a note out of the sidebar into Teams, Outlook, or Explorer and it lands as a .knote file (shell CF_HDROP drag-out via a temp export). Drag-outs are unencrypted by design; use Share note... for a password-protected copy.
- Open ordinary files as notes: Ctrl+O, or drop files onto the sidebar, an open note, or the empty editor space. Each file becomes its own note titled by its filename - .txt/.log/.md as text, .html/.htm carrying the source (the preview renders it), .rtf with formatting intact, images inline, and .knote/.kndb routing through the share import.
- Export a note as an ordinary file: F8 or right-click > "Export note as..." - plain text (.txt), rich text with images (.rtf), or a standalone theme-styled web page (.html, images embedded as base64).
- Floating format bar with the KillerPDF annotation-bar behavior: a grain-wrapped band beside the note title that pops out of the top of the pane when a note opens, drags side to side by its grip dots (edge-anchored or parked mid-pane, position remembered), and minimizes - chevron, F6, or double-click the grip - to a slim peek strip with a 120ms animation. Group separators, 14px glyphs, hotkeys in tooltips, and a faint rule between the note title and the content.
- Formatting tools: bold, italic, underline, strikethrough, monospace/code (Consolas), lists, text color + highlight swatch flyout (Word-style "A over an accent bar" button, with auto/none resets), and horizontal rule - all with hotkeys (Ctrl+B/I/U, Ctrl+Shift+S/M/H/R/L/N).
- Table size picker: press (or press-hold-drag) the table button for an Office-style hover grid up to 8x6, plus a custom cols x rows row (up to 50x200); a click-through guard keeps a quick click from inserting by accident.
- Markdown/HTML preview: notes that look like markdown or HTML get a preview toggle in the format bar, opening a theme-styled split pane (Markdig; HTML is sanitized before rendering).
- Sidebar note library: compact search box (magnifier icon, F3 placeholder), dedicated creation-time and alphabetical sort buttons (the active one shows in the accent with a direction arrow, click again to reverse; default creation time, oldest at the top), and collapse via chevron or F9 (state remembered).
- Sidebar icon rail (KillerPDF pattern): a permanent 30px rail on the sidebar's inner edge, right against the content pane in both states - collapse chevron on top, ? (shortcuts) + theme picker pinned at the bottom, glyphs with soft shadows that turn accent on hover.
- Manage databases dialog (title-bar button): browse every .db with size/date/[encrypted]/[active] flags, create, delete with confirm, inline rename (double-click or right-click menu), Copy file (a real file on the clipboard for pasting into Explorer, Teams, or an email), Show in Explorer, Export as .kndb, and switch the active database (silent re-unlock where the session password still fits).
- Hotkeys with an F1 shortcuts overlay: F2 rename, F3/Ctrl+F search, F4 preview, F6 format bar, F8 export, F9 sidebar, F12 About, Ctrl+N new note, Ctrl+O open files, Delete in the list, Esc closes overlays or clears search.
- The F1 overlay has LIST and KEYBOARD views (choice remembered) - the keyboard view is KillerPDF's visual board: a full keyboard diagram with category-colored keycaps per layer (BASE / CTRL / CTRL+SHIFT), hover lift with a marquee for cut-off captions, a detail line, live theme repaint, and holding the real Ctrl or Shift previews that layer.
- The app always opens into a note: launch, database switch, and deleting the open note all land in the newest empty Untitled note (or a fresh one). Clicking the empty editor space starts a new note and typing begins immediately; text or images dropped there start a note carrying them.
- Theme-adaptive note colors: a saved note bakes the text color it was written under, so a dark-mode note read in a light theme (or shared as a .knote to a light-mode coworker) was unreadable. On load, neutral black/white/gray colors are stripped so default text always follows the live theme - deliberately colored text and highlights are untouched, and code-built notes carry the editor font instead of the FlowDocument serif default.
- Demo mode for screenshots (KillerScan pattern): launch with --demo to fill a scratch demo-notes.db with fabricated MSP-flavored notes (checklists, config tables, monospace snippets, colored callouts) with staggered dates - the real database is never opened, and the scratch file re-rolls on every demo launch.
- KillerUI family shell: custom chrome with the KillerPDF red-fill close button and pressed feedback, 6 themes + accent palettes (default Black/Purple), film grain, elevated editor pane with the family drop shadow (carried by a bitmap-cached twin border behind the pane so typing never re-renders the shadow), themed dialogs with OutlineButton primaries and a reddening close X, themed editor context menus and accent-colored text selection, About overlay with update check, window placement persistence, 24px family footer, 25px title-bar icon.
- App icon (from brand/icon.png, used as-is) as the exe icon and in the About card header, plus dedicated .knote and .kndb file icons (placeholders derived from the app icon until custom art lands in brand/): embedded in the exe, extracted to AppData at startup, and wired to the file associations with a full size ladder (16-256 incl 20/40/96, BMP frames) for crisp Explorer rendering. brand/ artwork folder is gitignored.
- Resizable images: click an image in a note for corner handles and drag to scale it, aspect locked, clamped between 40px and the image's natural size. Display-only - the full-resolution original always stays in the database, so shrinking never costs quality, and every note image renders with high-quality (Fant) scaling.
- Single signed exe (~4.3 MB): every dependency including the SQLCipher engine is embedded (Costura + a self-extracting native bootstrap), and releases are Authenticode-signed and timestamped.
- Family install system (KillerScan pattern): portable by default with a PORTABLE badge and one-click per-user install (Start Menu, optional desktop shortcut, Add/Remove Programs entry, no admin), /silent for unattended machine-wide deployment via RMM/winget/choco, and /uninstall that always keeps your notes.
