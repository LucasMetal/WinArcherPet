using System.Windows;
using WinArcherPet.Interop;

namespace WinArcherPet.Simulation;

public enum AnchorKind
{
    Screen,
    Desktop,
    Window
}

public enum AnchorStatus
{
    Alive,
    Lost,
    ShakenLoose
}

public readonly record struct TrackedWindowInfo(
    IntPtr Hwnd,
    NativeMethods.RECT Rect,
    int ZIndex);

public readonly record struct AnchorEvalResult(
    AnchorStatus Status,
    double TipX,
    double TipY,
    bool Moved,
    double DvX,
    double DvY,
    double Vx,
    double Vy,
    bool IsOccluded);

public sealed class WindowAnchor
{
    public AnchorKind Kind { get; private set; }
    public IntPtr Hwnd { get; private set; }
    public double ScreenX { get; private set; }
    public double ScreenY { get; private set; }
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public uint AnchorDpi { get; set; }

    public int LastLeft { get; set; }
    public int LastTop { get; set; }
    public bool HasMotionSample { get; set; }
    public double LastVelX { get; set; }
    public double LastVelY { get; set; }

    public int LastMoveDirX { get; set; }
    public double LastMoveSpeedX { get; set; }
    public double TimeSinceMoveX { get; set; }

    public int LastMoveDirY { get; set; }
    public double LastMoveSpeedY { get; set; }
    public double TimeSinceMoveY { get; set; }

    public double ShakeEnergy { get; set; }
    public double ShakeThreshold { get; set; } = 3.0;

    public static WindowAnchor ForScreen(Point px) => new()
    {
        Kind = AnchorKind.Screen,
        ScreenX = px.X,
        ScreenY = px.Y
    };

    public static WindowAnchor ForDesktop(Point px) => new()
    {
        Kind = AnchorKind.Desktop,
        ScreenX = px.X,
        ScreenY = px.Y
    };

    public static WindowAnchor ForWindow(
        IntPtr hwnd,
        double offsetX,
        double offsetY,
        int winLeft,
        int winTop,
        uint dpi,
        double shakeThreshold) => new()
    {
        Kind = AnchorKind.Window,
        Hwnd = hwnd,
        OffsetX = offsetX,
        OffsetY = offsetY,
        LastLeft = winLeft,
        LastTop = winTop,
        HasMotionSample = true,
        AnchorDpi = dpi > 0 ? dpi : 96u,
        ShakeThreshold = shakeThreshold
    };

    public void DetachToScreen(double currentTipX, double currentTipY)
    {
        Kind = AnchorKind.Screen;
        Hwnd = IntPtr.Zero;
        ScreenX = currentTipX;
        ScreenY = currentTipY;
        HasMotionSample = false;
        ShakeEnergy = 0.0;
    }
}

public sealed class WindowTracker
{
    private const int MaxWalkCount = 2048;
    private const double BaseShakeThreshold = 3.0;
    private const double ShakeDecayRate = 2.8;
    private const double TeleportDistancePx = 220.0;
    private const double ReversalMinSpeedPxPerSec = 250.0;
    private const double ReversalWindowSeconds = 0.25;

    private readonly uint _currentPid = (uint)Environment.ProcessId;
    private readonly List<TrackedWindowInfo> _zOrder = [];
    private readonly Dictionary<IntPtr, int> _zIndexByHwnd = [];
    private readonly char[] _classBuffer = new char[64];
    private readonly Random _rng = new();

    public void CaptureSnapshot()
    {
        _zOrder.Clear();
        _zIndexByHwnd.Clear();

        IntPtr hwnd = NativeMethods.GetTopWindow(IntPtr.Zero);
        int walked = 0;

        while (hwnd != IntPtr.Zero && walked < MaxWalkCount)
        {
            walked++;
            IntPtr current = hwnd;
            hwnd = NativeMethods.GetWindow(current, NativeMethods.GW_HWNDNEXT);

            if (!NativeMethods.IsWindowVisible(current) || NativeMethods.IsIconic(current))
            {
                continue;
            }

            NativeMethods.GetWindowThreadProcessId(current, out uint pid);
            if (pid == _currentPid)
            {
                continue;
            }

            if (NativeMethods.IsWindowCloaked(current))
            {
                continue;
            }

            long exStyle = NativeMethods.GetWindowLongPtr(current, NativeMethods.GWL_EXSTYLE).ToInt64();
            if ((exStyle & NativeMethods.WS_EX_TRANSPARENT) != 0)
            {
                continue;
            }

            if (NativeMethods.IsTransparentZeroAlphaLayered(current, exStyle))
            {
                continue;
            }

            if (!NativeMethods.TryGetVisibleWindowRect(current, out var rect) ||
                rect.Width <= 1 || rect.Height <= 1)
            {
                continue;
            }

            string className = NativeMethods.GetWindowClassName(current, _classBuffer);
            if (className is "Progman" or "WorkerW" or
                "EdgeUiInputTopWndClass" or "Shell_LightDismissOverlay" or "ForegroundStaging")
            {
                continue;
            }

            int zIndex = _zOrder.Count;
            _zOrder.Add(new TrackedWindowInfo(current, rect, zIndex));
            _zIndexByHwnd[current] = zIndex;
        }
    }

    public WindowAnchor CreateAnchorAtPoint(Point screenPx, bool stickToWindows)
    {
        if (!stickToWindows)
        {
            return WindowAnchor.ForScreen(screenPx);
        }

        for (int i = 0; i < _zOrder.Count; i++)
        {
            var win = _zOrder[i];
            if (screenPx.X >= win.Rect.Left && screenPx.X < win.Rect.Right &&
                screenPx.Y >= win.Rect.Top && screenPx.Y < win.Rect.Bottom)
            {
                double offsetX = screenPx.X - win.Rect.Left;
                double offsetY = screenPx.Y - win.Rect.Top;
                uint dpi = NativeMethods.SafeGetDpiForWindow(win.Hwnd);
                double shakeThreshold = BaseShakeThreshold * (0.85 + _rng.NextDouble() * 0.30);

                return WindowAnchor.ForWindow(
                    win.Hwnd,
                    offsetX,
                    offsetY,
                    win.Rect.Left,
                    win.Rect.Top,
                    dpi,
                    shakeThreshold);
            }
        }

        return WindowAnchor.ForDesktop(screenPx);
    }

    public AnchorEvalResult EvaluateAnchor(WindowAnchor anchor, double dt)
    {
        if (anchor.Kind == AnchorKind.Screen)
        {
            return new AnchorEvalResult(
                AnchorStatus.Alive,
                anchor.ScreenX,
                anchor.ScreenY,
                Moved: false,
                DvX: 0.0,
                DvY: 0.0,
                Vx: 0.0,
                Vy: 0.0,
                IsOccluded: false);
        }

        if (anchor.Kind == AnchorKind.Desktop)
        {
            bool covered = IsPointCoveredAbove(int.MaxValue, anchor.ScreenX, anchor.ScreenY);
            return new AnchorEvalResult(
                AnchorStatus.Alive,
                anchor.ScreenX,
                anchor.ScreenY,
                Moved: false,
                DvX: 0.0,
                DvY: 0.0,
                Vx: 0.0,
                Vy: 0.0,
                IsOccluded: covered);
        }

        if (!_zIndexByHwnd.TryGetValue(anchor.Hwnd, out int zIndex))
        {
            return new AnchorEvalResult(AnchorStatus.Lost, 0, 0, false, 0, 0, 0, 0, false);
        }

        var win = _zOrder[zIndex];

        uint currentDpi = NativeMethods.SafeGetDpiForWindow(anchor.Hwnd);
        if (currentDpi != anchor.AnchorDpi && anchor.AnchorDpi > 0)
        {
            double scale = (double)currentDpi / anchor.AnchorDpi;
            anchor.OffsetX *= scale;
            anchor.OffsetY *= scale;
            anchor.AnchorDpi = currentDpi;
        }

        if (anchor.OffsetX < 0.0 || anchor.OffsetY < 0.0 ||
            anchor.OffsetX >= win.Rect.Width || anchor.OffsetY >= win.Rect.Height)
        {
            return new AnchorEvalResult(AnchorStatus.Lost, 0, 0, false, 0, 0, 0, 0, false);
        }

        double tipX = win.Rect.Left + anchor.OffsetX;
        double tipY = win.Rect.Top + anchor.OffsetY;

        UpdateMotionAndShake(
            anchor,
            win.Rect.Left,
            win.Rect.Top,
            dt,
            out bool moved,
            out double dvX,
            out double dvY,
            out double vx,
            out double vy,
            out bool shakenLoose);

        bool isOccluded = IsPointCoveredAbove(zIndex, tipX, tipY);

        if (shakenLoose)
        {
            return new AnchorEvalResult(
                AnchorStatus.ShakenLoose,
                tipX,
                tipY,
                moved,
                dvX,
                dvY,
                vx,
                vy,
                isOccluded);
        }

        return new AnchorEvalResult(
            AnchorStatus.Alive,
            tipX,
            tipY,
            moved,
            dvX,
            dvY,
            vx,
            vy,
            isOccluded);
    }

    public static void UpdateMotionAndShake(
        WindowAnchor anchor,
        int left,
        int top,
        double dt,
        out bool moved,
        out double dvX,
        out double dvY,
        out double vx,
        out double vy,
        out bool shakenLoose)
    {
        if (!anchor.HasMotionSample)
        {
            anchor.LastLeft = left;
            anchor.LastTop = top;
            anchor.HasMotionSample = true;
            anchor.LastVelX = 0.0;
            anchor.LastVelY = 0.0;
            moved = false;
            dvX = 0.0;
            dvY = 0.0;
            vx = 0.0;
            vy = 0.0;
            shakenLoose = false;
            return;
        }

        double dx = left - anchor.LastLeft;
        double dy = top - anchor.LastTop;
        anchor.LastLeft = left;
        anchor.LastTop = top;

        moved = dx != 0.0 || dy != 0.0;
        double safeDt = Math.Max(dt, 1.0 / 240.0);
        vx = dx / safeDt;
        vy = dy / safeDt;

        anchor.ShakeEnergy *= Math.Exp(-ShakeDecayRate * Math.Max(dt, 0.0));

        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > TeleportDistancePx)
        {
            // Single-frame jump (e.g. Maximize / Aero Snap): crisp wobble, no shake-out.
            dvX = Math.Clamp(dx * 2.5, -500.0, 500.0);
            dvY = Math.Clamp(dy * 2.5, -500.0, 500.0);
            anchor.LastVelX = 0.0;
            anchor.LastVelY = 0.0;
            anchor.LastMoveDirX = 0;
            anchor.LastMoveSpeedX = 0.0;
            anchor.TimeSinceMoveX = 0.0;
            anchor.LastMoveDirY = 0;
            anchor.LastMoveSpeedY = 0.0;
            anchor.TimeSinceMoveY = 0.0;
            shakenLoose = false;
            return;
        }

        dvX = vx - anchor.LastVelX;
        dvY = vy - anchor.LastVelY;
        anchor.LastVelX = vx;
        anchor.LastVelY = vy;

        UpdateAxisReversal(
            vx,
            dt,
            ref anchor,
            isXAxis: true);
        UpdateAxisReversal(
            vy,
            dt,
            ref anchor,
            isXAxis: false);

        shakenLoose = anchor.ShakeEnergy >= anchor.ShakeThreshold;
    }

    private static void UpdateAxisReversal(double vel, double dt, ref WindowAnchor anchor, bool isXAxis)
    {
        int lastDir = isXAxis ? anchor.LastMoveDirX : anchor.LastMoveDirY;
        double lastSpeed = isXAxis ? anchor.LastMoveSpeedX : anchor.LastMoveSpeedY;
        double timeSince = isXAxis ? anchor.TimeSinceMoveX : anchor.TimeSinceMoveY;

        double absVel = Math.Abs(vel);
        if (absVel > ReversalMinSpeedPxPerSec)
        {
            int dir = vel > 0.0 ? 1 : -1;
            if (lastDir != 0 && dir != lastDir && timeSince < ReversalWindowSeconds)
            {
                anchor.ShakeEnergy += Math.Min(1.5, (absVel + lastSpeed) / 1400.0);
                lastSpeed = absVel;
            }
            else
            {
                lastSpeed = Math.Max(lastSpeed, absVel);
            }

            lastDir = dir;
            timeSince = 0.0;
        }
        else
        {
            timeSince += Math.Max(dt, 0.0);
            if (timeSince >= ReversalWindowSeconds)
            {
                lastDir = 0;
                lastSpeed = 0.0;
            }
        }

        if (isXAxis)
        {
            anchor.LastMoveDirX = lastDir;
            anchor.LastMoveSpeedX = lastSpeed;
            anchor.TimeSinceMoveX = timeSince;
        }
        else
        {
            anchor.LastMoveDirY = lastDir;
            anchor.LastMoveSpeedY = lastSpeed;
            anchor.TimeSinceMoveY = timeSince;
        }
    }

    private bool IsPointCoveredAbove(int maxExclusiveZIndex, double x, double y)
    {
        int limit = Math.Min(maxExclusiveZIndex, _zOrder.Count);
        for (int i = 0; i < limit; i++)
        {
            var r = _zOrder[i].Rect;
            if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom)
            {
                return true;
            }
        }

        return false;
    }
}
