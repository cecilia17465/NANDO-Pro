namespace NandoPro.Core;

/// <summary>
/// Synchronous implementation of the read operation, mirroring reader.cpp of the
/// Qt version. Data is streamed to the caller instead of being accumulated in a
/// buffer, which keeps memory usage flat for multi-hundred-megabyte chips.
/// </summary>
public static class NandoReader
{
    public const int NotifyLimit = 131072;
    public const int ReadTimeoutMs = 10000;

    /// <summary>
    /// Sends the read command and pumps packets until the requested amount of data
    /// has been transferred. Returns the number of bytes delivered to <paramref name="onData"/>.
    /// </summary>
    public static ulong Read(
        NandoSerial port,
        byte[] startCommand,
        ulong expectedLength,
        bool skipBadBlocks,
        bool isReadLess,
        Action<ulong, byte[], int>? onData,
        Action<ulong>? onProgress,
        Action<string>? onLog,
        CancellationToken cancellationToken)
    {
        port.Purge();
        port.Write(startCommand);

        ulong readOffset = 0;
        ulong bytesRead = 0;
        ulong bytesReadNotified = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = port.ReadPacket(ReadTimeoutMs, cancellationToken);

            if (packet.IsData)
            {
                var size = packet.Body.Length;
                if (size == 0)
                {
                    throw new NandoException("Data size in response is zero");
                }

                if (expectedLength == 0 || readOffset + (ulong)size > expectedLength)
                {
                    throw new NandoException("Read buffer overflow");
                }

                onData?.Invoke(readOffset, packet.Body, size);
                readOffset += (ulong)size;
                bytesRead += (ulong)size;
            }
            else
            {
                switch (packet.Info)
                {
                    case Cmd.StatusOk:
                        if (expectedLength == 0) bytesRead = 1;
                        break;

                    case Cmd.StatusError:
                        // The firmware sends the negated error code (np_send_error(-ret)).
                        throw new NandoException(-(int)packet.Body[0]);

                    case Cmd.StatusBadBlock:
                    case Cmd.StatusBbSkip:
                    {
                        var address = BitConverter.ToUInt64(packet.Body, 0);
                        var size = BitConverter.ToUInt32(packet.Body, 8);
                        var prefix = packet.Info == Cmd.StatusBadBlock ? "Bad block" : "Skipped bad block";
                        onLog?.Invoke($"{prefix} at 0x{address:x8} size 0x{size:x8}");
                        onProgress?.Invoke(address + size);

                        if (expectedLength != 0 && skipBadBlocks && isReadLess)
                        {
                            bytesRead = Math.Min(expectedLength, bytesRead + size);
                        }

                        break;
                    }

                    case Cmd.StatusProgress:
                        onProgress?.Invoke(BitConverter.ToUInt64(packet.Body, 0));
                        break;

                    default:
                        throw new NandoException($"Unexpected status code 0x{packet.Info:x2}");
                }
            }

            if (bytesRead >= bytesReadNotified + NotifyLimit)
            {
                bytesReadNotified = bytesRead;
                onProgress?.Invoke(bytesRead);
            }

            if (bytesRead == 0 || (expectedLength != 0 && expectedLength != bytesRead))
            {
                continue;
            }

            return readOffset;
        }
    }
}
