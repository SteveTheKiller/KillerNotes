namespace KillerNotes.Services
{
    /// <summary>How many pixels a picture file has, read from its first bytes and the same on every system.</summary>
    internal static class PictureSize
    {
        /// <summary>0 by 0 for a file that does not say, or says it in a way this does not know.</summary>
        internal static (int Width, int Height) Of(byte[] file)
        {
            try
            {
                var (width, height) = file switch
                {
                    [0x89, 0x50, 0x4E, 0x47, ..] => (Number(file, 16, 4, big: true), Number(file, 20, 4, big: true)),
                    [0x47, 0x49, 0x46, ..] => (Number(file, 6, 2, big: false), Number(file, 8, 2, big: false)),
                    // A height below zero says that the rows run from the top down.
                    [0x42, 0x4D, ..] when Number(file, 14, 4, big: false) >= 40 => (Number(file, 18, 4, big: false), Math.Abs((long)(int)Number(file, 22, 4, big: false))),
                    [0x42, 0x4D, ..] => (Number(file, 18, 2, big: false), Number(file, 20, 2, big: false)),
                    [0xFF, 0xD8, ..] => Jpeg(file),
                    [0x49, 0x49, 42, 0, ..] => Tiff(file, big: false),
                    [0x4D, 0x4D, 0, 42, ..] => Tiff(file, big: true),
                    _ => (0, 0),
                };
                return width is > 0 and <= int.MaxValue && height is > 0 and <= int.MaxValue ? ((int)width, (int)height) : (0, 0);
            }
            catch (IndexOutOfRangeException) { return (0, 0); }   // it ends too early
        }

        private static (long, long) Jpeg(byte[] file)
        {
            for (int at = 2; file[at] == 0xFF;)
            {
                int kind = file[at + 1];
                if (kind == 0xFF) { at++; continue; }   // a filler
                if (kind is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return (Number(file, at + 7, 2, big: true), Number(file, at + 5, 2, big: true));
                at += 2 + (int)Number(file, at + 2, 2, big: true);
            }
            return (0, 0);
        }

        private static (long, long) Tiff(byte[] file, bool big)
        {
            long list = Number(file, 4, 4, big), width = 0, height = 0;
            for (long i = 0, tags = Number(file, list, 2, big); i < tags; i++)
            {
                long at = list + 2 + i * 12, tag = Number(file, at, 2, big);
                if (tag > 257) break;   // they are sorted
                long value = Number(file, at + 8, Number(file, at + 2, 2, big) == 3 ? 2 : 4, big);
                if (tag == 256) width = value;
                if (tag == 257) height = value;
            }
            return (width, height);
        }

        private static long Number(byte[] file, long at, int bytes, bool big)
        {
            long value = 0;
            for (int i = 0; i < bytes; i++) value = value << 8 | file[at + (big ? i : bytes - 1 - i)];
            return value;
        }
    }
}
