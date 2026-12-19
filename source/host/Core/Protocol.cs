using System.Buffers.Binary;

namespace NandoPro.Core;

/// <summary>Command and status codes of the programmer protocol (cmd.h).</summary>
public static class Cmd
{
    public const byte NandReadId = 0x00;
    public const byte Erase = 0x01;
    public const byte Read = 0x02;
    public const byte WriteStart = 0x03;
    public const byte WriteData = 0x04;
    public const byte WriteEnd = 0x05;
    public const byte Conf = 0x06;
    public const byte ReadBadBlocks = 0x07;
    public const byte VersionGet = 0x08;
    public const byte ActiveImageGet = 0x09;
    public const byte FwUpdateStart = 0x0a;
    public const byte FwUpdateData = 0x0b;
    public const byte FwUpdateEnd = 0x0c;

    public const byte RespData = 0x00;
    public const byte RespStatus = 0x01;

    public const byte StatusOk = 0x00;
    public const byte StatusError = 0x01;
    public const byte StatusBadBlock = 0x02;
    public const byte StatusWriteAck = 0x03;
    public const byte StatusBbSkip = 0x04;
    public const byte StatusProgress = 0x05;

    /// <summary>Flags byte shared by erase/read/write-start commands.</summary>
    public static byte Flags(bool skipBadBlocks, bool includeSpare, bool enableHwEcc)
    {
        byte flags = 0;
        if (skipBadBlocks) flags |= 1 << 0;
        if (includeSpare) flags |= 1 << 1;
        if (enableHwEcc) flags |= 1 << 2;
        return flags;
    }
}

public readonly struct FwVersion
{
    public FwVersion(byte major, byte minor, ushort build)
    {
        Major = major;
        Minor = minor;
        Build = build;
    }

    public byte Major { get; }
    public byte Minor { get; }
    public ushort Build { get; }

    public override string ToString() => $"{Major}.{Minor}.{Build}";
}

/// <summary>A response packet read from the device.</summary>
public sealed class Packet
{
    public Packet(byte code, byte info, byte[] body)
    {
        Code = code;
        Info = info;
        Body = body;
    }

    public byte Code { get; }
    public byte Info { get; }
    public byte[] Body { get; }

    public bool IsStatus => Code == Cmd.RespStatus;
    public bool IsData => Code == Cmd.RespData;
}

/// <summary>Builders for the packed (little endian) command structures from cmd.h.</summary>
public static class Packets
{
    public static byte[] Simple(byte command) => new[] { command };

    public static byte[] BlockCommand(byte command, ulong address, ulong length, byte flags)
    {
        var buffer = new byte[18];
        buffer[0] = command;
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(1, 8), address);
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(9, 8), length);
        buffer[17] = flags;
        return buffer;
    }

    public static byte[] Erase(ulong address, ulong length, bool skipBadBlocks, bool includeSpare, bool enableHwEcc) =>
        BlockCommand(Cmd.Erase, address, length, Cmd.Flags(skipBadBlocks, includeSpare, enableHwEcc));

    public static byte[] Read(ulong address, ulong length, bool skipBadBlocks, bool includeSpare, bool enableHwEcc) =>
        BlockCommand(Cmd.Read, address, length, Cmd.Flags(skipBadBlocks, includeSpare, enableHwEcc));

    public static byte[] WriteStart(ulong address, ulong length, bool skipBadBlocks, bool includeSpare, bool enableHwEcc) =>
        BlockCommand(Cmd.WriteStart, address, length, Cmd.Flags(skipBadBlocks, includeSpare, enableHwEcc));

    public static byte[] FirmwareUpdateStart(ulong address, ulong length) =>
        BlockCommand(Cmd.FwUpdateStart, address, length, 0);

    public static byte[] WriteData(int length)
    {
        if (length is < 0 or > 0xFF) throw new ArgumentOutOfRangeException(nameof(length));
        return new[] { Cmd.WriteData, (byte)length };
    }

    public static byte[] FirmwareUpdateData(int length)
    {
        if (length is < 0 or > 0xFF) throw new ArgumentOutOfRangeException(nameof(length));
        return new[] { Cmd.FwUpdateData, (byte)length };
    }

    public static byte[] WriteEnd() => Simple(Cmd.WriteEnd);

    public static byte[] FirmwareUpdateEnd() => Simple(Cmd.FwUpdateEnd);

    /// <summary>ConfCmd (23 bytes) followed by the chip specific HAL configuration.</summary>
    public static byte[] Conf(byte hal, uint pageSize, uint blockSize, ulong totalSize, uint spareSize,
        byte badBlockMarkOffset, byte[] halConf)
    {
        var buffer = new byte[23 + halConf.Length];
        buffer[0] = Cmd.Conf;
        buffer[1] = hal;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(2, 4), pageSize);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(6, 4), blockSize);
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(10, 8), totalSize);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(18, 4), spareSize);
        buffer[22] = badBlockMarkOffset;
        halConf.CopyTo(buffer, 23);
        return buffer;
    }
}
