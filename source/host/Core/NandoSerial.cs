using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NandoPro.Core;

public readonly record struct SerialPortInfo(string Name, string Description)
{
    public override string ToString() =>
        string.IsNullOrEmpty(Description) ? Name : $"{Name}: {Description}";
}

/// <summary>
/// Serial port built directly on kernel32. The device link runs at 4 Mbaud, so the
/// class only exposes what the programmer protocol needs: write, exact reads with
/// timeouts, purge and packet decoding.
/// </summary>
public sealed class NandoSerial : IDisposable
{
    private const uint ReadPollTimeoutMs = 250;
    private const uint WriteTimeoutMs = 5000;

    private readonly SafeFileHandle _handle;
    private readonly byte[] _scratch = new byte[64 * 1024];

    private NandoSerial(SafeFileHandle handle, string portName)
    {
        _handle = handle;
        PortName = portName;
    }

    public string PortName { get; }

    public bool IsOpen => !_handle.IsInvalid && !_handle.IsClosed;

    public static NandoSerial Open(string portName, int baudRate)
    {
        var devicePath = portName.StartsWith(@"\\", StringComparison.Ordinal) ? portName : @"\\.\" + portName;
        var handle = Native.CreateFileW(devicePath, Native.GenericRead | Native.GenericWrite, 0,
            IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new NandoException($"Failed to open serial port {portName}: {new Win32Exception(error).Message}");
        }

        var port = new NandoSerial(handle, portName);
        try
        {
            port.Configure(baudRate);
            port.Purge();
            return port;
        }
        catch
        {
            port.Dispose();
            throw;
        }
    }

    private void Configure(int baudRate)
    {
        Native.SetupComm(_handle, 4096, 4096);

        var dcb = new Native.Dcb { DCBlength = Marshal.SizeOf<Native.Dcb>() };
        if (!Native.GetCommState(_handle, ref dcb))
        {
            throw new NandoException($"Failed to read serial port configuration: {LastError()}");
        }

        dcb.BaudRate = baudRate;
        dcb.ByteSize = 8;
        dcb.Parity = 0;   // NOPARITY
        dcb.StopBits = 0; // ONESTOPBIT
        // fBinary | DTR_CONTROL_ENABLE | RTS_CONTROL_ENABLE
        dcb.Flags = 0x0001u | (1u << 4) | (1u << 12);

        if (!Native.SetCommState(_handle, ref dcb))
        {
            throw new NandoException($"Failed to configure serial port: {LastError()}");
        }

        var timeouts = new Native.CommTimeouts
        {
            // Return as soon as any byte is available; wait at most ReadPollTimeoutMs otherwise.
            ReadIntervalTimeout = uint.MaxValue,
            ReadTotalTimeoutMultiplier = uint.MaxValue,
            ReadTotalTimeoutConstant = ReadPollTimeoutMs,
            WriteTotalTimeoutMultiplier = 0,
            WriteTotalTimeoutConstant = WriteTimeoutMs
        };

        if (!Native.SetCommTimeouts(_handle, ref timeouts))
        {
            throw new NandoException($"Failed to configure serial port timeouts: {LastError()}");
        }
    }

    private static string LastError() => new Win32Exception(Marshal.GetLastWin32Error()).Message;

    /// <summary>Number of bytes waiting in the driver input queue.</summary>
    public int InQueue
    {
        get
        {
            if (!IsOpen) return 0;
            return Native.ClearCommError(_handle, out _, out var status) ? (int)status.cbInQue : 0;
        }
    }

    public void Purge()
    {
        if (!IsOpen) return;
        Native.PurgeComm(_handle, Native.PurgeRxClear | Native.PurgeTxClear |
                                  Native.PurgeRxAbort | Native.PurgeTxAbort);
    }

    public void Write(byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var chunk = Math.Min(buffer.Length - offset, 64 * 1024);
            var data = new byte[chunk];
            Buffer.BlockCopy(buffer, offset, data, 0, chunk);
            if (!Native.WriteFile(_handle, data, (uint)chunk, out var written, IntPtr.Zero))
            {
                throw new NandoException($"Failed to write to {PortName}: {LastError()}");
            }

            if (written == 0) throw new NandoException($"Failed to write to {PortName}");
            offset += (int)written;
        }
    }

    /// <summary>Reads whatever is available, waiting at most one poll interval. Returns 0 on timeout.</summary>
    public int ReadSome(byte[] destination, int offset, int count)
    {
        var chunk = Math.Min(count, _scratch.Length);
        if (!Native.ReadFile(_handle, _scratch, (uint)chunk, out var read, IntPtr.Zero))
        {
            throw new NandoException($"Failed to read from {PortName}: {LastError()}");
        }

        if (read == 0) return 0;
        Buffer.BlockCopy(_scratch, 0, destination, offset, (int)read);
        return (int)read;
    }

    public void ReadExact(byte[] buffer, int offset, int count, int timeoutMs, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        while (count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = ReadSome(buffer, offset, count);
            if (read > 0)
            {
                offset += read;
                count -= read;
                continue;
            }

            if (stopwatch.ElapsedMilliseconds > timeoutMs)
            {
                throw new NandoException(
                    $"Timeout while reading from {PortName} (expected {count} more byte(s))");
            }
        }
    }

    public Packet ReadPacket(int timeoutMs, CancellationToken cancellationToken)
    {
        var header = new byte[2];
        ReadExact(header, 0, header.Length, timeoutMs, cancellationToken);

        int extra;
        if (header[0] == Cmd.RespData)
        {
            extra = header[1];
        }
        else if (header[0] == Cmd.RespStatus)
        {
            extra = header[1] switch
            {
                Cmd.StatusOk => 0,
                Cmd.StatusError or Cmd.StatusBadBlock or Cmd.StatusBbSkip or Cmd.StatusWriteAck => 12,
                Cmd.StatusProgress => 8,
                _ => throw new NandoException($"Unknown status code 0x{header[1]:x2}")
            };
        }
        else
        {
            throw new NandoException($"Unknown response code 0x{header[0]:x2}");
        }

        if (extra > 0)
        {
            var body = new byte[extra];
            ReadExact(body, 0, extra, timeoutMs, cancellationToken);
            return new Packet(header[0], header[1], body);
        }

        return new Packet(header[0], header[1], Array.Empty<byte>());
    }

    public void Dispose()
    {
        _handle.Dispose();
    }

    // ---------------------------------------------------------------- ports

    private static readonly Regex ComPattern = new(@"\((COM\d+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<SerialPortInfo> GetPorts()
    {
        var ports = new List<SerialPortInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var guid = Native.GuidDevClassPorts;
        var deviceInfoSet = Native.SetupDiGetClassDevsW(ref guid, null, IntPtr.Zero, Native.DigcfPresent);
        if (deviceInfoSet != IntPtr.Zero && deviceInfoSet != new IntPtr(-1))
        {
            try
            {
                var info = new Native.SpDevInfoData { cbSize = (uint)Marshal.SizeOf<Native.SpDevInfoData>() };
                for (uint index = 0; Native.SetupDiEnumDeviceInfo(deviceInfoSet, index, ref info); index++)
                {
                    var buffer = new char[512];
                    if (!Native.SetupDiGetDeviceRegistryPropertyW(deviceInfoSet, ref info,
                            Native.SpdrpFriendlyName, out _, buffer, (uint)buffer.Length * 2, out _))
                    {
                        continue;
                    }

                    var friendlyName = new string(buffer).TrimEnd('\0');
                    var match = ComPattern.Match(friendlyName);
                    if (!match.Success) continue;

                    var name = match.Groups[1].Value.ToUpperInvariant();
                    var description = friendlyName[..match.Index].Trim();
                    if (seen.Add(name)) ports.Add(new SerialPortInfo(name, description));
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }
        }

        if (ports.Count == 0)
        {
            // Fallback for systems where SetupAPI enumeration fails.
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (key != null)
            {
                foreach (var valueName in key.GetValueNames())
                {
                    if (key.GetValue(valueName) is not string portName) continue;
                    portName = portName.Trim();
                    if (!portName.StartsWith("COM", StringComparison.OrdinalIgnoreCase)) continue;
                    var name = portName.ToUpperInvariant();
                    if (seen.Add(name)) ports.Add(new SerialPortInfo(name, ""));
                }
            }
        }

        ports.Sort((a, b) => PortNumber(a.Name).CompareTo(PortNumber(b.Name)));
        return ports;
    }

    private static int PortNumber(string name) =>
        int.TryParse(name.AsSpan(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : int.MaxValue;
}
