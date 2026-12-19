using System.Buffers.Binary;

namespace NandoPro.Model;

/// <summary>Column order of the parallel chip database (chip_db / parallel_chip_db).</summary>
public enum ParallelParam
{
    Name = 0,
    PageSize,
    BlockSize,
    TotalSize,
    SpareSize,
    BadBlockMarkOffset,
    TCs,
    TCls,
    TAls,
    TClr,
    TAr,
    TWp,
    TRp,
    TDs,
    TCh,
    TClh,
    TAlh,
    TWc,
    TRc,
    TRea,
    RowCycles,
    ColCycles,
    Read1Cmd,
    Read2Cmd,
    ReadSpareCmd,
    ReadIdCmd,
    ResetCmd,
    Write1Cmd,
    Write2Cmd,
    Erase1Cmd,
    Erase2Cmd,
    StatusCmd,
    SetFeatureCmd,
    EnableHwEccAddr,
    EnableHwEccValue,
    DisableHwEccValue,
    Id1,
    Id2,
    Id3,
    Id4,
    Id5,
    Count
}

/// <summary>Column order of the SPI chip database (spi_chip_db).</summary>
public enum SpiParam
{
    Name = 0,
    PageSize,
    BlockSize,
    TotalSize,
    PageOffset,
    ReadCmd,
    ReadIdCmd,
    WriteCmd,
    WriteEnableCmd,
    EraseCmd,
    StatusCmd,
    BusyBit,
    BusyState,
    Freq,
    Id1,
    Id2,
    Id3,
    Id4,
    Id5,
    Count
}

/// <summary>Column order of the SPI NAND chip database.</summary>
public enum SpiNandParam
{
    Name = 0,
    PageSize,
    BlockSize,
    TotalSize,
    SpareSize,
    BadBlockMarkOffset,
    PageOffset,
    ReadCmd,
    ReadIdCmd,
    WriteCmd,
    WriteEnableCmd,
    EraseCmd,
    StatusCmd,
    BusyBit,
    BusyState,
    ConfigAddr,
    StatusAddr,
    ReadPageCmd,
    ProgramExecCmd,
    WriteStatusCmd,
    Freq,
    Id1,
    Id2,
    Id3,
    Id4,
    Id5,
    Count
}

/// <summary>Base class of the chip descriptions stored in the chip database.</summary>
public abstract class ChipInfo
{
    /// <summary>Value used by the database for parameters which are not defined ("-").</summary>
    public const uint Undefined = 0xFFFFFFFF;

    public string Name { get; set; } = string.Empty;
    public uint PageSize { get; set; }
    public uint BlockSize { get; set; }
    public ulong TotalSize { get; set; }
    public uint SpareSize { get; set; }
    public byte BadBlockMarkOffset { get; set; }

    /// <summary>0 = parallel (FSMC), 1 = SPI.</summary>
    public byte Hal { get; set; }

    public uint ExtendedPageSize => PageSize + SpareSize;

    public ulong ExtendedTotalSize =>
        PageSize == 0 ? TotalSize : TotalSize + (ulong)SpareSize * (TotalSize / PageSize);

    public ulong BlockCount => BlockSize == 0 ? 0 : TotalSize / BlockSize;

    /// <summary>Serialized HAL configuration appended to the configuration command.</summary>
    public abstract byte[] GetHalConf();

    public abstract uint GetParam(int index);

    public abstract bool SetParam(int index, uint value);

    public static bool IsDefined(uint value) => value != Undefined;
}

/// <summary>Parallel (FSMC) NAND flash description.</summary>
public sealed class ParallelChipInfo : ChipInfo
{
    /// <summary>Timings and commands: everything after the bad block mark offset.</summary>
    public const int ParamCount = (int)ParallelParam.Count - (int)ParallelParam.TCs;

    public uint[] Params { get; } = new uint[ParamCount];

    public ParallelChipInfo()
    {
        Hal = 0;
    }

    public uint T(int index) => Params[index];

    public override uint GetParam(int index)
    {
        var param = (ParallelParam)index;
        return param switch
        {
            ParallelParam.Name => 0,
            ParallelParam.PageSize => PageSize,
            ParallelParam.BlockSize => BlockSize,
            ParallelParam.TotalSize => (uint)TotalSize,
            ParallelParam.SpareSize => SpareSize,
            ParallelParam.BadBlockMarkOffset => BadBlockMarkOffset,
            >= ParallelParam.TCs and < ParallelParam.Count => Params[index - (int)ParallelParam.TCs],
            _ => 0
        };
    }

    public override bool SetParam(int index, uint value)
    {
        var param = (ParallelParam)index;
        switch (param)
        {
            case ParallelParam.PageSize:
                PageSize = value;
                return true;
            case ParallelParam.BlockSize:
                BlockSize = value;
                return true;
            case ParallelParam.TotalSize:
                TotalSize = value;
                return true;
            case ParallelParam.SpareSize:
                SpareSize = value;
                return true;
            case ParallelParam.BadBlockMarkOffset:
                BadBlockMarkOffset = (byte)value;
                return true;
        }

        if (param >= ParallelParam.TCs && param < ParallelParam.Count)
        {
            Params[index - (int)ParallelParam.TCs] = value;
            return true;
        }

        return param == ParallelParam.Name;
    }

    /// <summary>22 byte packed structure understood by the STM32 firmware.</summary>
    public override byte[] GetHalConf()
    {
        var timing = StmTimings.Compute(Params);
        var conf = new byte[22];
        conf[0] = timing.Setup;
        conf[1] = timing.Wait;
        conf[2] = timing.Hold;
        conf[3] = timing.HiZ;
        conf[4] = timing.Clr;
        conf[5] = timing.Ar;
        conf[6] = (byte)T((int)ParallelParam.RowCycles - (int)ParallelParam.TCs);
        conf[7] = (byte)T((int)ParallelParam.ColCycles - (int)ParallelParam.TCs);
        conf[8] = (byte)T((int)ParallelParam.Read1Cmd - (int)ParallelParam.TCs);
        conf[9] = (byte)T((int)ParallelParam.Read2Cmd - (int)ParallelParam.TCs);
        conf[10] = (byte)T((int)ParallelParam.ReadSpareCmd - (int)ParallelParam.TCs);
        conf[11] = (byte)T((int)ParallelParam.ReadIdCmd - (int)ParallelParam.TCs);
        conf[12] = (byte)T((int)ParallelParam.ResetCmd - (int)ParallelParam.TCs);
        conf[13] = (byte)T((int)ParallelParam.Write1Cmd - (int)ParallelParam.TCs);
        conf[14] = (byte)T((int)ParallelParam.Write2Cmd - (int)ParallelParam.TCs);
        conf[15] = (byte)T((int)ParallelParam.Erase1Cmd - (int)ParallelParam.TCs);
        conf[16] = (byte)T((int)ParallelParam.Erase2Cmd - (int)ParallelParam.TCs);
        conf[17] = (byte)T((int)ParallelParam.StatusCmd - (int)ParallelParam.TCs);
        conf[18] = (byte)T((int)ParallelParam.SetFeatureCmd - (int)ParallelParam.TCs);
        conf[19] = (byte)T((int)ParallelParam.EnableHwEccAddr - (int)ParallelParam.TCs);
        conf[20] = (byte)T((int)ParallelParam.EnableHwEccValue - (int)ParallelParam.TCs);
        conf[21] = (byte)T((int)ParallelParam.DisableHwEccValue - (int)ParallelParam.TCs);
        return conf;
    }
}

/// <summary>SPI NOR/dataflash description.</summary>
public sealed class SpiChipInfo : ChipInfo
{
    public const int ParamCount = (int)SpiParam.Count - (int)SpiParam.PageOffset;

    public uint[] Params { get; } = new uint[ParamCount];

    public SpiChipInfo()
    {
        Hal = 1;
    }

    public override uint GetParam(int index)
    {
        var param = (SpiParam)index;
        return param switch
        {
            SpiParam.Name => 0,
            SpiParam.PageSize => PageSize,
            SpiParam.BlockSize => BlockSize,
            SpiParam.TotalSize => (uint)TotalSize,
            >= SpiParam.PageOffset and < SpiParam.Count => Params[index - (int)SpiParam.PageOffset],
            _ => 0
        };
    }

    public override bool SetParam(int index, uint value)
    {
        var param = (SpiParam)index;
        switch (param)
        {
            case SpiParam.PageSize:
                PageSize = value;
                return true;
            case SpiParam.BlockSize:
                BlockSize = value;
                return true;
            case SpiParam.TotalSize:
                TotalSize = value;
                return true;
        }

        if (param >= SpiParam.PageOffset && param < SpiParam.Count)
        {
            Params[index - (int)SpiParam.PageOffset] = value;
            return true;
        }

        return param == SpiParam.Name;
    }

    /// <summary>13 byte packed structure understood by the STM32 firmware.</summary>
    public override byte[] GetHalConf()
    {
        var conf = new byte[13];
        for (var i = 0; i < 9; i++)
        {
            conf[i] = (byte)Params[i];
        }

        BinaryPrimitives.WriteUInt32LittleEndian(conf.AsSpan(9), Params[(int)SpiParam.Freq - (int)SpiParam.PageOffset]);
        return conf;
    }
}

/// <summary>SPI NAND flash description.</summary>
public sealed class SpiNandChipInfo : ChipInfo
{
    public const int ParamCount = (int)SpiNandParam.Count - (int)SpiNandParam.PageOffset;

    public uint[] Params { get; } = new uint[ParamCount];

    public SpiNandChipInfo()
    {
        Hal = 2;
    }

    public override uint GetParam(int index)
    {
        var param = (SpiNandParam)index;
        return param switch
        {
            SpiNandParam.Name => 0,
            SpiNandParam.PageSize => PageSize,
            SpiNandParam.BlockSize => BlockSize,
            SpiNandParam.TotalSize => (uint)TotalSize,
            SpiNandParam.SpareSize => SpareSize,
            SpiNandParam.BadBlockMarkOffset => BadBlockMarkOffset,
            >= SpiNandParam.PageOffset and < SpiNandParam.Count => Params[index - (int)SpiNandParam.PageOffset],
            _ => 0
        };
    }

    public override bool SetParam(int index, uint value)
    {
        var param = (SpiNandParam)index;
        switch (param)
        {
            case SpiNandParam.PageSize:
                PageSize = value;
                return true;
            case SpiNandParam.BlockSize:
                BlockSize = value;
                return true;
            case SpiNandParam.TotalSize:
                TotalSize = value;
                return true;
            case SpiNandParam.SpareSize:
                SpareSize = value;
                return true;
            case SpiNandParam.BadBlockMarkOffset:
                BadBlockMarkOffset = (byte)value;
                return true;
        }

        if (param >= SpiNandParam.PageOffset && param < SpiNandParam.Count)
        {
            Params[index - (int)SpiNandParam.PageOffset] = value;
            return true;
        }

        return param == SpiNandParam.Name;
    }

    /// <summary>22 byte packed structure understood by the STM32 SPI NAND HAL.</summary>
    public override byte[] GetHalConf()
    {
        var conf = new byte[22];
        for (var i = 0; i < 14; i++)
        {
            conf[i] = (byte)Params[i];
        }

        BinaryPrimitives.WriteUInt32LittleEndian(
            conf.AsSpan(14),
            Params[(int)SpiNandParam.Freq - (int)SpiNandParam.PageOffset]);
        BinaryPrimitives.WriteUInt32LittleEndian(
            conf.AsSpan(18),
            PageSize);
        return conf;
    }
}

/// <summary>Conversion of the database timings into the FSMC timing registers.</summary>
public static class StmTimings
{
    private const double Thclk = 13.88;
    private const double TsuDNoe = 25.0;

    public readonly record struct Timings(byte Setup, byte Wait, byte Hold, byte HiZ, byte Clr, byte Ar);

    public static Timings Compute(uint[] p)
    {
        double P(ParallelParam param) => p[(int)param - (int)ParallelParam.TCs];

        var tCS = P(ParallelParam.TCs);
        var tCLS = P(ParallelParam.TCls);
        var tALS = P(ParallelParam.TAls);
        var tCLR = P(ParallelParam.TClr);
        var tAR = P(ParallelParam.TAr);
        var tWP = P(ParallelParam.TWp);
        var tRP = P(ParallelParam.TRp);
        var tDS = P(ParallelParam.TDs);
        var tCH = P(ParallelParam.TCh);
        var tCLH = P(ParallelParam.TClh);
        var tALH = P(ParallelParam.TAlh);
        var tWC = P(ParallelParam.TWc);
        var tRC = P(ParallelParam.TRc);
        var tREA = P(ParallelParam.TRea);

        // Address setup: the longest of the command/address latch times minus the
        // write pulse, expressed in HCLK cycles.
        var setup = (int)Math.Ceiling((Math.Max(Math.Max(Math.Max(tCS, tCLS), Math.Max(tALS, tCLR)), tAR) - tWP) / Thclk - 1.0);
        if (setup <= 0) setup = 1;

        // Data phase: the longest of the write pulse and the read pulse.
        var wait = (int)Math.Ceiling(Math.Max(tWP, tRP) / Thclk - 1.0);
        if (wait < 0) wait = 0;

        var waitRead = (int)Math.Ceiling((tREA + TsuDNoe) / Thclk - 1.0);
        if (waitRead < 0) waitRead = 0;
        if (waitRead > wait) wait = waitRead;

        var hiZ = (int)Math.Ceiling((Math.Max(Math.Max(tCS, tALS), tCLS) + (tWP - tDS)) / Thclk - 1.0);
        if (hiZ < 0) hiZ = 0;

        var hold = (int)Math.Ceiling(Math.Max(Math.Max(tCH, tCLH), tALH) / Thclk - 1.0);
        if (hold <= 0) hold = 2;

        // Extend the address setup until a complete cycle fits the access time.
        var cycle = Math.Max(tWC, tRC);
        while ((setup + 1 + wait + 1 + hold + 1) * Thclk < cycle)
        {
            setup++;
        }

        var ar = (int)Math.Ceiling(tAR / Thclk - 4.0 - setup);
        if (ar < 0) ar = 0;

        var clr = (int)Math.Ceiling(tCLR / Thclk - 4.0 - setup);
        if (clr < 0) clr = 0;

        return new Timings((byte)setup, (byte)wait, (byte)hold, (byte)hiZ, (byte)clr, (byte)ar);
    }
}
