using System.Buffers.Binary;

namespace SoundcoreDesk.Core.Protocol;

/// <summary>
/// Soundcore framing:
///   outbound: 08 EE 00 00 00 | cmd(2) | length(2, little endian, includes checksum) | body | checksum
///   inbound : 09 FF 00 00 01 | cmd(2) | length(2, little endian, includes checksum) | body | checksum
/// The checksum is the 8-bit wrapping sum of every preceding byte.
/// </summary>
public static class Packet
{
    public static ReadOnlySpan<byte> OutboundHeader => [0x08, 0xEE, 0x00, 0x00, 0x00];
    public static ReadOnlySpan<byte> InboundHeader => [0x09, 0xFF, 0x00, 0x00, 0x01];

    public const int HeaderLength = 5;
    public const int CommandLength = 2;
    public const int LengthFieldSize = 2;
    public const int ChecksumLength = 1;
    public const int MinPacketLength = HeaderLength + CommandLength + LengthFieldSize + ChecksumLength;

    public static byte Checksum(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        foreach (var b in data)
        {
            sum = unchecked((byte)(sum + b));
        }
        return sum;
    }

    public static byte[] Build(SoundcoreCommand command, ReadOnlySpan<byte> body)
    {
        var total = HeaderLength + CommandLength + LengthFieldSize + body.Length + ChecksumLength;
        var buffer = new byte[total];
        OutboundHeader.CopyTo(buffer);
        buffer[5] = command.High;
        buffer[6] = command.Low;
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(7, 2), (ushort)total);
        body.CopyTo(buffer.AsSpan(9));
        buffer[^1] = Checksum(buffer.AsSpan(0, total - 1));
        return buffer;
    }

    /// <summary>
    /// Tries to read one packet from the start of <paramref name="buffer"/>.
    /// Returns false when more bytes are needed.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> buffer, out SoundcoreCommand command, out byte[] body, out int consumed, out string? error)
    {
        command = default;
        body = [];
        consumed = 0;
        error = null;

        if (buffer.Length < HeaderLength + CommandLength + LengthFieldSize)
        {
            return false;
        }

        var isInbound = buffer[..5].SequenceEqual(InboundHeader);
        if (!isInbound && !buffer[..5].SequenceEqual(OutboundHeader))
        {
            // Lost sync, skip a byte so the caller can resynchronise.
            consumed = 1;
            error = "bad header";
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(7, 2));
        if (length < MinPacketLength)
        {
            consumed = 1;
            error = "bad length";
            return false;
        }

        if (buffer.Length < length)
        {
            return false;
        }

        var expected = Checksum(buffer[..(length - 1)]);
        if (expected != buffer[length - 1])
        {
            consumed = 1;
            error = "bad checksum";
            return false;
        }

        command = new SoundcoreCommand(buffer[5], buffer[6]);
        var bodyLength = length - MinPacketLength;
        body = buffer.Slice(9, bodyLength).ToArray();
        consumed = length;
        return true;
    }

    public static string ToHex(ReadOnlySpan<byte> data) => Convert.ToHexString(data);
}
