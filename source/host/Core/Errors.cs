namespace NandoPro.Core;

/// <summary>Errors reported by the programmer firmware (see err.cpp of the Qt version).</summary>
public sealed class NandoException : Exception
{
    public int Code { get; }

    public NandoException(int code) : base(ErrCode.ToText(code)) => Code = code;

    public NandoException(string message) : base(message) => Code = ErrCode.InternalError;

    public NandoException(string message, Exception inner) : base(message, inner) => Code = ErrCode.InternalError;
}

public static class ErrCode
{
    public const int InternalError = -1;
    public const int AddressExceeded = -100;
    public const int AddressInvalid = -101;
    public const int AddressNotAligned = -102;
    public const int WriteFailed = -103;
    public const int ReadFailed = -104;
    public const int EraseFailed = -105;
    public const int NotConfigured = -106;
    public const int WrongDataSize = -107;
    public const int InvalidCommand = -108;
    public const int BufferOverflow = -109;
    public const int NotPageAligned = -110;
    public const int LengthExceeded = -111;
    public const int WrongDataLength = -112;
    public const int BadBlockTableOverflow = -113;

    public static string ToText(int code) => code switch
    {
        InternalError => "Internal error",
        AddressExceeded => "Operation address exceeded chip size",
        AddressInvalid => "Operation address is invalid",
        AddressNotAligned => "Operation address is not aligned to page/block size",
        WriteFailed => "Failed to write chip",
        ReadFailed => "Failed to read chip",
        EraseFailed => "Failed to erase chip",
        NotConfigured => "Programmer is not configured with chip parameters",
        WrongDataSize => "Data size in command is wrong",
        InvalidCommand => "Invalid command",
        BufferOverflow => "Buffer overflow",
        NotPageAligned => "Data length is not page aligned",
        LengthExceeded => "Data length exceeded chip size",
        WrongDataLength => "Wrong data length",
        BadBlockTableOverflow =>
            "Bad block table overflow. Probably some pins of chip are not connected to the programmer",
        _ => "Unknown error"
    };
}
