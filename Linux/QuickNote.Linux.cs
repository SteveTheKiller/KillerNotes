using KillerNotes.Services;

namespace KillerNotes.Shell;

/// <summary>The Linux half of Shell/QuickNote.cs: the two global shortcuts, grabbed directly on X11 and bound through
/// the desktop's portal on Wayland (GlobalHotkeys.cs).</summary>
public partial class MainWindow
{
    private const string QuickId = "quick-", ShowId = "show-";
    private static readonly bool OnWayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
    private string _quickKeys = "", _showKeys = "";
    private X11Hotkeys? _quickGrab, _showGrab;
    private PortalHotkeys? _portal;
    private int _portalRound;

    /// <summary>Called at the start and on a language switch. The dock icon's list is in the desktop file, in every language
    /// already, so only the tray's menu changes here.</summary>
    private void ApplyJumpList() => _tray.Relabel();

    private string? RegisterQuickHotkey(string? choice) => Register(choice, ref _quickKeys, ref _quickGrab, QuickId);
    private string? RegisterShowHotkey(string? choice) => Register(choice, ref _showKeys, ref _showGrab, ShowId);

    /// <summary>Returns the "already taken" message when another app holds the keys. Only X11 can say that at once;
    /// the portal asks the person, and its answer comes later (BindPortal).</summary>
    private string? Register(string? choice, ref string keys, ref X11Hotkeys? grab, string id)
    {
        grab?.Dispose();
        grab = null;
        bool on = Parse(choice, id, out var key);
        keys = on ? choice! : "";
        if (OnWayland)
        {
            // Start-up registers both, and the portal takes them in one question.
            int round = ++_portalRound;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (round == _portalRound) _ = BindPortal(round); });
            return null;
        }
        if (!on) return null;
        grab = new X11Hotkeys([key!], PressedElsewhere);
        if (grab.Taken.Count == 0) return null;
        grab.Dispose();
        grab = null;
        return Loc("Str_About_HotkeyTaken");
    }

    private bool Parse(string? choice, string id, out GlobalHotkey? key)
    {
        key = null;
        if (!QuickNoteHotkey.TryParse(choice, out uint modifiers, out uint letter) && !ShowWindowHotkey.TryParse(choice, out modifiers, out letter)) return false;
        key = new(id + (char)letter, id == QuickId ? Loc("Str_Quick_Title") : string.Format(Loc("Str_Tray_Open"), AppInfo.DisplayName), modifiers, letter);
        return true;
    }

    private async Task BindPortal(int round)
    {
        _portal?.Dispose();
        _portal = null;
        var wanted = new List<GlobalHotkey>();
        if (Parse(_quickKeys, QuickId, out var quick)) wanted.Add(quick!);
        if (Parse(_showKeys, ShowId, out var show)) wanted.Add(show!);
        if (wanted.Count == 0) return;
        var (answer, portal) = await Task.Run(() => PortalHotkeys.Bind(wanted, PressedElsewhere));
        // Another choice, or the window closing, can replace this one while the desktop asks.
        if (round != _portalRound) { portal?.Dispose(); return; }
        _portal = portal;
        _noPortal = answer == PortalHotkeys.Answer.Unavailable;
        if (answer == PortalHotkeys.Answer.Bound) _approved = [.. wanted.Select(k => k.Id)];
        else if (answer == PortalHotkeys.Answer.Declined)
        {
            // The no is for what the desktop had not been asked before; a key it already allows stays. It is
            // remembered, or the desktop would ask again at every start.
            bool keepQuick = quick != null && _approved.Contains(quick.Id), keepShow = show != null && _approved.Contains(show.Id);
            if (keepQuick && keepShow) keepQuick = keepShow = false;
            if (quick != null && !keepQuick) { _quickKeys = ""; App.SetSetting(QuickNoteHotkey.Setting, ""); }
            if (show != null && !keepShow) { _showKeys = ""; App.SetSetting(ShowWindowHotkey.Setting, ""); }
            if (keepQuick || keepShow) { await BindPortal(round); return; }
        }
        InitQuickNoteOptions();
    }

    private HashSet<string> _approved = [];
    private bool _noPortal;

    /// <summary>The settings lists show the keys the desktop really gave, which the person can change in its own
    /// settings. A desktop without the portal has no shortcuts, so there the lists read Off and offer nothing else.</summary>
    private void ShowDesktopKeys()
    {
        if (!OnWayland) return;
        foreach (var (list, keys, id) in new[] { (AboutQuickHotkeyCombo, _quickKeys, QuickId), (AboutShowHotkeyCombo, _showKeys, ShowId) })
        {
            if (_noPortal)
            {
                list.SelectedIndex = 0;
                foreach (var item in list.Items.OfType<ComboBoxItem>()) item.IsEnabled = item.Tag is "";
            }
            else if (Parse(keys, id, out var key) && _portal?.Keys.GetValueOrDefault(key!.Id) is { Length: > 0 } shown && list.SelectedItem is ComboBoxItem item)
                item.Content = shown;
        }
    }

    private void PressedElsewhere(string id) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (id.StartsWith(QuickId, StringComparison.Ordinal)) ShowQuickNote();
        else ShowFromTray();
    });

    /// <summary>True when another app holds the keys right now, found by grabbing them for a moment. The portal does not tell.</summary>
    private bool HotkeyHeldElsewhere(string choice)
    {
        if (OnWayland || choice == _quickKeys || choice == _showKeys || !Parse(choice, QuickId, out var key)) return false;
        using var probe = new X11Hotkeys([key!], _ => { });
        return probe.Taken.Count > 0;
    }

    /// <summary>Adds the text to the note open in the editor, through the editor, then saves. Text that cannot be
    /// saved is taken out again, and the quick note keeps it.</summary>
    private void AppendToOpenNote(string text)
    {
        if (!CanEditCurrentNote()) throw new InvalidOperationException(StatusText.Text);
        if (_loadFailed) throw new InvalidOperationException(_loadError);
        string[] lines = text.Replace("\r\n", "\n").Trim('\n').Split('\n');
        if (CurrentIsMarkdown) lines = ["", .. lines];   // the blank line between
        bool wasDirty = _dirty;
        if (!Editor.Engine.Append(lines)) throw new InvalidOperationException(ViewOnlyReason);
        MarkDirty();
        bool saved = false;
        try { saved = SaveCurrentNote(refreshList: false); }
        finally
        {
            if (!saved)
            {
                Editor.Engine.TakeBack();
                _dirty = wasDirty;
                if (!wasDirty) _saveTimer.Stop();
            }
        }
        if (!saved) throw new InvalidOperationException(StatusText.Text);
    }

    private void ReleaseHotkeys()
    {
        _portalRound++;
        _quickGrab?.Dispose();
        _showGrab?.Dispose();
        _portal?.Dispose();
        _quickGrab = _showGrab = null;
        _portal = null;
    }
}
