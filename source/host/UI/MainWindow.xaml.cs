using System.IO;
using System.Windows;
using System.Windows.Media;
using NandoPro.Core;
using NandoPro.Dialogs;
using NandoPro.Model;

namespace NandoPro.UI;

public partial class MainWindow : Window
{
    private const string ChipNameDefault = "NONE";

    public static readonly System.Windows.Input.RoutedCommand ConnectCommand = new("Connect", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand ReadIdCommand = new("ReadId", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand EraseCommand = new("Erase", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand ReadCommand = new("Read", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand SaveReadCommand = new("SaveRead", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand WriteCommand = new("Write", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand VerifyCommand = new("Verify", typeof(MainWindow));
    public static readonly System.Windows.Input.RoutedCommand ReadBadBlocksCommand = new("ReadBadBlocks", typeof(MainWindow));

    private readonly AppSettings _settings;
    private readonly Programmer _prog;
    private readonly ParallelChipDb _parallelDb = new();
    private readonly SpiChipDb _spiDb = new();
    private readonly SpiNandChipDb _spiNandDb = new();
    private readonly List<(ChipDb Db, ChipInfo Chip)> _chipItems = new();
    private readonly System.Diagnostics.Stopwatch _operationWatch = new();

    private ChipDb? _currentDb;
    private ChipInfo? _currentChip;
    private string _workFilePath = string.Empty;
    private string? _readTempPath;
    private bool _connected;
    private bool _busy;
    private bool _updatingUi;
    private ulong _lastProgress = 100;

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();

        HexViewer.DumpFontFamily = new FontFamily("Courier New");
        HexViewer.DumpFontSize = 13;

        _prog = new Programmer
        {
            PortName = _settings.PortName,
            SkipBadBlocks = _settings.SkipBadBlocks,
            IncludeSpareArea = _settings.IncludeSpareArea,
            EnableHwEcc = _settings.EnableHwEcc,
            Log = AppendLog
        };

        LoadChipDatabases();
        UpdateChipList();
        SetUiStateConnected(false);
        SetUiStateSelected(false);

        _workFilePath = _settings.WorkFilePath ?? string.Empty;
        FilePathBox.Text = _workFilePath;
        HexViewer.SetFile(_workFilePath);

        Closing += (_, _) =>
        {
            _prog.Dispose();
            DeleteTempFile(_readTempPath);
        };
    }

    private void LoadChipDatabases()
    {
        foreach (var db in new ChipDb[] { _parallelDb, _spiDb, _spiNandDb })
        {
            try
            {
                db.Load();
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }
    }

    private void UpdateChipList()
    {
        _chipItems.Clear();
        var names = new List<string> { ChipNameDefault };
        var unknown = 0;

        foreach (var db in new ChipDb[] { _parallelDb, _spiDb, _spiNandDb })
        {
            foreach (var chip in db.Chips)
            {
                var name = string.IsNullOrWhiteSpace(chip.Name) ? $"Unknown {++unknown}" : chip.Name;
                names.Add(name);
                _chipItems.Add((db, chip));
            }
        }

        _updatingUi = true;
        try
        {
            ChipComboBox.ItemsSource = names;
            ChipComboBox.SelectedIndex = 0;
        }
        finally
        {
            _updatingUi = false;
        }
    }

    private void SetUiStateConnected(bool connected)
    {
        _updatingUi = true;
        try
        {
            ChipComboBox.IsEnabled = connected;
            DetectButton.IsEnabled = connected;
            MenuFirmwareUpdate.IsEnabled = connected;
            MenuConnect.Header = connected ? "Disconnect" : "Connect";

            if (!connected)
            {
                ChipComboBox.SelectedIndex = 0;
                _currentChip = null;
                _currentDb = null;
            }
        }
        finally
        {
            _updatingUi = false;
        }

        if (!connected)
        {
            SetUiStateSelected(false);
        }
    }

    private void SetUiStateSelected(bool selected)
    {
        MenuReadId.IsEnabled = selected;
        MenuErase.IsEnabled = selected;
        MenuRead.IsEnabled = selected;
        MenuWrite.IsEnabled = selected;
        MenuVerify.IsEnabled = selected;
        MenuReadBadBlocks.IsEnabled = selected;

        FirstBlockBox.IsReadOnly = !selected;
        LastBlockBox.IsReadOnly = !selected;

        if (!selected)
        {
            BlockSizeLabel.Text = "0x0";
            return;
        }

        var chip = _currentChip;
        if (chip is null)
        {
            BlockSizeLabel.Text = "0x0";
            return;
        }

        var blocks = chip.BlockCount;
        if (blocks == 0)
        {
            BlockSizeLabel.Text = "0x0";
            return;
        }

        _updatingUi = true;
        try
        {
            FirstBlockBox.SetRange(0, (int)Math.Min(int.MaxValue, blocks - 1));
            LastBlockBox.SetRange(0, (int)Math.Min(int.MaxValue, blocks - 1));
            FirstBlockBox.Value = 0;
            LastBlockBox.Value = (int)Math.Min(int.MaxValue, blocks - 1);
        }
        finally
        {
            _updatingUi = false;
        }

        var chipSize = _settings.IncludeSpareArea ? chip.ExtendedTotalSize : chip.TotalSize;
        BlockSizeLabel.Text = $"0x{chipSize / blocks:X8}";
    }

    private async void OnChipSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_updatingUi)
        {
            return;
        }

        var index = ChipComboBox.SelectedIndex;
        if (index <= 0 || index - 1 >= _chipItems.Count)
        {
            _currentChip = null;
            _currentDb = null;
            SetUiStateSelected(false);
            return;
        }

        var (db, chip) = _chipItems[index - 1];
        _currentDb = db;
        _currentChip = chip;

        if (_busy || !_connected)
        {
            return;
        }

        AppendLog("Configuring programmer ...");
        try
        {
            await _prog.ConfChipAsync(chip);
            SetUiStateSelected(true);
            AppendLog("Programmer configured successfully");
        }
        catch (Exception ex)
        {
            SetUiStateSelected(false);
            ShowError(ex);
        }
    }

    private void OnCommandExecuted(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var args = new RoutedEventArgs();
        if (e.Command == ConnectCommand) OnConnectClick(this, args);
        else if (e.Command == ReadIdCommand) OnReadIdClick(this, args);
        else if (e.Command == EraseCommand) OnEraseClick(this, args);
        else if (e.Command == ReadCommand) OnReadClick(this, args);
        else if (e.Command == SaveReadCommand) OnSaveReadClick(this, args);
        else if (e.Command == WriteCommand) OnWriteClick(this, args);
        else if (e.Command == VerifyCommand) OnVerifyClick(this, args);
        else if (e.Command == ReadBadBlocksCommand) OnReadBadBlocksClick(this, args);
    }

    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (_connected)
        {
            _prog.Disconnect();
            _connected = false;
            SetUiStateConnected(false);
            AppendLog("Disconnected from programmer");
            return;
        }

        try
        {
            SetBusy(true);
            await _prog.ConnectAsync();
            _connected = true;
            AppendLog("Connected to programmer");
            AppendLog($"Firmware version: {_prog.FirmwareVersion}");
            SetUiStateConnected(true);
        }
        catch (Exception ex)
        {
            _connected = false;
            SetUiStateConnected(false);
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnReadIdClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        try
        {
            SetBusy(true);
            AppendLog("Reading chip ID ...");
            var id = await _prog.ReadChipIdAsync();
            var text = string.Join(" ", id.Select(value => $"0x{value:x2}"));
            ChipIdLabel.Text = text;
            AppendLog($"ID {text}");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnEraseClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var answer = MessageBox.Show(this, "Are you sure you want to erase the chip?", "Confirm erase",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            AppendLog("User canceled the erase operation");
            return;
        }

        var area = AreaSize();
        if (area == 0)
        {
            ShowError(new NandoException("Chip size not set"));
            return;
        }

        try
        {
            SetBusy(true);
            AppendLog("Erasing chip ...");
            SetProgress(0);
            await _prog.EraseChipAsync(StartAddress(), area);
            AppendLog("Chip has been erased successfully");
            SetProgress(100);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnReadClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        if (!EnsureChipSelected()) return;

        var chip = _currentChip!;
        var area = AreaSize();
        if (area == 0)
        {
            ShowError(new NandoException("Chip size is not set"));
            return;
        }

        DeleteTempFile(_readTempPath);
        _readTempPath = null;
        var tempPath = Path.Combine(Path.GetTempPath(), $"nando_read_{Guid.NewGuid():N}.bin");
        try
        {
            SetBusy(true);
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                HexViewer.SetFile(tempPath);
                AppendLog("Reading data ...");
                SetProgress(0);

                var sink = new Programmer.DataSink((offset, buffer, count) =>
                {
                    stream.Position = (long)offset;
                    stream.Write(buffer, 0, count);
                    return true;
                });

                var progress = new Progress<ulong>(value => ReportProgress(value, area));
                var total = await _prog.ReadChipAsync(sink, StartAddress(), area, true, progress);

                SetProgress(100);
                if (total != area)
                {
                    throw new NandoException(
                        $"Read operation returned more or less than requested: {total}!={area}");
                }
            }

            _readTempPath = tempPath;
            AppendLog("Data has been successfully read");
            HexViewer.SetFile(tempPath);
            HexViewer.Refresh();
            SaveReadData(chip);
        }
        catch (Exception ex)
        {
            DeleteTempFile(tempPath);
            _readTempPath = null;
            HexViewer.SetFile(_workFilePath);
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnSaveReadClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        try
        {
            SetBusy(true);
            SaveReadData(_currentChip);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SaveReadData(ChipInfo? chip)
    {
        if (_readTempPath is null || !File.Exists(_readTempPath))
        {
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save read data as",
            Filter = "Binary file(*.bin)|*.bin|All Files(*)|*.*",
            DefaultExt = ".bin",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = chip is null ? "nando.bin" : DefaultDumpFileName(chip)
        };
        if (dialog.ShowDialog(this) != true)
        {
            AppendLog("Save canceled. Use Device -> Save read data as to save later.");
            return;
        }

        try
        {
            File.Copy(_readTempPath, dialog.FileName, overwrite: true);
            AppendLog($"Data saved to {dialog.FileName}");
            HexViewer.SetFile(dialog.FileName);
            HexViewer.Refresh();
            DeleteTempFile(_readTempPath);
            _readTempPath = null;
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private async void OnWriteClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        if (!EnsureWorkFileReady()) return;

        var chip = _currentChip!;
        var path = _workFilePath;
        Stream stream;
        try
        {
            stream = OpenInputFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(new NandoException($"Failed to open {path} for reading"));
            return;
        }
        catch (Exception ex)
        {
            ShowError(ex);
            return;
        }

        using (stream)
        {
            if (stream.Length == 0)
            {
                ShowError(new NandoException("Write file is empty"));
                return;
            }

            var pageSize = PageSize(chip);
            var area = Math.Min(RoundUp((ulong)stream.Length, pageSize), AreaSize());
            if (area == 0)
            {
                ShowError(new NandoException("Chip size is not set"));
                return;
            }

            try
            {
                SetBusy(true);
                AppendLog("Writing data ...");
                SetProgress(0);

                var source = new Programmer.DataSource((offset, buffer, count) =>
                {
                    stream.Position = (long)offset;
                    var read = stream.Read(buffer, 0, count);
                    if (read < count)
                    {
                        Array.Fill(buffer, (byte)0xFF, read, count - read);
                    }
                });

                var progress = new Progress<ulong>(value => ReportProgress(value, area));
                await _prog.WriteChipAsync(source, StartAddress(), area, pageSize, progress);

                AppendLog("Data has been successfully written");
                SetProgress(100);
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    private async void OnVerifyClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        if (!EnsureWorkFileReady()) return;

        var chip = _currentChip!;
        var path = _workFilePath;
        Stream stream;
        try
        {
            stream = OpenInputFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(new NandoException($"Failed to open {path} for reading"));
            return;
        }
        catch (Exception ex)
        {
            ShowError(ex);
            return;
        }

        using (stream)
        {
            if (stream.Length == 0)
            {
                ShowError(new NandoException("Compare file is empty"));
                return;
            }

            var pageSize = PageSize(chip);
            var area = Math.Min(RoundUp((ulong)stream.Length, pageSize), AreaSize());
            if (area == 0)
            {
                ShowError(new NandoException("Chip size is not set"));
                return;
            }

            try
            {
                SetBusy(true);
                AppendLog("Reading data ...");
                SetProgress(0);

                var compare = new byte[Math.Max(pageSize, 1)];
                long lastWrongBlock = -1;

                var sink = new Programmer.DataSink((offset, buffer, count) =>
                {
                    stream.Position = (long)offset;
                    var read = stream.Read(compare, 0, Math.Min(count, compare.Length));
                    for (var i = 0; i < count; i++)
                    {
                        if (i < read && buffer[i] == compare[i]) continue;

                        var address = offset + (ulong)i;
                        var block = chip.BlockSize == 0 ? 0 : (long)(address / chip.BlockSize);
                        if (block != lastWrongBlock)
                        {
                            lastWrongBlock = block;
                            AppendLog($"Wrong block: {block} , Wrong byte addr: 0x{address:x8}");
                        }
                    }

                    return true;
                });

                var progress = new Progress<ulong>(value => ReportProgress(value, area));
                await _prog.ReadChipAsync(sink, StartAddress(), area, true, progress);

                SetProgress(100);
                AppendLog($"{area} bytes read. Verify end.");
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    private async void OnReadBadBlocksClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var chip = _currentChip;
        if (chip is null) return;

        var pageNum = Math.Max(1UL, chip.ExtendedPageSize == 0 ? 1UL : chip.ExtendedTotalSize / chip.ExtendedPageSize);

        try
        {
            SetBusy(true);
            AppendLog("Reading bad blocks ...");
            SetProgress(0);
            var progress = new Progress<ulong>(value => ReportProgress(value, pageNum));
            await _prog.ReadBadBlocksAsync(progress);
            AppendLog("Bad blocks have been successfully read");
            SetProgress(100);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnDetectClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        try
        {
            SetBusy(true);
            var found = await DetectChipAsync(_parallelDb);
            if (!found && !ReferenceEquals(_currentDb, _spiDb))
            {
                found = await DetectChipAsync(_spiDb);
            }
            if (!found && !ReferenceEquals(_currentDb, _spiNandDb))
            {
                found = await DetectChipAsync(_spiNandDb);
            }

            if (!found)
            {
                AppendLog("Chip not found in database");
            }
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<bool> DetectChipAsync(ChipDb db)
    {
        if (db.Count == 0)
        {
            return false;
        }

        var candidate = db.Chips[0];
        _currentDb = db;

        AppendLog("Configuring programmer ...");
        await _prog.ConfChipAsync(candidate);

        var id = await _prog.ReadChipIdAsync();
        var text = string.Join(" ", id.Select(value => $"0x{value:x2}"));
        ChipIdLabel.Text = text;
        AppendLog($"ID {text}");

        var chip = db.FindById(id);
        if (chip is null)
        {
            return false;
        }

        var index = _chipItems.FindIndex(item => ReferenceEquals(item.Chip, chip));
        if (index >= 0)
        {
            _updatingUi = true;
            try
            {
                ChipComboBox.SelectedIndex = index + 1;
            }
            finally
            {
                _updatingUi = false;
            }

            _currentChip = chip;
            SetUiStateSelected(true);
            AppendLog($"Chip detected: {chip.Name}");
        }

        return true;
    }

    private async void OnFirmwareUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var dialog = new FirmwareUpdateDialog { Owner = this };
        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FilePath))
        {
            return;
        }

        try
        {
            SetBusy(true);
            AppendLog("Firmware update ...");
            SetProgress(0);
            var progress = new Progress<ulong>(value => SetProgress(value));
            await _prog.FirmwareUpdateAsync(dialog.FilePath, progress);
            AppendLog("Firmware update completed. Please restart device.");
            SetProgress(100);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnProgrammerSettingsClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ProgrammerSettingsDialog(_settings) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        dialog.ApplyTo(_settings);
        _settings.Save();
        ApplyProgrammerSettings();
    }

    private void OnParallelChipDbClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ChipDbDialog(_parallelDb) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            UpdateChipList();
        }
    }

    private void OnSpiChipDbClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ChipDbDialog(_spiDb) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            UpdateChipList();
        }
    }

    private void OnSpiNandChipDbClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ChipDbDialog(_spiNandDb) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            UpdateChipList();
        }
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        new AboutDialog { Owner = this }.ShowDialog();
    }

    private void OnSelectFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a file.",
            Filter = "Binary or HEX file(*.bin;*.hex)|*.bin;*.hex|Binary file(*.bin)|*.bin|Intel HEX file(*.hex)|*.hex|All Files(*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            SetWorkFile(dialog.FileName);
        }
    }

    private void OnFilePathLostFocus(object sender, RoutedEventArgs e)
    {
        var path = FilePathBox.Text.Trim();
        if (path.Length == 0 || path == _workFilePath)
        {
            return;
        }

        SetWorkFile(path);
    }

    private void OnFilePathKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            OnFilePathLostFocus(sender, e);
        }
    }

    private void SetWorkFile(string path)
    {
        _workFilePath = path;
        FilePathBox.Text = path;
        _settings.WorkFilePath = path;
        _settings.Save();
        HexViewer.SetFile(path);
    }

    private void OnBlockRangeChanged(object? sender, EventArgs e)
    {
        if (_updatingUi || _currentChip is null)
        {
            return;
        }

        if (FirstBlockBox.Value > LastBlockBox.Value)
        {
            _updatingUi = true;
            try
            {
                LastBlockBox.Value = FirstBlockBox.Value;
            }
            finally
            {
                _updatingUi = false;
            }
        }
    }

    private void ApplyProgrammerSettings()
    {
        _prog.PortName = _settings.PortName;
        _prog.SkipBadBlocks = _settings.SkipBadBlocks;
        _prog.IncludeSpareArea = _settings.IncludeSpareArea;
        _prog.EnableHwEcc = _settings.EnableHwEcc;

        if (_currentChip is not null)
        {
            SetUiStateSelected(true);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        MenuConnect.IsEnabled = !busy;
        DetectButton.IsEnabled = !busy && _connected;
        ChipComboBox.IsEnabled = !busy && _connected;
        SelectFileButton.IsEnabled = !busy;
        FilePathBox.IsEnabled = !busy;
        MenuFirmwareUpdate.IsEnabled = !busy && _connected;

        var selected = !busy && _currentChip is not null;
        MenuReadId.IsEnabled = selected;
        MenuErase.IsEnabled = selected;
        MenuRead.IsEnabled = selected;
        MenuSaveRead.IsEnabled = !busy && _readTempPath is not null && File.Exists(_readTempPath);
        MenuWrite.IsEnabled = selected;
        MenuVerify.IsEnabled = selected;
        MenuReadBadBlocks.IsEnabled = selected;
        FirstBlockBox.IsReadOnly = !selected;
        LastBlockBox.IsReadOnly = !selected;
    }

    private bool EnsureWorkFileReady()
    {
        if (!EnsureChipSelected())
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_workFilePath))
        {
            ShowError(new NandoException("Write file is not set"));
            return false;
        }

        return true;
    }

    private bool EnsureChipSelected()
    {
        if (_currentChip is null || _currentDb is null)
        {
            ShowError(new NandoException("No chip selected"));
            return false;
        }

        return true;
    }

    private static Stream OpenInputFile(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".hex", StringComparison.OrdinalIgnoreCase))
        {
            return new MemoryStream(IntelHex.Load(path), writable: false);
        }

        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static string DefaultDumpFileName(ChipInfo chip)
    {
        var name = string.IsNullOrWhiteSpace(chip.Name) ? "nando" : chip.Name;
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        return name + ".bin";
    }

    private static void DeleteTempFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignored
        }
    }

    private uint PageSize(ChipInfo chip) => _settings.IncludeSpareArea ? chip.ExtendedPageSize : chip.PageSize;

    private ulong StartAddress()
    {
        var chip = _currentChip!;
        return (ulong)chip.BlockSize * (ulong)FirstBlockBox.Value;
    }

    /// <summary>Number of bytes covered by the selected block range.</summary>
    private ulong AreaSize()
    {
        var chip = _currentChip;
        if (chip is null || chip.BlockSize == 0)
        {
            return 0;
        }

        var start = (ulong)chip.BlockSize * (ulong)FirstBlockBox.Value;
        var end = (ulong)chip.BlockSize * (ulong)(LastBlockBox.Value + 1);
        return end > start ? end - start : 0;
    }

    private static ulong RoundUp(ulong value, uint alignment) =>
        alignment == 0 ? value : (value + alignment - 1) / alignment * alignment;

    private void ReportProgress(ulong value, ulong total)
    {
        if (total == 0)
        {
            return;
        }

        var percent = value * 100 / total;
        SetProgress(percent);
    }

    private void SetProgress(ulong progress)
    {
        if (progress == _lastProgress)
        {
            return;
        }

        if (progress == 0)
        {
            _operationWatch.Restart();
        }
        else if (!_operationWatch.IsRunning)
        {
            _operationWatch.Start();
        }

        _lastProgress = progress;
        var elapsed = _operationWatch.Elapsed;
        var total = progress == 0
            ? TimeSpan.Zero
            : TimeSpan.FromTicks((long)(elapsed.Ticks * 100.0 / progress));

        ProgressLabel.Text = $"Progress: {progress}%    Passed: {FormatDuration(elapsed)}    Total: {FormatDuration(total)}";

        if (progress == 100 && _settings.EnableAlert)
        {
            MessageBox.Show(this, "Completed.", "NANDO", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static string FormatDuration(TimeSpan span) =>
        $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";

    private void AppendLog(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => AppendLog(message));
            return;
        }

        LogBox.AppendText(message + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private void ShowError(Exception exception)
    {
        var message = exception is NandoException nando && nando.Code != 0
            ? ErrCode.ToText(nando.Code)
            : exception.Message;

        AppendLog($"Error: {message}");
        MessageBox.Show(this, message, "NANDO", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
