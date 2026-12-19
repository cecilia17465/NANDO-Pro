using System.Globalization;
using System.IO;

namespace NandoPro.Core;

/// <summary>
/// Loads an Intel HEX file into a flat binary image. Gaps between records are
/// filled with 0xFF and the lowest record address becomes offset 0, so the
/// resulting image can be written sequentially like a BIN file.
/// </summary>
public static class IntelHex
{
    private const int MaxImageBytes = int.MaxValue;

    public static byte[] Load(string path)
    {
        ulong linearBase = 0;
        ulong segmentBase = 0;
        var records = new List<(ulong Address, byte[] Data)>();
        ulong min = ulong.MaxValue;
        ulong max = 0;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(path))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] != ':')
            {
                throw new NandoException($"Invalid HEX record at line {lineNumber}");
            }

            if (line.Length % 2 != 1 || line.Length < 11)
            {
                throw new NandoException($"Invalid HEX record at line {lineNumber}");
            }

            var bytes = new byte[(line.Length - 1) / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(line.AsSpan(1 + i * 2, 2),
                        NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                {
                    throw new NandoException($"Invalid HEX record at line {lineNumber}");
                }
            }

            if (bytes.Length < 5)
            {
                throw new NandoException($"Invalid HEX record at line {lineNumber}");
            }

            var length = bytes[0];
            if (bytes.Length != length + 5)
            {
                throw new NandoException($"Invalid HEX record length at line {lineNumber}");
            }

            var sum = 0;
            foreach (var b in bytes)
            {
                sum += b;
            }

            if ((sum & 0xFF) != 0)
            {
                throw new NandoException($"HEX checksum mismatch at line {lineNumber}");
            }

            var address = ((ulong)bytes[1] << 8) | bytes[2];
            var type = bytes[3];
            var data = new byte[length];
            Array.Copy(bytes, 4, data, 0, length);

            switch (type)
            {
                case 0x00:
                    if (length == 0)
                    {
                        break;
                    }

                    var absolute = linearBase + segmentBase + address;
                    records.Add((absolute, data));
                    min = Math.Min(min, absolute);
                    max = Math.Max(max, absolute + (ulong)length - 1);
                    break;

                case 0x01:
                    return Build(records, min, max);

                case 0x02:
                    if (length != 2)
                    {
                        throw new NandoException($"Invalid HEX record at line {lineNumber}");
                    }

                    segmentBase = (((ulong)data[0] << 8) | data[1]) << 4;
                    linearBase = 0;
                    break;

                case 0x03:
                    if (length != 4)
                    {
                        throw new NandoException($"Invalid HEX record at line {lineNumber}");
                    }
                    break;

                case 0x04:
                    if (length != 2)
                    {
                        throw new NandoException($"Invalid HEX record at line {lineNumber}");
                    }

                    linearBase = (((ulong)data[0] << 8) | data[1]) << 16;
                    segmentBase = 0;
                    break;

                case 0x05:
                    if (length != 4)
                    {
                        throw new NandoException($"Invalid HEX record at line {lineNumber}");
                    }
                    break;

                default:
                    throw new NandoException($"Unsupported HEX record type 0x{type:x2} at line {lineNumber}");
            }
        }

        return Build(records, min, max);
    }

    private static byte[] Build(List<(ulong Address, byte[] Data)> records, ulong min, ulong max)
    {
        if (records.Count == 0)
        {
            throw new NandoException("HEX file contains no data");
        }

        var size = max - min + 1;
        if (size > MaxImageBytes)
        {
            throw new NandoException("HEX image is too large");
        }

        var image = new byte[size];
        Array.Fill(image, (byte)0xFF);
        foreach (var (address, data) in records)
        {
            var offset = (int)(address - min);
            Array.Copy(data, 0, image, offset, data.Length);
        }

        return image;
    }
}
