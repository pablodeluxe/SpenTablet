namespace SpenTablet.Server.Protocol;

public enum PenEventType : byte
{
    Hover = 1,
    Down = 2,
    Move = 3,
    Up = 4,
    Button = 5,
    OutOfRange = 6
}

[Flags]
public enum PenEventFlags : byte
{
    None = 0,
    InContact = 1 << 0,
    InRange = 1 << 1,
    BarrelButton = 1 << 2,
    Eraser = 1 << 3,
    Primary = 1 << 4
}

public readonly record struct PenEvent(
    PenEventType Type,
    PenEventFlags Flags,
    ushort Sequence,
    uint TimestampMs,
    float X,
    float Y,
    float Pressure,
    float TiltX,
    float TiltY)
{
    public bool InContact => (Flags & PenEventFlags.InContact) != 0;
    public bool InRange => (Flags & PenEventFlags.InRange) != 0;
    public bool BarrelButton => (Flags & PenEventFlags.BarrelButton) != 0;
    public bool Eraser => (Flags & PenEventFlags.Eraser) != 0;
}
