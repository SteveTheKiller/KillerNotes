// The file dialog's own side of Linux: the places beside the pins, named grid parts and edge dragging.
using KillerNotes.Services;
namespace KillerNotes.Controls;

public partial class FileDialog
{
    /// <summary>The folders bookmarked in the desktop's own file manager (GTK keeps them in a plain file, and others read it too).</summary>
    private static List<(string Label, string Path)> ExplorerQuickAccessPlaces()
    {
        var places = new List<(string, string)>();
        try
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "gtk-3.0", "bookmarks");
            if (!File.Exists(file)) return places;
            foreach (string line in File.ReadLines(file))
            {
                string[] parts = line.Split(' ', 2);
                if (Uri.TryCreate(parts[0], UriKind.Absolute, out var uri) && uri.IsFile && Directory.Exists(uri.LocalPath))
                    places.Add((parts.Length > 1 ? parts[1].Trim() : "", uri.LocalPath.Length > 1 ? uri.LocalPath.TrimEnd('/') : uri.LocalPath));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return places;
    }

    /// <summary>The system's own disk and whatever is mounted for people, as Windows lists its drives.</summary>
    private static List<(string? Label, string Path)> MountedPlaces()
    {
        try { return MountedPlaces(File.ReadLines("/proc/self/mounts"), VolumeLabels()); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return [(null, "/")];
    }

    /// <summary>
    /// The disks among the kernel's mounts, each with its volume name when it has one. The kernel lists its private
    /// mounts too (/proc, /sys, snaps), so only the root and what is under /media, /mnt and /run/media are kept.
    /// </summary>
    internal static List<(string? Label, string Path)> MountedPlaces(IEnumerable<string> mounts, IReadOnlyDictionary<string, string> labels)
    {
        var places = new List<(string?, string)>();
        string? rootLabel = null;
        foreach (string line in mounts)
        {
            string[] parts = line.Split(' ');
            if (parts.Length < 2) continue;
            // The kernel writes a space in a path as \040.
            string at = System.Text.RegularExpressions.Regex.Replace(parts[1], @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
            labels.TryGetValue(parts[0], out string? label);
            if (at == "/") rootLabel = label;
            else if (at.StartsWith("/media/") || at.StartsWith("/mnt/") || at == "/mnt" || at.StartsWith("/run/media/")) places.Add((label, at));
        }
        places.Insert(0, (rootLabel, "/"));
        return places;
    }

    /// <summary>The roots of the folder tree: the same disks as the places list, named the same way.</summary>
    internal static List<FolderNode> MountedRoots() =>
        [.. MountedPlaces().Select(p => FolderNode.Disk(p.Path, p.Label ?? (p.Path == "/" ? "/" : Path.GetFileName(p.Path))))];

    /// <summary>Volume names by device, from udev's links in /dev/disk/by-label.</summary>
    private static Dictionary<string, string> VolumeLabels()
    {
        var labels = new Dictionary<string, string>();
        try
        {
            foreach (var link in new DirectoryInfo("/dev/disk/by-label").EnumerateFileSystemInfos())
                if (link.ResolveLinkTarget(true) is { } device) labels[device.FullName] = LabelName(link.Name);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return labels;
    }

    /// <summary>A volume name as udev writes it in a link's name, with bytes it can't use as \xNN.</summary>
    internal static string LabelName(string link) =>
        System.Text.RegularExpressions.Regex.Replace(link, @"\\x([0-9a-fA-F]{2})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

    // Avalonia gives no field to a named row or column.
    private RowDefinition PlacesRow => ((Avalonia.Controls.Grid)PlacesList.Parent!).RowDefinitions[2];
    private ColumnDefinition ImagePreviewGapColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[3];
    private ColumnDefinition ImagePreviewColumn => ((Avalonia.Controls.Grid)ImagePreviewHost.Parent!).ColumnDefinitions[4];
}
