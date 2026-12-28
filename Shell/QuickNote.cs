// ═══════════════════════════════════════════════════════════
//  QUICK NOTE  -  capture without opening the notepad
// ═══════════════════════════════════════════════════════════
//
// 1.6.0, KN-P04. One small window (Controls/QuickNoteWindow) for a thought, saved straight to the
// open notepad: a new note in Inbox or another group, or added to today's daily note. The note
// being edited in the main window is never switched or reloaded; adding to it when it happens to
// be today's note goes through the editor, so the two cannot overwrite each other.
//
// Ways in, all ending in ShowQuickNote:
//   - the tray icon's menu (Close to system tray, or "Keep an icon in the system tray"),
//   - the taskbar jump list and KillerNotes.exe --quick-note (a running copy gets it by pipe),
//   - a global shortcut, Win+Alt+N by default, limited to five Win+Alt choices or off.
//
// The Linux app shares this file. Its shortcuts are in Linux/QuickNote.Linux.cs, and adding to the
// open note belongs to its editor.
//
// A locked or read-only notepad keeps the draft in the window with the reason and, when locked,
// an Unlock button. Esc closes and keeps the draft for next time; it lives in memory only, never
// in settings, because the notepad it is headed for may be encrypted. A lock holds it for its own
// notepad, off the locked screen, and returns it once that notepad is open again.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
#if NET48
using System.Runtime.InteropServices;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Shell;
#endif
using KillerNotes.Controls;
using KillerNotes.Features.Security;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private QuickNoteWindow? _quickNote;
        private string _quickDraft = "";
        private readonly HeldDrafts _heldDrafts = new();
        private QuickNoteWindow? _quickNoteLockedAway;   // closing for a lock, its text already held
        private List<(string Label, string? Group)> _quickTargets = [];   // Group null = today's note

        private const string QuickTargetSetting = "QuickNoteTarget";
        private const string KeepTrayIconSetting = "KeepTrayIcon";

        internal static bool KeepTrayIcon => App.GetSetting(KeepTrayIconSetting) == "1";

        /// <summary>Opens the quick-note window, or brings it forward with its draft.</summary>
        internal void ShowQuickNote()
        {
            if (_quickNote != null)
            {
                RefreshQuickNoteState();
                if (_quickNote.WindowState == WindowState.Minimized) _quickNote.WindowState = WindowState.Normal;
                _quickNote.Activate();
                _quickNote.FocusText();
                return;
            }
            var window = new QuickNoteWindow { Text = _quickDraft };
            window.SaveRequested += SaveQuickNote;
            window.UnlockRequested += () => ShowWithKeyboard(() =>
            {
                _security.Unlock();
                RefreshQuickNoteState();
                _quickNote?.Activate();
            });
            window.Closed += (_, _) =>
            {
                if (_quickNoteLockedAway == window) { _quickNoteLockedAway = null; return; }
                if (_quickNote == window) _quickNote = null;
                _quickDraft = window.Text;   // Esc keeps it; a save cleared it first
            };
            _quickNote = window;
            RefreshQuickNoteState(useSavedTarget: true);
            KillerFamily.Windowing.DialogScale.Apply(window);
            window.Show();
            window.Activate();
            window.Topmost = true; window.Topmost = false;   // in front of whatever was focused
        }

        /// <summary>A lock puts the draft away for the notepad that locked. The window fades out, so it
        /// closes after this and must not store its text again.</summary>
        private void HoldQuickDraft()
        {
            _heldDrafts.Hold(ToolOwner, _quickNote?.Text ?? _quickDraft);   // LockNow.cs
            _quickDraft = "";
            _quickNoteLockedAway = _quickNote;
            _quickNote = null;
        }

        /// <summary>Its own notepad is open again: the held draft comes back, beside anything typed
        /// into the window while that notepad was away.</summary>
        private void RestoreQuickDraft()
        {
            string held = _heldDrafts.Take(NoteStore.DatabaseId, "path:" + System.IO.Path.GetFullPath(NoteStore.DbPath));
            if (held.Length == 0) return;
            _quickDraft = HeldDrafts.Join(held, _quickNote?.Text ?? _quickDraft);
            if (_quickNote != null) _quickNote.Text = _quickDraft;
        }

        /// <summary>Rebuilds the destination list and the locked or read-only banner.</summary>
        private void RefreshQuickNoteState(bool useSavedTarget = false)
        {
            if (_quickNote == null) return;
            int previousIndex = _quickNote.TargetIndex;
            string target = !useSavedTarget && previousIndex >= 0 && previousIndex < _quickTargets.Count
                ? (_quickTargets[previousIndex].Group is string previousGroup ? "group:" + previousGroup : "today")
                : App.GetSetting(QuickTargetSetting) ?? "";
            string inbox = Loc("Str_Grp_Inbox");
            _quickTargets = [(string.Format(Loc("Str_Quick_TargetGroup"), inbox), inbox)];
            if (NoteStore.IsOpen)
                foreach (var (path, _, _, _) in NoteStore.ListGroupTree())
                    if (!string.Equals(path, inbox, StringComparison.OrdinalIgnoreCase))
                        _quickTargets.Add((string.Format(Loc("Str_Quick_TargetGroup"), path.Replace(NoteStore.GroupSep, " / ")), path));
            _quickTargets.Add((string.Format(Loc("Str_Quick_TargetToday"), TodayTitle()), null));

            int selected = target == "today" ? _quickTargets.Count - 1
                : Math.Max(0, _quickTargets.FindIndex(t => t.Group != null && string.Equals("group:" + t.Group, target, StringComparison.OrdinalIgnoreCase)));
            _quickNote.SetTargets(_quickTargets.Select(t => t.Label).ToList(), selected);

            if (_security.IsLocked) _quickNote.SetBlocked(Loc("Str_Quick_Locked"), canUnlock: true);
            else if (!NoteStore.IsOpen) _quickNote.SetBlocked(Loc("Str_Quick_NotOpen"), canUnlock: false);
            else if (NoteStore.IsReadOnly) _quickNote.SetBlocked(string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner), canUnlock: false);
            else _quickNote.SetBlocked(null, canUnlock: false);
        }

        private void SaveQuickNote()
        {
            if (_quickNote is not { } window) return;
            RefreshQuickNoteState();
            if (_security.IsLocked || !NoteStore.IsOpen || NoteStore.IsReadOnly) return;   // the banner already says why
            string text = window.Text;
            if (string.IsNullOrWhiteSpace(text)) { window.SetBlocked(Loc("Str_Quick_Empty"), canUnlock: false); return; }
            if (QuickCapture.TooLarge(text)) { window.SetBlocked(Loc("Str_Quick_TooLarge"), canUnlock: false); return; }

            int index = window.TargetIndex;
            if (index < 0 || index >= _quickTargets.Count) index = 0;
            var (label, group) = _quickTargets[index];
            try
            {
                if (group != null)
                {
                    QuickCapture.CreateNote(group, text, Loc("Str_Untitled"));
                    App.SetSetting(QuickTargetSetting, "group:" + group);
                }
                else
                {
                    long id = EnsureTodayNote();   // DailyNote.cs - made if need be, never opened
                    if (id < 0) throw new InvalidOperationException(string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner));
                    if (id == _currentId) AppendToOpenNote(text);
                    else QuickCapture.Append(id, text);
                    App.SetSetting(QuickTargetSetting, "today");
                }
            }
            catch (Exception ex)
            {
                window.SetBlocked(string.Format(Loc("Str_Quick_Failed"), ex.Message), canUnlock: false);
                return;
            }

            _quickDraft = "";
            window.Text = "";
            window.Close();
            RefreshList(preserveScroll: true);
            FlashStatus(string.Format(Loc("Str_St_QuickSaved"), label));
            ShowTipOnce("quick");   // SaveState.cs
        }

#if NET48
        /// <summary>Adds the text to the note open in the editor, through the editor, then saves.</summary>
        private void AppendToOpenNote(string text)
        {
            if (!CanEditCurrentNote()) throw new InvalidOperationException(StatusText.Text);
            if (_loadFailed) throw new InvalidOperationException(_loadError);
            var lines = text.Replace("\r\n", "\n").Trim('\n').Split('\n');
            var inserted = new List<Block>();
            if (CurrentIsMarkdown) inserted.Add(new Paragraph());   // the blank line between
            foreach (string line in lines) inserted.Add(new Paragraph(new Run(line)));
            bool wasDirty = _dirty;
            bool saved = false;
            bool changed = false;
            var selectionStart = Editor.Selection.Start;
            var selectionEnd = Editor.Selection.End;
            Editor.BeginChange();
            try
            {
                foreach (var block in inserted)
                {
                    Editor.Document.Blocks.Add(block);
                    changed = true;
                }
                MarkDirty();
                if (!SaveCurrentNote(refreshList: false)) throw new InvalidOperationException(StatusText.Text);
                saved = true;
            }
            finally
            {
                if (!saved)
                {
                    foreach (var block in inserted)
                        if (Editor.Document.Blocks.Contains(block)) Editor.Document.Blocks.Remove(block);
                }
                Editor.EndChange();
                if (!saved && changed)
                {
                    // Remove the canceled change unit so Undo still reaches the user's last edit.
                    // Its redo is also empty, so it cannot bring back a failed capture.
                    if (Editor.IsUndoEnabled && Editor.UndoLimit != 0 && Editor.CanUndo) Editor.Undo();
                    Editor.Selection.Select(selectionStart, selectionEnd);
                    _dirty = wasDirty;
                    _saveTimer.Stop();
                }
            }
        }

        // ---- Start-up, jump list, tray and the global shortcut ----

        private HwndSource? _hotkeySource;
        private const int HotkeyId = 0x4B4E;   // "KN"
        private const int ShowHotkeyId = HotkeyId + 2;   // HotkeyId + 1 is the probe
        private const int WM_HOTKEY = 0x0312;

        private void ReleaseHotkeys()
        {
            if (_hotkeySource == null) return;
            UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            UnregisterHotKey(_hotkeySource.Handle, ShowHotkeyId);
            _hotkeySource.Dispose();
        }
#endif

        private void InitQuickNote()
        {
            ApplyJumpList();
            Closed += (_, _) =>
            {
                ReleaseHotkeys();
                _quickNote?.Close();
            };
            string saved = QuickNoteHotkey.Effective(App.GetSetting(QuickNoteHotkey.Setting));
            string? taken = RegisterQuickHotkey(saved);
            string savedShow = ShowWindowHotkey.Effective(App.GetSetting(ShowWindowHotkey.Setting));
            string? showTaken = RegisterShowHotkey(savedShow);
            // Taken since last time (another app started first): the choice stays, the card says so.
            InitQuickNoteOptions(taken == null ? null : string.Format(taken, saved),
                showTaken == null ? null : string.Format(showTaken, savedShow));
            _tray.RefreshIcon();
        }

#if NET48
        /// <summary>The taskbar's right-click Quick note task. Rebuilt on a language switch.</summary>
        private void ApplyJumpList()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (exe.Length == 0 || DemoMode) return;
                var list = new JumpList { ShowFrequentCategory = false, ShowRecentCategory = false };
                list.JumpItems.Add(new JumpTask
                {
                    Title = Loc("Str_Quick_Title"),
                    Description = Loc("Str_Quick_JumpHint"),
                    ApplicationPath = exe,
                    Arguments = "--quick-note",
                    IconResourcePath = exe,
                });
                JumpList.SetJumpList(Application.Current, list);
                list.Apply();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { /* the taskbar is optional */ }
        }

        /// <summary>Registers the chosen Win+Alt shortcut. Returns the "already taken" message
        /// when another app holds it, null otherwise (including off).</summary>
        private string? RegisterQuickHotkey(string? choice)
        {
            if (_hotkeySource != null) UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            if (!QuickNoteHotkey.TryParse(choice, out uint modifiers, out uint key)) return null;
            return RegisterHotKey(HotkeySource().Handle, HotkeyId, modifiers, key) ? null : Loc("Str_About_HotkeyTaken");
        }

        /// <summary>The same for the shortcut that brings the main window forward.</summary>
        private string? RegisterShowHotkey(string? choice)
        {
            if (_hotkeySource != null) UnregisterHotKey(_hotkeySource.Handle, ShowHotkeyId);
            if (!ShowWindowHotkey.TryParse(choice, out uint modifiers, out uint key)) return null;
            return RegisterHotKey(HotkeySource().Handle, ShowHotkeyId, modifiers, key) ? null : Loc("Str_About_HotkeyTaken");
        }

        /// <summary>Its own hidden window, so the shortcut works while the main one is in the tray.</summary>
        private HwndSource HotkeySource()
        {
            if (_hotkeySource == null)
            {
                _hotkeySource = new HwndSource(new HwndSourceParameters("KillerNotesQuickNote") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
                _hotkeySource.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId) { ShowQuickNote(); handled = true; }
                    else if (msg == WM_HOTKEY && wParam.ToInt32() == ShowHotkeyId) { ShowFromTray(); handled = true; }
                    return IntPtr.Zero;
                });
            }
            return _hotkeySource;
        }

        /// <summary>True when another app holds the shortcut right now: registers it under a spare
        /// id and lets it go again. Our own current shortcut is never "in use".</summary>
        private bool HotkeyHeldElsewhere(string choice)
        {
            if (choice == QuickNoteHotkey.Effective(App.GetSetting(QuickNoteHotkey.Setting))
                || choice == ShowWindowHotkey.Effective(App.GetSetting(ShowWindowHotkey.Setting))) return false;
            if (!QuickNoteHotkey.TryParse(choice, out uint modifiers, out uint key)
                && !ShowWindowHotkey.TryParse(choice, out modifiers, out key)) return false;
            const int ProbeId = HotkeyId + 1;
            if (!RegisterHotKey(HotkeySource().Handle, ProbeId, modifiers, key)) return true;
            UnregisterHotKey(HotkeySource().Handle, ProbeId);
            return false;
        }
#endif

        // ---- App Settings options (AppSettings.cs) ----

        private bool _initializingQuickOptions;

        private void InitQuickNoteOptions(string? hotkeyNote = null, string? showNote = null)
        {
            _initializingQuickOptions = true;
            AboutKeepTrayIcon.IsChecked = KeepTrayIcon;
            AboutShowTips.IsChecked = App.GetSetting(ShowTipsSetting) != "0";   // SaveState.cs
            AboutDetectMarkdown.IsChecked = DetectMarkdownGlobally;              // Preview.cs (#14)
            string current = QuickNoteHotkey.Effective(App.GetSetting(QuickNoteHotkey.Setting));
            AboutQuickHotkeyCombo.Items.Clear();
            AboutQuickHotkeyCombo.Items.Add(new ComboBoxItem { Content = Loc("Str_About_HotkeyOff"), Tag = "" });
            foreach (string choice in QuickNoteHotkey.Choices)
                AboutQuickHotkeyCombo.Items.Add(new ComboBoxItem { Content = choice, Tag = choice });
            AboutQuickHotkeyCombo.SelectedIndex = Math.Max(0, Array.IndexOf(QuickNoteHotkey.Choices, current) + 1);
            if (hotkeyNote != null) SetHotkeyNote(hotkeyNote);
            string currentShow = ShowWindowHotkey.Effective(App.GetSetting(ShowWindowHotkey.Setting));
            AboutShowHotkeyCombo.Items.Clear();
            AboutShowHotkeyCombo.Items.Add(new ComboBoxItem { Content = Loc("Str_About_HotkeyOff"), Tag = "" });
            foreach (string choice in ShowWindowHotkey.Choices)
                AboutShowHotkeyCombo.Items.Add(new ComboBoxItem { Content = choice, Tag = choice });
            AboutShowHotkeyCombo.SelectedIndex = Math.Max(0, Array.IndexOf(ShowWindowHotkey.Choices, currentShow) + 1);
            if (showNote != null) SetShowHotkeyNote(showNote);
#if !NET48
            ShowDesktopKeys();
#endif
            _initializingQuickOptions = false;
        }

        /// <summary>Grays out the shortcuts another app holds each time a list opens, since
        /// other apps come and go while KillerNotes runs.</summary>
        private void AboutQuickHotkey_DropDownOpened(object sender, EventArgs e)
        {
            if (sender is not ComboBox combo) return;
#if !NET48
            if (OnWayland) return;   // the desktop never says what other apps hold
#endif
            foreach (var item in combo.Items.OfType<ComboBoxItem>())
            {
                if (item.Tag is not string choice || choice.Length == 0) continue;
                bool held = HotkeyHeldElsewhere(choice);
                item.IsEnabled = !held;
                item.Content = held ? string.Format(Loc("Str_About_HotkeyInUse"), choice) : choice;
            }
        }

        private void SetHotkeyNote(string? note)
        {
            AboutQuickHotkeyNote.Text = note ?? "";
            AboutQuickHotkeyNote.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void AboutKeepTrayIcon_Click(object sender, RoutedEventArgs e)
        {
            App.SetSetting(KeepTrayIconSetting, AboutKeepTrayIcon.IsChecked == true ? "1" : "0");
            _tray.RefreshIcon();
        }

        private void AboutQuickHotkey_Changed(object? sender, SelectionChangedEventArgs e)
        {
            if (_initializingQuickOptions || AboutQuickHotkeyCombo.SelectedItem is not ComboBoxItem { Tag: string choice }) return;
            string? taken = RegisterQuickHotkey(choice);
            if (taken != null)
            {
                // Taken between opening the list and picking: say so and go back to off.
                RegisterQuickHotkey(null);
                App.SetSetting(QuickNoteHotkey.Setting, "");
                _initializingQuickOptions = true;
                AboutQuickHotkeyCombo.SelectedIndex = 0;
                _initializingQuickOptions = false;
                SetHotkeyNote(string.Format(taken, choice));
                return;
            }
            App.SetSetting(QuickNoteHotkey.Setting, choice);
            SetHotkeyNote(null);
        }

        private void SetShowHotkeyNote(string? note)
        {
            AboutShowHotkeyNote.Text = note ?? "";
            AboutShowHotkeyNote.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void AboutShowHotkey_Changed(object? sender, SelectionChangedEventArgs e)
        {
            if (_initializingQuickOptions || AboutShowHotkeyCombo.SelectedItem is not ComboBoxItem { Tag: string choice }) return;
            string? taken = RegisterShowHotkey(choice);
            if (taken != null)
            {
                RegisterShowHotkey(null);
                App.SetSetting(ShowWindowHotkey.Setting, "");
                _initializingQuickOptions = true;
                AboutShowHotkeyCombo.SelectedIndex = 0;
                _initializingQuickOptions = false;
                SetShowHotkeyNote(string.Format(taken, choice));
                return;
            }
            App.SetSetting(ShowWindowHotkey.Setting, choice);
            SetShowHotkeyNote(null);
        }

#if NET48
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
#endif
    }
}
