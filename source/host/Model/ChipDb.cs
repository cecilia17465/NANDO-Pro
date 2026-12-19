using System.Globalization;
using System.IO;
using NandoPro.Core;

namespace NandoPro.Model;

/// <summary>
/// Base class of the chip databases. The text format is the one of the Qt version:
/// lines starting with '#' are comments and are preserved, every other non empty
/// line is a comma separated chip description whose first field is the chip name.
/// </summary>
public abstract class ChipDb
{
    private readonly List<ChipInfo> _chips = new();
    private readonly List<string> _comments = new();

    public IReadOnlyList<ChipInfo> Chips => _chips;

    public string FilePath { get; private set; } = string.Empty;

    public abstract string FileName { get; }

    /// <summary>Number of comma separated fields per line, including the chip name.</summary>
    public abstract int ParamCount { get; }

    protected abstract ChipInfo CreateChip();

    /// <summary>Checks whether the chip description matches the id read from the device.</summary>
    protected abstract bool Matches(ChipInfo chip, byte[] id);

    public ChipInfo? this[int index] => index >= 0 && index < _chips.Count ? _chips[index] : null;

    public ChipInfo? GetById(int index) => this[index];

    public int Count => _chips.Count;

    public static string Locate(string fileName)
    {
        var directories = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets"),
            AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NANDO"),
            Environment.CurrentDirectory
        };

        foreach (var directory in directories)
        {
            var candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new NandoException(
            $"Chip DB file {fileName} was not found in {string.Join(";", directories)}");
    }

    public void Load(string? filePath = null)
    {
        FilePath = filePath ?? Locate(FileName);
        _chips.Clear();
        _comments.Clear();

        foreach (var line in File.ReadLines(FilePath))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                _comments.Add(line);
                continue;
            }

            var fields = line.Split(',');
            if (fields.Length != ParamCount)
            {
                throw new NandoException(
                    $"Failed to read chip DB entry. Expected {ParamCount} parameters, but read {fields.Length}.");
            }

            var chip = CreateChip();
            chip.Name = fields[0].Trim();
            for (var i = 1; i < fields.Length; i++)
            {
                chip.SetParam(i, ParseParam(fields[i]));
            }

            _chips.Add(chip);
        }
    }

    public void Save(string? filePath = null)
    {
        if (!string.IsNullOrEmpty(filePath))
        {
            FilePath = filePath;
        }

        if (string.IsNullOrEmpty(FilePath))
        {
            throw new NandoException("Chip DB file path is not set");
        }

        var lines = new List<string>(_comments.Count + _chips.Count + 1);
        lines.AddRange(_comments);
        foreach (var chip in _chips)
        {
            var fields = new string[ParamCount];
            fields[0] = chip.Name;
            for (var i = 1; i < ParamCount; i++)
            {
                fields[i] = FormatParam(chip.GetParam(i));
            }

            lines.Add(string.Join(", ", fields));
        }

        File.WriteAllLines(FilePath, lines);
    }

    public void Reset() => Load(string.IsNullOrEmpty(FilePath) ? null : FilePath);

    public ChipInfo? FindById(byte[] id)
    {
        foreach (var chip in _chips)
        {
            if (Matches(chip, id))
            {
                return chip;
            }
        }

        return null;
    }

    public ChipInfo? FindByName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        foreach (var chip in _chips)
        {
            if (string.Equals(chip.Name, name, StringComparison.Ordinal))
            {
                return chip;
            }
        }

        return null;
    }

    public void AddChip(ChipInfo chip) => _chips.Add(chip);

    /// <summary>Replaces the whole content, used by the database editor.</summary>
    public void ReplaceAll(IEnumerable<ChipInfo> chips)
    {
        _chips.Clear();
        _chips.AddRange(chips);
    }

    public void RemoveAt(int index)
    {
        if (index >= 0 && index < _chips.Count)
        {
            _chips.RemoveAt(index);
        }
    }

    /// <summary>Optional parameters are written as "-", everything else in decimal.</summary>
    private static string FormatParam(uint value) =>
        value == ChipInfo.Undefined ? "-" : value.ToString(CultureInfo.InvariantCulture);

    private static uint ParseParam(string token)
    {
        var text = token.Trim();
        if (text.Length == 0 || text == "-")
        {
            return ChipInfo.Undefined;
        }

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return (uint)ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return (uint)ulong.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }
}

/// <summary>nando_parallel_chip_db.csv - parallel NAND flash.</summary>
public sealed class ParallelChipDb : ChipDb
{
    public override string FileName => "nando_parallel_chip_db.csv";

    public override int ParamCount => (int)ParallelParam.Count;

    protected override ChipInfo CreateChip() => new ParallelChipInfo();

    protected override bool Matches(ChipInfo chip, byte[] id)
    {
        if (id.Length < 2)
        {
            return false;
        }

        // The first two id bytes are mandatory, the remaining ones are optional and
        // an undefined value in the database matches anything.
        for (var i = 0; i < 5; i++)
        {
            var index = (int)ParallelParam.Id1 + i;
            var expected = chip.GetParam(index);
            var actual = i < id.Length ? id[i] : (byte)0;
            if (expected == ChipInfo.Undefined)
            {
                return i >= 2;
            }

            if (i >= id.Length || expected != actual)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>nando_spi_chip_db.csv - SPI NOR and data flash.</summary>
public sealed class SpiChipDb : ChipDb
{
    public override string FileName => "nando_spi_chip_db.csv";

    public override int ParamCount => (int)SpiParam.Count;

    protected override ChipInfo CreateChip() => new SpiChipInfo();

    protected override bool Matches(ChipInfo chip, byte[] id)
    {
        if (id.Length < 2)
        {
            return false;
        }

        for (var i = 0; i < 5; i++)
        {
            var index = (int)SpiParam.Id1 + i;
            var expected = chip.GetParam(index);
            var actual = i < id.Length ? id[i] : (byte)0;
            if (expected == ChipInfo.Undefined)
            {
                return i >= 2;
            }

            if (i >= id.Length || expected != actual)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>nando_spi_nand_chip_db.csv - SPI NAND flash.</summary>
public sealed class SpiNandChipDb : ChipDb
{
    public override string FileName => "nando_spi_nand_chip_db.csv";

    public override int ParamCount => (int)SpiNandParam.Count;

    protected override ChipInfo CreateChip() => new SpiNandChipInfo();

    protected override bool Matches(ChipInfo chip, byte[] id)
    {
        if (id.Length < 2)
        {
            return false;
        }

        for (var i = 0; i < 5; i++)
        {
            var index = (int)SpiNandParam.Id1 + i;
            var expected = chip.GetParam(index);
            var actual = i < id.Length ? id[i] : (byte)0;
            if (expected == ChipInfo.Undefined)
            {
                return i >= 2;
            }

            if (i >= id.Length || expected != actual)
            {
                return false;
            }
        }

        return true;
    }
}
