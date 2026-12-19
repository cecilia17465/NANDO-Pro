using System.Buffers.Binary;
using System.IO;
using NandoPro.Model;

namespace NandoPro.Core;

/// <summary>
/// High level programmer API. Unlike the Qt version - which opened and closed the
/// serial port for every single operation - the port is kept open and all calls are
/// serialized through a semaphore. After every operation the receive queue is
/// drained, because the firmware still terminates each command with a status packet
/// which the read loop may not have consumed.
/// </summary>
public sealed class Programmer : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NandoSerial? _port;

    public string PortName { get; set; } = "COM1";

    public int BaudRate { get; set; } = 4000000;

    public bool SkipBadBlocks { get; set; } = true;

    public bool IncludeSpareArea { get; set; }

    public bool EnableHwEcc { get; set; }

    public FwVersion FirmwareVersion { get; private set; } = new(0, 0, 0);

    /// <summary>Receives the log lines produced by the reader/writer.</summary>
    public Action<string>? Log { get; set; }

    public bool IsConnected => _port is { IsOpen: true };

    /// <summary>Receives a chunk of read data; the return value stops the transfer when false.</summary>
    public delegate bool DataSink(ulong offset, byte[] buffer, int count);

    /// <summary>Fills a page with data; the remaining bytes keep the 0xFF padding.</summary>
    public delegate void DataSource(ulong offset, byte[] buffer, int count);

    public Task ConnectAsync(CancellationToken cancellationToken = default) =>
        RunAsync(ct => ConnectCore(ct), cancellationToken);

    public void Disconnect()
    {
        _port?.Dispose();
        _port = null;
    }

    public Task<byte[]> ReadChipIdAsync(CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            var id = new byte[5];
            try
            {
                NandoReader.Read(port, Packets.Simple(Cmd.NandReadId), (ulong)id.Length, false, false,
                    (offset, buffer, count) => Buffer.BlockCopy(buffer, 0, id, (int)offset, count),
                    null, Log, ct);
            }
            finally
            {
                Drain(port);
            }

            return id;
        }, cancellationToken);

    public Task EraseChipAsync(ulong address, ulong length, CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            try
            {
                NandoReader.Read(port,
                    Packets.Erase(address, length, SkipBadBlocks, IncludeSpareArea, EnableHwEcc),
                    0, SkipBadBlocks, false, null, null, Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public Task<ulong> ReadChipAsync(DataSink sink, ulong address, ulong length, bool isReadLess,
        IProgress<ulong>? progress, CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            try
            {
                return NandoReader.Read(port,
                    Packets.Read(address, length, SkipBadBlocks, IncludeSpareArea, EnableHwEcc),
                    length, SkipBadBlocks, isReadLess,
                    (offset, buffer, count) =>
                    {
                        if (!sink(offset, buffer, count))
                        {
                            throw new OperationCanceledException("Read cancelled by the receiver.");
                        }
                    },
                    progress is null ? null : value => progress.Report(value),
                    Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public Task WriteChipAsync(DataSource source, ulong address, ulong length, uint pageSize,
        IProgress<ulong>? progress, CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            try
            {
                NandoWriter.Write(port,
                    Packets.WriteStart(address, length, SkipBadBlocks, IncludeSpareArea, EnableHwEcc),
                    Cmd.WriteData, Cmd.WriteEnd, length, pageSize,
                    (offset, page, count) => source(offset, page, count),
                    progress is null ? null : value => progress.Report(value),
                    Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public Task ReadBadBlocksAsync(IProgress<ulong>? progress, CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            try
            {
                NandoReader.Read(port, Packets.Simple(Cmd.ReadBadBlocks), 0, false, false,
                    null, progress is null ? null : value => progress.Report(value), Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public Task ConfChipAsync(ChipInfo chip, CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            try
            {
                var command = Packets.Conf(chip.Hal, chip.PageSize, chip.BlockSize, chip.TotalSize,
                    chip.SpareSize, chip.BadBlockMarkOffset, chip.GetHalConf());
                NandoReader.Read(port, command, 0, false, false, null, null, Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public Task FirmwareUpdateAsync(string path, IProgress<ulong>? percentProgress,
        CancellationToken cancellationToken = default) =>
        RunAsync(ct =>
        {
            var port = RequirePort();
            var size = (ulong)new FileInfo(path).Length;
            if (size != FirmwareImage.UpdateFileSize)
            {
                throw new NandoException(
                    $"Firmware image {path} size {size} is invalid, expected {FirmwareImage.UpdateFileSize}");
            }

            var active = ReadActiveImage(port, ct);
            if (active >= (ulong)FirmwareImage.Images.Length)
            {
                throw new NandoException("Wrong active firmware image reported by the programmer");
            }

            // The image which is not active right now is the one to update.
            var image = FirmwareImage.Images[(int)((active + 1) % (ulong)FirmwareImage.Images.Length)];
            using var file = File.OpenRead(path);
            try
            {
                NandoWriter.Write(port,
                    Packets.FirmwareUpdateStart(image.Address, image.Size),
                    Cmd.FwUpdateData, Cmd.FwUpdateEnd, image.Size, FirmwareImage.FlashPageSize,
                    (offset, page, count) =>
                    {
                        file.Position = (long)(image.Offset + offset);
                        if (file.Read(page, 0, count) != count)
                        {
                            throw new NandoException("Unexpected end of the firmware image file");
                        }
                    },
                    percentProgress is null
                        ? null
                        : value => percentProgress.Report(value * 100 / Math.Max(1UL, image.Size)),
                    Log, ct);
            }
            finally
            {
                Drain(port);
            }
        }, cancellationToken);

    public void Dispose()
    {
        Disconnect();
        _gate.Dispose();
    }

    private void ConnectCore(CancellationToken cancellationToken)
    {
        Disconnect();

        var port = NandoSerial.Open(PortName, BaudRate);
        try
        {
            var version = new byte[4];
            NandoReader.Read(port, Packets.Simple(Cmd.VersionGet), (ulong)version.Length, false, false,
                (offset, buffer, count) => Buffer.BlockCopy(buffer, 0, version, (int)offset, count),
                null, Log, cancellationToken);

            FirmwareVersion = new FwVersion(version[0], version[1],
                BinaryPrimitives.ReadUInt16LittleEndian(version.AsSpan(2)));

            Drain(port);
            _port = port;
        }
        catch
        {
            port.Dispose();
            throw;
        }
    }

    private static ulong ReadActiveImage(NandoSerial port, CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        try
        {
            NandoReader.Read(port, Packets.Simple(Cmd.ActiveImageGet), (ulong)buffer.Length, false, false,
                (offset, body, count) => Buffer.BlockCopy(body, 0, buffer, (int)offset, count),
                null, null, cancellationToken);
        }
        finally
        {
            Drain(port);
        }

        return buffer[0];
    }

    private NandoSerial RequirePort()
    {
        var port = _port;
        if (port is null || !port.IsOpen)
        {
            throw new NandoException("Programmer is not connected");
        }

        return port;
    }

    /// <summary>
    /// Discards the trailing status packet(s) of the finished command. The firmware
    /// answers every command with a status, but the read loop returns as soon as the
    /// requested amount of data has been received.
    /// </summary>
    private static void Drain(NandoSerial port)
    {
        var scratch = new byte[4096];
        try
        {
            var deadline = Environment.TickCount64 + 300;
            while (Environment.TickCount64 < deadline)
            {
                if (port.InQueue == 0)
                {
                    Thread.Sleep(10);
                    if (port.InQueue == 0) break;
                }

                if (port.ReadSome(scratch, 0, scratch.Length) == 0) break;
            }

            port.Purge();
        }
        catch (NandoException)
        {
            // Draining is best effort; a broken port is reported by the next operation.
        }
    }

    private async Task RunAsync(Action<CancellationToken> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(() => action(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<T> RunAsync<T>(Func<CancellationToken, T> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => action(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
