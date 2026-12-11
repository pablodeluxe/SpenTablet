using System.Buffers.Binary;

namespace SpenTablet.Server.Protocol;

public static class PacketParser
{
    public const int HelloSize = 16;
    public const int EventSize = 28;
    public static ReadOnlySpan<byte> Magic => "SPT0"u8;

    public static bool TryReadHello(ReadOnlySpan<byte> buffer, out HelloPacket hello)
    {
        hello = default;
        if (buffer.Length < HelloSize) return false;
        if (!buffer.Slice(0, 4).SequenceEqual(Magic)) return false;
        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(4, 2));
        ushort maxX = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(6, 2));
        ushort maxY = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(8, 2));
        ushort caps = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(10, 2));
        hello = new HelloPacket(version, maxX, maxY, caps);
        return true;
    }

    public static bool TryReadEvent(ReadOnlySpan<byte> buffer, out PenEvent ev)
    {
        ev = default;
        if (buffer.Length < EventSize) return false;
        var type = (PenEventType)buffer[0];
        var flags = (PenEventFlags)buffer[1];
        ushort seq = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice(2, 2));
        uint ts = BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice(4, 4));
        float x = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(8, 4));
        float y = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(12, 4));
        float pressure = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(16, 4));
        float tiltX = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(20, 4));
        float tiltY = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(24, 4));

        x = Math.Clamp(x, 0f, 1f);
        y = Math.Clamp(y, 0f, 1f);
        pressure = Math.Clamp(pressure, 0f, 1f);
        tiltX = Math.Clamp(tiltX, -90f, 90f);
        tiltY = Math.Clamp(tiltY, -90f, 90f);

        ev = new PenEvent(type, flags, seq, ts, x, y, pressure, tiltX, tiltY);
        return true;
    }
}

public readonly record struct HelloPacket(ushort Version, ushort MaxX, ushort MaxY, ushort Capabilities);
