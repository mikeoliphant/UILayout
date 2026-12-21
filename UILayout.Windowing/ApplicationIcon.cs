using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.PortableExecutable;

namespace UILayout.Windowing;

/// <summary>
/// The application's icon, as Windows shows it: the one its project sets (ApplicationIcon), which the compiler also puts
/// in the entry assembly as a Win32 resource, on every platform. Read here for platforms whose windows don't take it from
/// the executable (X11, and macOS without an app bundle). Only the first icon's 32-bit bitmap images are read (the usual 16 to 128 pixel sizes): its PNG
/// ones (usually the 256 pixel size) would need a decoder.
/// </summary>
internal static class ApplicationIcon
{
    const uint RT_ICON = 3, RT_GROUP_ICON = 14;

    static List<(int Width, int Height, uint[] Argb)>? images;

    /// <summary>
    /// The icon's images, largest first, each row by row from the top in 0xAARRGGBB (straight alpha). Empty when the app
    /// has no icon (or isn't a managed app: a plugin in a DAW). Read once.
    /// </summary>
    public static List<(int Width, int Height, uint[] Argb)> Images
    {
        get
        {
            if (images == null)
            {
                images = new List<(int Width, int Height, uint[] Argb)>();

                try
                {
                    Read(images);
                }
                catch (Exception)
                {
                    // A damaged or unusual assembly: no icon (a window without one is the default)
                    images.Clear();
                }

                images.Sort((a, b) => (b.Width * b.Height).CompareTo(a.Width * a.Height));
            }

            return images;
        }
    }

    static void Read(List<(int Width, int Height, uint[] Argb)> result)
    {
        string? path = Assembly.GetEntryAssembly()?.Location;

        // Empty for an app published as a single file (no assembly file to read)
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new PEReader(stream);

        DirectoryEntry table = pe.PEHeaders.PEHeader?.ResourceTableDirectory ?? default;

        if (table.Size == 0)
            return;

        byte[] resources = pe.GetSectionData(table.RelativeVirtualAddress).GetContent(0, table.Size).ToArray();

        // The first icon group (the icon Windows shows for the app), and the icons it lists
        uint? groupTypes = Find(resources, 0, RT_GROUP_ICON);
        uint? iconTypes = Find(resources, 0, RT_ICON);

        if ((groupTypes == null) || (iconTypes == null))
            return;

        byte[] group = Data(pe, resources, First(resources, Directory(groupTypes.Value)));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4));

        for (int i = 0; i < count; i++)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(6 + (i * 14) + 12));
            uint? icon = Find(resources, Directory(iconTypes.Value), id);

            if (icon == null)
                continue;

            var image = Bitmap(Data(pe, resources, icon.Value));

            if (image != null)
                result.Add(image.Value);
        }
    }

    // A resource directory entry's target that is a directory: its offset in the resources
    static int Directory(uint target) => (int)(target & 0x7FFFFFFF);

    // The target of the directory's entry with the id, or null
    static uint? Find(byte[] resources, int directory, uint id)
    {
        int named = BinaryPrimitives.ReadUInt16LittleEndian(resources.AsSpan(directory + 12));
        int ids = BinaryPrimitives.ReadUInt16LittleEndian(resources.AsSpan(directory + 14));

        for (int i = 0; i < named + ids; i++)
        {
            int entry = directory + 16 + (i * 8);

            if (BinaryPrimitives.ReadUInt32LittleEndian(resources.AsSpan(entry)) == id)
                return BinaryPrimitives.ReadUInt32LittleEndian(resources.AsSpan(entry + 4));
        }

        return null;
    }

    // The target of the directory's first entry (a resource's first language, for example)
    static uint First(byte[] resources, int directory) =>
        BinaryPrimitives.ReadUInt32LittleEndian(resources.AsSpan(directory + 16 + 4));

    // A resource's data: its target leads through directories (name, language: the first of each) to a data entry
    static byte[] Data(PEReader pe, byte[] resources, uint target)
    {
        while ((target & 0x80000000) != 0)
            target = First(resources, Directory(target));

        int rva = BinaryPrimitives.ReadInt32LittleEndian(resources.AsSpan((int)target));
        int size = BinaryPrimitives.ReadInt32LittleEndian(resources.AsSpan((int)target + 4));

        return pe.GetSectionData(rva).GetContent(0, size).ToArray();
    }

    // An icon image stored as a 32-bit bitmap (a BITMAPINFOHEADER, then the pixels bottom row first in BGRA, then the
    // transparency mask), or null for other formats (PNG, fewer bits).
    static (int Width, int Height, uint[] Argb)? Bitmap(byte[] data)
    {
        if ((data.Length < 40) || (data[0] == 0x89)) // a PNG starts with 0x89 'P' 'N' 'G'
            return null;

        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0));
        int width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        int height = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)) / 2; // the pixels' height and the mask's
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(14));
        int compression = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16));

        int maskStride = ((width + 31) / 32) * 4;

        if ((bits != 32) || (compression != 0) || (width <= 0) || (height <= 0) ||
            (data.Length < headerSize + (width * height * 4) + (maskStride * height)))
            return null;

        uint[] argb = new uint[width * height];
        bool anyAlpha = false;

        for (int y = 0; y < height; y++)
        {
            int row = headerSize + ((height - 1 - y) * width * 4);

            for (int x = 0; x < width; x++)
            {
                // BGRA bytes, read little-endian: 0xAARRGGBB
                uint pixel = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(row + (x * 4)));

                argb[(y * width) + x] = pixel;
                anyAlpha |= (pixel >> 24) != 0;
            }
        }

        // An old-style icon (no alpha): its mask says which pixels show
        if (!anyAlpha)
        {
            int mask = headerSize + (width * height * 4);

            for (int y = 0; y < height; y++)
            {
                int row = mask + ((height - 1 - y) * maskStride);

                for (int x = 0; x < width; x++)
                {
                    bool transparent = (data[row + (x / 8)] & (0x80 >> (x % 8))) != 0;

                    if (!transparent)
                        argb[(y * width) + x] |= 0xFF000000;
                }
            }
        }

        return (width, height, argb);
    }
}
