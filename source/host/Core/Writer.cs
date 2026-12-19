namespace NandoPro.Core;

/// <summary>
/// Synchronous implementation of the write operation, mirroring writer.cpp of the
/// Qt version: the data is sent 62 bytes at a time and every page boundary is
/// acknowledged by the device with a WRITE_ACK carrying the number of accepted bytes.
/// </summary>
public static class NandoWriter
{
    public const int DataChunk = 62;
    public const int AckTimeoutMs = 10000;
    public const int StatusTimeoutMs = 10000;

    /// <summary>Fills <paramref name="count"/> bytes of <paramref name="page"/> from data at
    /// <paramref name="offset"/>. The remainder of the page is padded with 0xFF.</summary>
    public delegate void PageFiller(ulong offset, byte[] page, int count);

    public static void Write(
        NandoSerial port,
        byte[] startCommand,
        byte dataCommand,
        byte endCommand,
        ulong length,
        uint pageSize,
        PageFiller fillPage,
        Action<ulong>? onProgress,
        Action<string>? onLog,
        CancellationToken cancellationToken)
    {
        if (pageSize == 0)
        {
            throw new NandoException("Page size must not be zero");
        }

        port.Purge();
        port.Write(startCommand);
        WaitForStatusOk(port, "start", onLog, cancellationToken);

        var page = new byte[pageSize];
        ulong bytesAcked = 0;
        ulong bytesWritten = 0;
        ulong remaining = length;

        while (remaining > 0)
        {
            var pageLimit = bytesAcked + pageSize;
            var toFill = (int)Math.Min(remaining, pageSize);
            Array.Fill(page, (byte)0xFF);
            fillPage(bytesWritten, page, toFill);

            var offset = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var chunk = (int)Math.Min(remaining, DataChunk);
                var room = pageLimit - bytesWritten;
                if ((ulong)chunk > room) chunk = (int)room;
                if (chunk <= 0) break;

                // The device receives USB packets through a frame queue and
                // dispatches each packet as one command. Keep the command
                // header and its payload in a single write/USB transfer.
                var packet = new byte[2 + chunk];
                packet[0] = dataCommand;
                packet[1] = (byte)chunk;
                Buffer.BlockCopy(page, offset, packet, 2, chunk);
                port.Write(packet);

                offset += chunk;
                bytesWritten += (ulong)chunk;
                remaining -= (ulong)chunk;

                if (remaining == 0 || bytesWritten == pageLimit) break;
            }

            var ack = ReadAck(port, onLog, cancellationToken);
            if (ack != bytesWritten)
            {
                throw new NandoException($"Received wrong ack {ack}, expected {bytesWritten}");
            }

            bytesAcked = ack;
            onProgress?.Invoke(bytesAcked);
        }

        port.Write(new[] { endCommand });
        WaitForStatusOk(port, "end", onLog, cancellationToken);
    }

    private static void WaitForStatusOk(NandoSerial port, string stage, Action<string>? onLog,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = port.ReadPacket(StatusTimeoutMs, cancellationToken);
            if (!packet.IsStatus)
            {
                throw new NandoException($"Unexpected data response while waiting for status ({stage})");
            }

            switch (packet.Info)
            {
                case Cmd.StatusOk:
                    return;
                case Cmd.StatusError:
                    throw new NandoException(-(int)packet.Body[0]);
                case Cmd.StatusBadBlock:
                case Cmd.StatusBbSkip:
                    onLog?.Invoke($"Bad block notification while waiting for status ({stage})");
                    break;
                case Cmd.StatusProgress:
                    break;
                default:
                    throw new NandoException($"Unexpected status 0x{packet.Info:x2} while waiting for status");
            }
        }
    }

    private static ulong ReadAck(NandoSerial port, Action<string>? onLog, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = port.ReadPacket(AckTimeoutMs, cancellationToken);
            if (!packet.IsStatus)
            {
                throw new NandoException("Unexpected data response while waiting for write ack");
            }

            switch (packet.Info)
            {
                case Cmd.StatusWriteAck:
                    return BitConverter.ToUInt64(packet.Body, 0);
                case Cmd.StatusBadBlock:
                case Cmd.StatusBbSkip:
                    onLog?.Invoke("Bad block notification while waiting for write ack");
                    break;
                case Cmd.StatusProgress:
                    break;
                case Cmd.StatusError:
                    throw new NandoException(-(int)packet.Body[0]);
                default:
                    throw new NandoException($"Unexpected status 0x{packet.Info:x2} while waiting for write ack");
            }
        }
    }
}
