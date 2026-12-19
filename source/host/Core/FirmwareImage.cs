namespace NandoPro.Core;

/// <summary>
/// One of the two firmware images of the programmer. The update file is a full
/// flash dump (256 KiB) that contains both images; the update writes the image
/// which is currently not active.
/// </summary>
public sealed record FirmwareImage(string Name, ulong Address, ulong Offset, ulong Size)
{
    /// <summary>Page size used while writing the firmware (0x800).</summary>
    public const uint FlashPageSize = 0x800;

    /// <summary>Total size of a firmware update file (0x40000).</summary>
    public const ulong UpdateFileSize = 0x40000;

    public static readonly FirmwareImage Image1 = new("Image 1", 0x08004000, 0x00004000, 0x1e000);
    public static readonly FirmwareImage Image2 = new("Image 2", 0x08022000, 0x00022000, 0x1e000);

    public static readonly FirmwareImage[] Images = { Image1, Image2 };
}
