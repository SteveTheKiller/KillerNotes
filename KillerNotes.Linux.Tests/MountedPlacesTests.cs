using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The file window lists the disks people use, as Windows lists its drives: the system's own disk and what is
    /// mounted under /media, /mnt and /run/media, each by its volume name when it has one. The kernel's own mounts stay out.</summary>
    public sealed class MountedPlacesTests
    {
        private static readonly string[] Mounts =
        [
            "/dev/nvme0n1p2 / ext4 rw,relatime 0 0",
            "proc /proc proc rw 0 0",
            "sysfs /sys sysfs rw 0 0",
            "tmpfs /run tmpfs rw 0 0",
            "/dev/loop3 /snap/core/17 squashfs ro 0 0",
            "/dev/sdb1 /media/me/STICK vfat rw 0 0",
            "/dev/sdc1 /run/media/me/My\\040Photos exfat rw 0 0",
            "/dev/sdd1 /mnt/backup ext4 rw 0 0",
        ];

        private static readonly Dictionary<string, string> Labels = new()
        {
            ["/dev/nvme0n1p2"] = "Ubuntu",
            ["/dev/sdb1"] = "TRAVEL",
            ["/dev/sdc1"] = "My Photos",
        };

        private static List<(string? Label, string Path)> Places(IEnumerable<string> mounts, Func<string, string>? resolve = null) =>
            FileDialog.MountedPlaces(mounts, Labels, resolve ?? (device => device), "Local Disk");

        [Fact]
        public void OnlyTheDisksPeopleUseAreListed() =>
            Assert.Equal(["/", "/media/me/STICK", "/run/media/me/My Photos", "/mnt/backup"], Places(Mounts).Select(p => p.Path));

        [Fact]
        public void EachDiskGoesByItsVolumeName() =>
            Assert.Equal(["Ubuntu", "TRAVEL", "My Photos", null], Places(Mounts).Select(p => p.Label));

        [Fact]
        public void ASystemDiskWithNoNameIsTheLocalDiskAsOnWindows() =>
            Assert.Equal("Local Disk (\u200E/\u200E)", Places(["/dev/sda2 / ext4 rw 0 0"])[0].Label);

        [Fact]
        public void AnEncryptedSystemDiskGoesByTheNameOfTheDeviceItIs()
        {
            // An encrypted or LVM system disk is mounted from /dev/mapper; udev's label link points at the dm device.
            var labels = new Dictionary<string, string> { ["/dev/dm-0"] = "Fedora" };
            var places = FileDialog.MountedPlaces(["/dev/mapper/luks-1234 / btrfs rw 0 0"], labels,
                device => device == "/dev/mapper/luks-1234" ? "/dev/dm-0" : device, "Local Disk");
            Assert.Equal("Fedora", places[0].Label);
        }

        [Fact]
        public void AVolumeNameWithASpaceIsReadAsUdevWritesIt() =>
            Assert.Equal("My Photos", FileDialog.LabelName("My\\x20Photos"));

        [Fact]
        public void TheFolderTreeStartsAtTheSameDisks()
        {
            // The machine running the test has /proc and /sys mounted; the tree must not show them.
            var roots = FileDialog.MountedRoots("Local Disk");
            Assert.Contains(roots, r => r.Path == "/");
            Assert.DoesNotContain(roots, r => r.Path.StartsWith("/proc") || r.Path.StartsWith("/sys") || r.Path.StartsWith("/dev"));
        }
    }
}
