using System.Runtime.InteropServices;
using static SpenTablet.Server.Input.NativeMethods;

namespace SpenTablet.Server.Input;

public sealed class PenInjector : IDisposable
{
    private IntPtr _device;
    private uint _pointerId = 1;
    private uint _frameId = 1;
    private bool _hasPenDown;
    private bool _inRange;

    public bool IsInitialized => _device != IntPtr.Zero;
    public string? LastError { get; private set; }

    public bool Initialize()
    {
        if (IsInitialized) return true;
        _device = CreateSyntheticPointerDevice(POINTER_INPUT_TYPE.PT_PEN, 1, POINTER_FEEDBACK_INDIRECT);
        if (_device == IntPtr.Zero)
        {
            LastError = $"CreateSyntheticPointerDevice failed: {Marshal.GetLastWin32Error()}";
            return false;
        }
        LastError = null;
        return true;
    }

    public bool Inject(Protocol.PenEvent ev, Screen targetScreen)
    {
        if (!IsInitialized && !Initialize()) return false;

        var bounds = targetScreen.Bounds;
        int x = bounds.Left + (int)Math.Round(ev.X * Math.Max(0, bounds.Width - 1));
        int y = bounds.Top + (int)Math.Round(ev.Y * Math.Max(0, bounds.Height - 1));

        var flags = POINTER_FLAGS.NONE;
        var penFlags = PEN_FLAGS.NONE;
        var penMask = PEN_MASK.PRESSURE | PEN_MASK.TILT_X | PEN_MASK.TILT_Y;

        bool contact = ev.InContact && ev.Pressure >= 0f && ev.Type != Protocol.PenEventType.Hover && ev.Type != Protocol.PenEventType.OutOfRange && ev.Type != Protocol.PenEventType.Up ? true : ev.InContact;
        bool inRange = ev.InRange || ev.Type != Protocol.PenEventType.OutOfRange;

        if (!inRange)
        {
            // Leaving range: if pen was down, send UP first.
            if (_hasPenDown)
            {
                Send(x, y, POINTER_FLAGS.UP | POINTER_FLAGS.INRANGE, penFlags, penMask, 0, ev.TiltX, ev.TiltY);
                _hasPenDown = false;
            }
            // Send update with no INRANGE to indicate hover exit.
            bool ok = Send(x, y, POINTER_FLAGS.UPDATE, penFlags, penMask, 0, ev.TiltX, ev.TiltY);
            _inRange = false;
            return ok;
        }

        flags |= POINTER_FLAGS.INRANGE;
        if (_hasPenDown || contact)
            flags |= POINTER_FLAGS.PRIMARY;

        if (ev.BarrelButton) penFlags |= PEN_FLAGS.BARREL;
        if (ev.Eraser)
        {
            penFlags |= PEN_FLAGS.ERASER;
            penFlags |= PEN_FLAGS.INVERTED;
        }

        uint pressure = (uint)Math.Clamp((int)Math.Round(ev.Pressure * 1024f), 0, 1024);

        if (contact)
        {
            flags |= POINTER_FLAGS.INCONTACT;
            if (!_hasPenDown)
            {
                flags |= POINTER_FLAGS.DOWN;
                _hasPenDown = true;
            }
            else
            {
                flags |= POINTER_FLAGS.UPDATE;
            }
        }
        else
        {
            if (_hasPenDown)
            {
                flags |= POINTER_FLAGS.UP;
                _hasPenDown = false;
            }
            else
            {
                flags |= POINTER_FLAGS.UPDATE;
            }
        }

        _inRange = true;
        return Send(x, y, flags, penFlags, penMask, pressure, ev.TiltX, ev.TiltY);
    }

    public void ReleaseAll(Screen? screen = null)
    {
        if (!IsInitialized) return;
        POINT p;
        if (screen != null)
        {
            p = new POINT { X = screen.Bounds.Left + screen.Bounds.Width / 2, Y = screen.Bounds.Top + screen.Bounds.Height / 2 };
        }
        else
        {
            GetCursorPos(out p);
        }

        if (_hasPenDown)
        {
            Send(p.X, p.Y, POINTER_FLAGS.UP | POINTER_FLAGS.INRANGE, PEN_FLAGS.NONE, PEN_MASK.PRESSURE, 0, 0, 0);
            _hasPenDown = false;
        }
        if (_inRange)
        {
            Send(p.X, p.Y, POINTER_FLAGS.UPDATE, PEN_FLAGS.NONE, PEN_MASK.PRESSURE, 0, 0, 0);
            _inRange = false;
        }
    }

    private bool Send(int x, int y, POINTER_FLAGS flags, PEN_FLAGS penFlags, PEN_MASK penMask, uint pressure, float tiltX, float tiltY)
    {
        var info = new PEN_POINTER_TYPE_INFO
        {
            type = POINTER_INPUT_TYPE.PT_PEN,
            penInfo = new POINTER_PEN_INFO
            {
                pointerInfo = new POINTER_INFO
                {
                    pointerType = POINTER_INPUT_TYPE.PT_PEN,
                    pointerId = _pointerId,
                    frameId = _frameId++,
                    pointerFlags = flags,
                    sourceDevice = IntPtr.Zero,
                    hwndTarget = IntPtr.Zero,
                    ptPixelLocation = new POINT { X = x, Y = y },
                    ptHimetricLocation = new POINT { X = 0, Y = 0 },
                    ptPixelLocationRaw = new POINT { X = x, Y = y },
                    ptHimetricLocationRaw = new POINT { X = 0, Y = 0 },
                    dwTime = 0,
                    historyCount = 0,
                    inputData = 0,
                    dwKeyStates = 0,
                    PerformanceCount = 0,
                    ButtonChangeType = 0
                },
                penFlags = penFlags,
                penMask = penMask,
                pressure = pressure,
                rotation = 0,
                tiltX = (int)Math.Clamp(Math.Round(tiltX), -90, 90),
                tiltY = (int)Math.Clamp(Math.Round(tiltY), -90, 90)
            }
        };

        bool ok = InjectSyntheticPointerInput(_device, new[] { info }, 1);
        if (!ok)
        {
            LastError = $"InjectSyntheticPointerInput failed: {Marshal.GetLastWin32Error()} (flags={flags})";
        }
        return ok;
    }

    public void Dispose()
    {
        try { ReleaseAll(); } catch { }
        if (_device != IntPtr.Zero)
        {
            DestroySyntheticPointerDevice(_device);
            _device = IntPtr.Zero;
        }
    }
}
