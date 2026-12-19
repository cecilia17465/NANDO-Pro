using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using NandoPro.Model;

namespace NandoPro.Dialogs;

/// <summary>
/// Editor for one of the chip databases. The grid mirrors the Qt table model:
/// one row per chip, one column per database field, hex formatting for the
/// command/id fields and "-" for the optional ones.
/// </summary>
public partial class ChipDbDialog : Window
{
    private enum ColumnKind
    {
        Name,
        Hex,
        HexOptional,
        Number
    }

    private readonly record struct ColumnMeta(string Header, string ToolTip, double Width, ColumnKind Kind);

    private readonly ChipDb _db;
    private readonly ColumnMeta[] _meta;
    private readonly ObservableCollection<ChipRow> _rows = new();

    public ChipDbDialog(ChipDb db)
    {
        InitializeComponent();

        _db = db;
        _meta = db switch
        {
            ParallelChipDb => ParallelColumns,
            SpiChipDb => SpiColumns,
            _ => SpiNandColumns
        };
        Title = db switch
        {
            ParallelChipDb => "Parallel chip database",
            SpiChipDb => "Spi chip database",
            _ => "SPI NAND chip database"
        };

        BuildColumns();
        LoadRows();

        ChipGrid.ItemsSource = _rows;
        Closed += (_, _) =>
        {
            if (DialogResult != true)
            {
                _db.Reset();
            }
        };
    }

    private static readonly ColumnMeta[] ParallelColumns =
    {
        new("Name", "Chip name", 130, ColumnKind.Name),
        new("Page size", "Page size in bytes", 120, ColumnKind.Hex),
        new("Block size", "Block size in bytes", 120, ColumnKind.Hex),
        new("Total size", "Total size in bytes", 120, ColumnKind.Hex),
        new("Spare size", "Spare area size in bytes", 120, ColumnKind.Hex),
        new("BB mark off.", "Bad block mark offset in the spare area", 120, ColumnKind.Number),
        new("tCS", "Chip enable setup time (ns)", 60, ColumnKind.Number),
        new("tCLS", "Command latch enable setup time (ns)", 60, ColumnKind.Number),
        new("tALS", "Address latch enable setup time (ns)", 60, ColumnKind.Number),
        new("tCLR", "Command latch enable hold time (ns)", 60, ColumnKind.Number),
        new("tAR", "Address latch enable hold time (ns)", 60, ColumnKind.Number),
        new("tWP", "Write pulse width (ns)", 60, ColumnKind.Number),
        new("tRP", "Read pulse width (ns)", 60, ColumnKind.Number),
        new("tDS", "Data setup time (ns)", 60, ColumnKind.Number),
        new("tCH", "Chip enable hold time (ns)", 60, ColumnKind.Number),
        new("tCLH", "Command latch enable hold time (ns)", 60, ColumnKind.Number),
        new("tALH", "Address latch enable hold time (ns)", 60, ColumnKind.Number),
        new("tWC", "Write cycle time (ns)", 60, ColumnKind.Number),
        new("tRC", "Read cycle time (ns)", 60, ColumnKind.Number),
        new("tREA", "Access time after read command (ns)", 60, ColumnKind.Number),
        new("Row cycles", "Number of cycles needed to address a row", 120, ColumnKind.Number),
        new("Col. cycles", "Number of cycles needed to address a column", 120, ColumnKind.Number),
        new("Read 1 com.", "First read command", 120, ColumnKind.Hex),
        new("Read 2 com.", "Second read command", 120, ColumnKind.HexOptional),
        new("Read spr. com.", "Read spare area command", 120, ColumnKind.HexOptional),
        new("Read ID com.", "Read ID command", 120, ColumnKind.Hex),
        new("Reset com.", "Reset command", 120, ColumnKind.Hex),
        new("Write 1 com.", "First write command", 120, ColumnKind.Hex),
        new("Write 2 com.", "Second write command", 120, ColumnKind.HexOptional),
        new("Erase 1 com.", "First erase command", 120, ColumnKind.Hex),
        new("Erase 2 com.", "Second erase command", 120, ColumnKind.HexOptional),
        new("Status com.", "Read status command", 120, ColumnKind.Hex),
        new("Set feat. com.", "Set feature command", 120, ColumnKind.HexOptional),
        new("En. HW ECC addr.", "Enable hardware ECC address", 120, ColumnKind.HexOptional),
        new("En. HW ECC val.", "Enable hardware ECC value", 120, ColumnKind.HexOptional),
        new("Dis. HW ECC val.", "Disable hardware ECC value", 120, ColumnKind.HexOptional),
        new("ID 1", "First ID byte", 60, ColumnKind.Hex),
        new("ID 2", "Second ID byte", 60, ColumnKind.Hex),
        new("ID 3", "Third ID byte", 60, ColumnKind.HexOptional),
        new("ID 4", "Fourth ID byte", 60, ColumnKind.HexOptional),
        new("ID 5", "Fifth ID byte", 60, ColumnKind.HexOptional)
    };

    private static readonly ColumnMeta[] SpiColumns =
    {
        new("Name", "Chip name", 120, ColumnKind.Name),
        new("Page size", "Page size in bytes", 120, ColumnKind.Hex),
        new("Block size", "Block size in bytes", 120, ColumnKind.Hex),
        new("Total size", "Total size in bytes", 120, ColumnKind.Hex),
        new("Page off.", "Page offset in address", 110, ColumnKind.Number),
        new("Read com.", "Page read command", 110, ColumnKind.Hex),
        new("Read ID com.", "Read ID command", 110, ColumnKind.Hex),
        new("Write com.", "Page write command", 110, ColumnKind.Hex),
        new("Write en. com.", "Write enable command", 110, ColumnKind.HexOptional),
        new("Erase com.", "Block erase command", 110, ColumnKind.Hex),
        new("Status com.", "Read status command", 110, ColumnKind.Hex),
        new("Busy bit", "Busy bit number (0-7) in the status register", 110, ColumnKind.Number),
        new("Busy bit state", "Busy bit active state (0/1)", 110, ColumnKind.Number),
        new("Freq. (kHz)", "Maximum supported SPI frequency in kHz", 110, ColumnKind.Number),
        new("ID 1", "Chip ID 1st byte", 50, ColumnKind.Hex),
        new("ID 2", "Chip ID 2nd byte", 50, ColumnKind.Hex),
        new("ID 3", "Chip ID 3rd byte", 50, ColumnKind.HexOptional),
        new("ID 4", "Chip ID 4th byte", 50, ColumnKind.HexOptional),
        new("ID 5", "Chip ID 5th byte", 50, ColumnKind.HexOptional)
    };

    private static readonly ColumnMeta[] SpiNandColumns =
    {
        new("Name", "Chip name", 120, ColumnKind.Name),
        new("Page size", "Page size in bytes", 110, ColumnKind.Hex),
        new("Block size", "Block size in bytes", 110, ColumnKind.Hex),
        new("Total size", "Total size in bytes", 120, ColumnKind.Hex),
        new("Spare size", "Spare area size in bytes", 110, ColumnKind.Hex),
        new("BB mark off.", "Bad block mark offset in the spare area", 110, ColumnKind.Number),
        new("Page off.", "Page offset in address", 100, ColumnKind.Number),
        new("Read com.", "Read from cache command", 100, ColumnKind.Hex),
        new("Read ID com.", "Read ID command", 100, ColumnKind.Hex),
        new("Write com.", "Program load command", 100, ColumnKind.Hex),
        new("Write en. com.", "Write enable command", 100, ColumnKind.HexOptional),
        new("Erase com.", "Block erase command", 100, ColumnKind.Hex),
        new("Status com.", "Read status command", 100, ColumnKind.Hex),
        new("Busy bit", "Busy bit number (0-7) in the status register", 100, ColumnKind.Number),
        new("Busy bit state", "Busy bit active state (0/1)", 100, ColumnKind.Number),
        new("Config reg", "Configuration register address", 100, ColumnKind.Hex),
        new("Status reg", "Status register address", 100, ColumnKind.Hex),
        new("Read page com.", "Page data read command", 100, ColumnKind.Hex),
        new("Prog. exec com.", "Program execute command", 100, ColumnKind.Hex),
        new("Write status com.", "Write status register command", 100, ColumnKind.Hex),
        new("Freq. (kHz)", "Maximum supported SPI frequency in kHz", 100, ColumnKind.Number),
        new("ID 1", "Chip ID 1st byte", 50, ColumnKind.Hex),
        new("ID 2", "Chip ID 2nd byte", 50, ColumnKind.Hex),
        new("ID 3", "Chip ID 3rd byte", 50, ColumnKind.HexOptional),
        new("ID 4", "Chip ID 4th byte", 50, ColumnKind.HexOptional),
        new("ID 5", "Chip ID 5th byte", 50, ColumnKind.HexOptional)
    };

    private void BuildColumns()
    {
        for (var i = 0; i < _meta.Length; i++)
        {
            var column = new DataGridTextColumn
            {
                Header = new TextBlock { Text = _meta[i].Header, ToolTip = _meta[i].ToolTip },
                Binding = new Binding($"[{i}]")
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
                },
                Width = new DataGridLength(_meta[i].Width)
            };

            ChipGrid.Columns.Add(column);
        }
    }

    private void LoadRows()
    {
        foreach (var chip in _db.Chips)
        {
            var row = new ChipRow(_meta.Length) { [0] = chip.Name };
            for (var i = 1; i < _meta.Length; i++)
            {
                row[i] = Format(i, chip.GetParam(i));
            }

            _rows.Add(row);
        }
    }

    private string Format(int index, uint value)
    {
        if (_meta[index].Kind == ColumnKind.HexOptional && value == ChipInfo.Undefined)
        {
            return "-";
        }

        return _meta[index].Kind == ColumnKind.Number
            ? value.ToString(CultureInfo.InvariantCulture)
            : $"0x{value:x}";
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        var row = new ChipRow(_meta.Length);
        for (var i = 1; i < _meta.Length; i++)
        {
            row[i] = Format(i, 0);
        }

        _rows.Add(row);
        ChipGrid.SelectedIndex = _rows.Count - 1;
        ChipGrid.ScrollIntoView(row);
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        var selected = ChipGrid.SelectedItems.Cast<ChipRow>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var row in selected)
        {
            _rows.Remove(row);
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        var chips = new List<ChipInfo>(_rows.Count);
        for (var r = 0; r < _rows.Count; r++)
        {
            ChipInfo chip = _db switch
            {
                ParallelChipDb => new ParallelChipInfo(),
                SpiChipDb => new SpiChipInfo(),
                _ => new SpiNandChipInfo()
            };
            var row = _rows[r];
            chip.Name = (row[0] ?? string.Empty).Trim();

            for (var i = 1; i < _meta.Length; i++)
            {
                if (!TryParseCell(r, i, row[i], out var value, out var error))
                {
                    MessageBox.Show(this, error, "NANDO", MessageBoxButton.OK, MessageBoxImage.Warning);
                    ChipGrid.CurrentCell = new DataGridCellInfo(row, ChipGrid.Columns[i]);
                    return;
                }

                chip.SetParam(i, value);
            }

            chips.Add(chip);
        }

        try
        {
            _db.ReplaceAll(chips);
            _db.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "NANDO", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        DialogResult = true;
    }

    private bool TryParseCell(int rowIndex, int columnIndex, string? text, out uint value, out string error)
    {
        value = 0;
        error = string.Empty;
        var kind = _meta[columnIndex].Kind;
        var cell = (text ?? string.Empty).Trim();

        if (cell == "-")
        {
            if (kind == ColumnKind.HexOptional)
            {
                value = ChipInfo.Undefined;
                return true;
            }

            error = $"Row {rowIndex + 1}, column \"{_meta[columnIndex].Header}\": a value is required.";
            return false;
        }

        if (cell.Length == 0)
        {
            error = $"Row {rowIndex + 1}, column \"{_meta[columnIndex].Header}\": a value is required.";
            return false;
        }

        ulong parsed;
        try
        {
            if (kind is ColumnKind.Hex or ColumnKind.HexOptional)
            {
                var digits = cell.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? cell[2..] : cell;
                parsed = ulong.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            else
            {
                parsed = ulong.Parse(cell, NumberStyles.Integer, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            error = $"Row {rowIndex + 1}, column \"{_meta[columnIndex].Header}\": \"{cell}\" is not a valid value.";
            return false;
        }

        if (!Validate(columnIndex, parsed, out var reason))
        {
            error = $"Row {rowIndex + 1}, column \"{_meta[columnIndex].Header}\": {reason}";
            return false;
        }

        value = (uint)parsed;
        return true;
    }

    private bool Validate(int columnIndex, ulong value, out string reason)
    {
        reason = string.Empty;

        if (_db is ParallelChipDb)
        {
            switch (columnIndex)
            {
                case (int)ParallelParam.BadBlockMarkOffset:
                    return Range(value, 0, 0xFF, out reason);
                case (int)ParallelParam.RowCycles:
                case (int)ParallelParam.ColCycles:
                    return Range(value, 1, 4, out reason);
            }

            if (columnIndex >= (int)ParallelParam.Read1Cmd && columnIndex <= (int)ParallelParam.Id5)
            {
                return Range(value, 0, 0xFF, out reason);
            }

            return value <= uint.MaxValue || Fail(out reason);
        }

        if (_db is SpiNandChipDb)
        {
            switch (columnIndex)
            {
                case (int)SpiNandParam.BadBlockMarkOffset:
                    return Range(value, 0, 0xFF, out reason);
                case (int)SpiNandParam.PageOffset:
                    return Range(value, 0, 0xFF, out reason);
                case (int)SpiNandParam.BusyBit:
                    return Range(value, 0, 7, out reason);
                case (int)SpiNandParam.BusyState:
                    return Range(value, 0, 1, out reason);
            }

            if (columnIndex >= (int)SpiNandParam.ReadCmd && columnIndex <= (int)SpiNandParam.WriteStatusCmd)
            {
                return Range(value, 0, 0xFF, out reason);
            }

            if (columnIndex >= (int)SpiNandParam.ConfigAddr && columnIndex <= (int)SpiNandParam.StatusAddr)
            {
                return Range(value, 0, 0xFF, out reason);
            }

            if (columnIndex >= (int)SpiNandParam.Id1 && columnIndex <= (int)SpiNandParam.Id5)
            {
                return Range(value, 0, 0xFF, out reason);
            }

            return value <= uint.MaxValue || Fail(out reason);
        }

        switch (columnIndex)
        {
            case (int)SpiParam.PageOffset:
                return Range(value, 0, 0xFF, out reason);
            case (int)SpiParam.BusyBit:
                return Range(value, 0, 7, out reason);
            case (int)SpiParam.BusyState:
                return Range(value, 0, 1, out reason);
        }

        if (columnIndex >= (int)SpiParam.ReadCmd && columnIndex <= (int)SpiParam.StatusCmd)
        {
            return Range(value, 0, 0xFF, out reason);
        }

        if (columnIndex >= (int)SpiParam.Id1 && columnIndex <= (int)SpiParam.Id5)
        {
            return Range(value, 0, 0xFF, out reason);
        }

        return value <= uint.MaxValue || Fail(out reason);
    }

    private static bool Fail(out string reason)
    {
        reason = "value is out of range.";
        return false;
    }

    private static bool Range(ulong value, ulong minimum, ulong maximum, out string reason)
    {
        reason = string.Empty;
        if (value >= minimum && value <= maximum)
        {
            return true;
        }

        reason = $"value must be in the range {minimum}..{maximum}.";
        return false;
    }
}

/// <summary>One editable row of the database grid, addressed by column index.</summary>
public sealed class ChipRow : INotifyPropertyChanged
{
    private readonly string[] _cells;

    public ChipRow(int count) => _cells = new string[count];

    public string this[int index]
    {
        get => _cells[index];
        set
        {
            if (_cells[index] == value)
            {
                return;
            }

            _cells[index] = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
