using System.Windows;
using System.Windows.Media;
using WinArcherPet.Characters;
using WinArcherPet.Interop;
using WinArcherPet.Windows;

namespace WinArcherPet.Simulation;

public readonly record struct BallisticShot(
    Point Start,
    Point Target,
    double Vx,
    double Vy,
    double Gravity,
    double Duration);

public sealed class ArrowEngine : IDisposable
{
    public const double WobbleDurationSeconds = 0.65;
    private const double ImpactBurstDurationSeconds = 0.22;
    private const double FallGravityPxPerSec2 = 1650.0;
    private const double MaxFallDurationSeconds = 5.0;
    private const double PopSoundCooldownSeconds = 0.06;

    private const double WobbleStiffness = 1462.0;
    private const double WobbleDamping = 8.4;
    private const double ImpactWobbleVelocityDegPerSec = 760.0;
    private const double MaxWobbleAngleDeg = 28.0;
    private const double WobbleSubStepSeconds = 1.0 / 120.0;

    private sealed class FlyingArrow
    {
        public required ArrowWindow Window { get; init; }
        public required IProjectileVisual Projectile { get; init; }
        public required RotateTransform Rotate { get; init; }
        public required BallisticShot Shot { get; init; }
        public double Elapsed { get; set; }
    }

    private sealed class StuckArrow
    {
        public required ArrowWindow Window { get; init; }
        public required IProjectileVisual Projectile { get; init; }
        public required RotateTransform Rotate { get; init; }
        public required WindowAnchor Anchor { get; init; }
        public required double BaseAngleDeg { get; init; }
        public double TipX { get; set; }
        public double TipY { get; set; }
        public double Age { get; set; }
        public double WobbleAngle { get; set; }
        public double WobbleVelocity { get; set; }
        public bool WobbleSettled { get; set; }
        public bool BurstFinished { get; set; }
        public bool IsHidden { get; set; }
    }

    private sealed class FallingArrow
    {
        public required ArrowWindow Window { get; init; }
        public required RotateTransform Rotate { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double AngleDeg { get; set; }
        public double AngularVelocityDeg { get; set; }
        public double Elapsed { get; set; }
    }

    private readonly Stack<ArrowWindow> _pool = new();
    private readonly List<FlyingArrow> _flying = [];
    private readonly List<StuckArrow> _stuck = [];
    private readonly List<FallingArrow> _falling = [];
    private readonly WindowTracker _windowTracker = new();
    private readonly Random _rng = new();

    private double _popSoundCooldown;
    private bool _isUpdating;
    private bool _disposed;

    public bool StickToWindows { get; private set; } = true;
    public int MaxStuckArrows { get; private set; } = 20;
    public double StickHoldSeconds { get; set; } = 30.0; // <= 0 means Forever

    public event Action? OnArrowStick;
    public event Action? OnArrowPop;

    public int FlyingCount => _flying.Count;
    public int StuckCount => _stuck.Count;
    public int FallingCount => _falling.Count;

    public static BallisticShot ComputeBallisticShot(Point startPx, Point targetPx)
    {
        double dx = targetPx.X - startPx.X;
        double dy = targetPx.Y - startPx.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        double duration = Math.Clamp(dist / 2200.0, 0.12, 0.85);
        double gravity = Math.Clamp(dist * 1.4, 300.0, 1400.0);

        double vx = dx / duration;
        double vy = (dy - 0.5 * gravity * duration * duration) / duration;

        return new BallisticShot(startPx, targetPx, vx, vy, gravity, duration);
    }

    public static double ComputeWobbleAngleDeg(double stuckAge)
    {
        if (stuckAge < 0.0 || stuckAge >= WobbleDurationSeconds)
        {
            return 0.0;
        }

        return 20.0 * Math.Exp(-4.2 * stuckAge) * Math.Sin(38.0 * stuckAge);
    }

    public static double ComputeWobbleImpulseDegPerSec(double baseAngleDeg, double dvX, double dvY)
    {
        // Floor each axis contribution so near-horizontal arrows still react visibly to sideways drags
        // (signs stay physically consistent: tail lags opposite to the window's acceleration).
        const double MinAxisFactor = 0.55;
        double rad = baseAngleDeg * Math.PI / 180.0;
        double sin = Math.Sin(rad);
        double cos = Math.Cos(rad);
        double effSin = (sin >= 0.0 ? 1.0 : -1.0) * Math.Max(Math.Abs(sin), MinAxisFactor);
        double effCos = (cos >= 0.0 ? 1.0 : -1.0) * Math.Max(Math.Abs(cos), MinAxisFactor);
        double dvEff = -dvX * effSin + dvY * effCos;
        return Math.Clamp(dvEff * 1.15, -760.0, 760.0);
    }

    public static void StepWobbleSpring(
        ref double angleDeg,
        ref double velDegPerSec,
        double dt,
        out bool settled)
    {
        double remaining = Math.Max(0.0, dt);
        while (remaining > 0.0)
        {
            double step = Math.Min(remaining, WobbleSubStepSeconds);
            double accel = -WobbleStiffness * angleDeg - WobbleDamping * velDegPerSec;
            velDegPerSec += accel * step;
            angleDeg += velDegPerSec * step;

            if (angleDeg > MaxWobbleAngleDeg)
            {
                angleDeg = MaxWobbleAngleDeg;
                if (velDegPerSec > 0.0) velDegPerSec *= -0.25;
            }
            else if (angleDeg < -MaxWobbleAngleDeg)
            {
                angleDeg = -MaxWobbleAngleDeg;
                if (velDegPerSec < 0.0) velDegPerSec *= -0.25;
            }

            remaining -= step;
        }

        if (Math.Abs(angleDeg) < 0.04 && Math.Abs(velDegPerSec) < 0.5)
        {
            angleDeg = 0.0;
            velDegPerSec = 0.0;
            settled = true;
        }
        else
        {
            settled = false;
        }
    }

    public void SetStickToWindows(bool enabled)
    {
        StickToWindows = enabled;
        if (enabled || _disposed)
        {
            return;
        }

        for (int i = 0; i < _stuck.Count; i++)
        {
            var stuck = _stuck[i];
            stuck.Anchor.DetachToScreen(stuck.TipX, stuck.TipY);
            if (stuck.IsHidden)
            {
                stuck.IsHidden = false;
                stuck.Window.SetVisualVisible(true);
                stuck.Window.MoveTipToScreenPx(stuck.TipX, stuck.TipY);
            }
        }
    }

    public void SetMaxStuckArrows(int max)
    {
        MaxStuckArrows = Math.Max(1, max);
        if (_disposed)
        {
            return;
        }

        EnforceMaxStuckLimit();
    }

    public void SpawnArrow(Point startPx, Point targetPx, IProjectileVisual projectile)
    {
        if (_disposed)
        {
            return;
        }

        var shot = ComputeBallisticShot(startPx, targetPx);
        var rotate = new RotateTransform(Math.Atan2(shot.Vy, shot.Vx) * 180.0 / Math.PI);

        projectile.SetEmbedded(false);

        ArrowWindow? window = null;
        while (_pool.Count > 0)
        {
            var candidate = _pool.Pop();
            if (!ArrowWindow.SuppressDpiChange && candidate.HasSkippedDpiChange)
            {
                try
                {
                    candidate.Close();
                }
                catch
                {
                    // Ignore close failures when retiring stale-DPI pooled windows.
                }
                continue;
            }

            window = candidate;
            break;
        }

        if (window is not null)
        {
            window.HideScreenCrack();
            window.HideImpactBurst();
            window.AttachProjectile(projectile, rotate);
            window.Opacity = 1.0;
            window.MoveTipToScreenPx(startPx.X, startPx.Y);
            window.SetVisualVisible(true);
            // Move a second time once visible on the target monitor so DPI-adjusted dimensions are exact.
            window.MoveTipToScreenPx(startPx.X, startPx.Y);
        }
        else
        {
            window = new ArrowWindow
            {
                Opacity = 1.0
            };
            window.HideScreenCrack();
            window.HideImpactBurst();
            window.AttachProjectile(projectile, rotate);
            window.SetInitialTipScreenPx(startPx.X, startPx.Y);
            window.Show();
            // Move a second time once visible on the target monitor so DPI-adjusted dimensions are exact.
            window.MoveTipToScreenPx(startPx.X, startPx.Y);
        }

        _flying.Add(new FlyingArrow
        {
            Window = window,
            Projectile = projectile,
            Rotate = rotate,
            Shot = shot
        });
    }

    public void Update(double dt)
    {
        if (_disposed || _isUpdating)
        {
            return;
        }

        _isUpdating = true;
        try
        {
            if (_popSoundCooldown > 0.0)
            {
                _popSoundCooldown = Math.Max(0.0, _popSoundCooldown - dt);
            }

            bool needSnapshot = _stuck.Count > 0;
            if (!needSnapshot && StickToWindows)
            {
                for (int i = 0; i < _flying.Count; i++)
                {
                    if (_flying[i].Elapsed + dt >= _flying[i].Shot.Duration)
                    {
                        needSnapshot = true;
                        break;
                    }
                }
            }

            if (needSnapshot)
            {
                _windowTracker.CaptureSnapshot();
            }

            // 1. Update flying arrows
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                if (i >= _flying.Count)
                {
                    continue;
                }

                var arrow = _flying[i];
                arrow.Elapsed += dt;

                if (arrow.Elapsed >= arrow.Shot.Duration)
                {
                    _flying.RemoveAt(i);

                    double impactT = arrow.Shot.Duration;
                    double impactVx = arrow.Shot.Vx;
                    double impactVy = arrow.Shot.Vy + arrow.Shot.Gravity * impactT;
                    double impactAngleDeg = Math.Atan2(impactVy, impactVx) * 180.0 / Math.PI;

                    var anchor = _windowTracker.CreateAnchorAtPoint(arrow.Shot.Target, StickToWindows);

                    arrow.Projectile.SetEmbedded(true);
                    arrow.Rotate.Angle = impactAngleDeg;
                    arrow.Window.MoveTipToScreenPx(arrow.Shot.Target.X, arrow.Shot.Target.Y);
                    arrow.Window.ShowScreenCrack(impactAngleDeg);
                    arrow.Window.ShowImpactBurst(impactAngleDeg);

                    _stuck.Add(new StuckArrow
                    {
                        Window = arrow.Window,
                        Projectile = arrow.Projectile,
                        Rotate = arrow.Rotate,
                        Anchor = anchor,
                        BaseAngleDeg = impactAngleDeg,
                        TipX = arrow.Shot.Target.X,
                        TipY = arrow.Shot.Target.Y,
                        WobbleAngle = 0.0,
                        WobbleVelocity = ImpactWobbleVelocityDegPerSec,
                        WobbleSettled = false
                    });

                    EnforceMaxStuckLimit();
                    OnArrowStick?.Invoke();
                    continue;
                }

                double t = arrow.Elapsed;
                double x = arrow.Shot.Start.X + arrow.Shot.Vx * t;
                double y = arrow.Shot.Start.Y + arrow.Shot.Vy * t + 0.5 * arrow.Shot.Gravity * t * t;
                double vyNow = arrow.Shot.Vy + arrow.Shot.Gravity * t;

                arrow.Rotate.Angle = Math.Atan2(vyNow, arrow.Shot.Vx) * 180.0 / Math.PI;
                arrow.Window.MoveTipToScreenPx(x, y);
            }

            // 2. Update stuck arrows (burst -> anchor tracking / occlusion -> spring wobble -> expiry)
            for (int i = _stuck.Count - 1; i >= 0; i--)
            {
                if (i >= _stuck.Count)
                {
                    continue;
                }

                var stuck = _stuck[i];
                stuck.Age += dt;

                if (!stuck.BurstFinished)
                {
                    if (stuck.Age >= ImpactBurstDurationSeconds)
                    {
                        stuck.Window.HideImpactBurst();
                        stuck.BurstFinished = true;
                    }
                    else
                    {
                        stuck.Window.UpdateImpactBurst(stuck.Age / ImpactBurstDurationSeconds);
                    }
                }

                var eval = _windowTracker.EvaluateAnchor(stuck.Anchor, dt);
                if (eval.Status is AnchorStatus.Lost or AnchorStatus.ShakenLoose)
                {
                    _stuck.RemoveAt(i);
                    double extraVx = eval.Status == AnchorStatus.ShakenLoose ? eval.Vx : 0.0;
                    double extraVy = eval.Status == AnchorStatus.ShakenLoose ? eval.Vy : 0.0;
                    PopLooseOrRecycle(stuck, extraVx, extraVy, playSound: true);
                    continue;
                }

                if (eval.IsOccluded != stuck.IsHidden)
                {
                    stuck.IsHidden = eval.IsOccluded;
                    stuck.Window.SetVisualVisible(!eval.IsOccluded);
                    if (!eval.IsOccluded)
                    {
                        stuck.Window.MoveTipToScreenPx(eval.TipX, eval.TipY);
                    }
                }

                stuck.TipX = eval.TipX;
                stuck.TipY = eval.TipY;

                if (eval.Moved && !stuck.IsHidden)
                {
                    stuck.Window.MoveTipToScreenPx(eval.TipX, eval.TipY);
                }

                if (eval.DvX != 0.0 || eval.DvY != 0.0)
                {
                    double kick = ComputeWobbleImpulseDegPerSec(stuck.BaseAngleDeg, eval.DvX, eval.DvY);
                    if (Math.Abs(kick) > 1.0)
                    {
                        stuck.WobbleVelocity += kick;
                        stuck.WobbleSettled = false;
                    }
                }

                if (!stuck.WobbleSettled)
                {
                    double angle = stuck.WobbleAngle;
                    double vel = stuck.WobbleVelocity;
                    StepWobbleSpring(ref angle, ref vel, dt, out bool settled);
                    stuck.WobbleAngle = angle;
                    stuck.WobbleVelocity = vel;
                    stuck.WobbleSettled = settled;
                    stuck.Rotate.Angle = stuck.BaseAngleDeg + stuck.WobbleAngle;
                }

                // Timed expiry counts normally even while hidden behind another window.
                if (StickHoldSeconds > 0.0 && stuck.Age >= StickHoldSeconds)
                {
                    _stuck.RemoveAt(i);
                    PopLooseOrRecycle(stuck, 0.0, 0.0, playSound: true);
                }
            }

            // 3. Update falling arrows
            if (_falling.Count > 0)
            {
                double virtualBottom = NativeMethods.GetVirtualScreenRectPx().Bottom + 120;
                for (int i = _falling.Count - 1; i >= 0; i--)
                {
                    if (i >= _falling.Count)
                    {
                        continue;
                    }

                    var fall = _falling[i];
                    fall.Elapsed += dt;
                    fall.Vy += FallGravityPxPerSec2 * dt;
                    fall.X += fall.Vx * dt;
                    fall.Y += fall.Vy * dt;
                    fall.AngleDeg += fall.AngularVelocityDeg * dt;

                    if (fall.Y > virtualBottom || fall.Elapsed > MaxFallDurationSeconds)
                    {
                        _falling.RemoveAt(i);
                        ReleaseWindow(fall.Window);
                    }
                    else
                    {
                        fall.Rotate.Angle = fall.AngleDeg;
                        fall.Window.MoveTipToScreenPx(fall.X, fall.Y);
                    }
                }
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    public void DropAllArrows()
    {
        while (_flying.Count > 0)
        {
            int last = _flying.Count - 1;
            var arrow = _flying[last];
            _flying.RemoveAt(last);
            ReleaseWindow(arrow.Window);
        }

        while (_stuck.Count > 0)
        {
            int last = _stuck.Count - 1;
            var stuck = _stuck[last];
            _stuck.RemoveAt(last);
            PopLooseOrRecycle(stuck, 0.0, 0.0, playSound: true);
        }
    }

    public void ClearAll()
    {
        while (_flying.Count > 0)
        {
            int last = _flying.Count - 1;
            var arrow = _flying[last];
            _flying.RemoveAt(last);
            ReleaseWindow(arrow.Window);
        }

        while (_stuck.Count > 0)
        {
            int last = _stuck.Count - 1;
            var stuck = _stuck[last];
            _stuck.RemoveAt(last);
            ReleaseWindow(stuck.Window);
        }

        while (_falling.Count > 0)
        {
            int last = _falling.Count - 1;
            var fall = _falling[last];
            _falling.RemoveAt(last);
            ReleaseWindow(fall.Window);
        }
    }

    private void EnforceMaxStuckLimit()
    {
        while (_stuck.Count > MaxStuckArrows)
        {
            var oldest = _stuck[0];
            _stuck.RemoveAt(0);
            PopLooseOrRecycle(oldest, 0.0, 0.0, playSound: true);
        }
    }

    private void PopLooseOrRecycle(StuckArrow stuck, double extraVx, double extraVy, bool playSound)
    {
        if (stuck.IsHidden)
        {
            ReleaseWindow(stuck.Window);
            return;
        }

        stuck.Window.HideScreenCrack();
        stuck.Window.HideImpactBurst();
        stuck.Projectile.SetEmbedded(false);
        stuck.Window.Opacity = 1.0;

        double backRad = (stuck.BaseAngleDeg + 180.0) * Math.PI / 180.0;
        double popSpeed = 75.0 + _rng.NextDouble() * 65.0;
        double driftX = (_rng.NextDouble() * 90.0) - 45.0;
        double hopY = -(95.0 + _rng.NextDouble() * 75.0);

        double vx = Math.Cos(backRad) * popSpeed + driftX + Math.Clamp(extraVx * 0.35, -450.0, 450.0);
        double vy = Math.Sin(backRad) * popSpeed + hopY + Math.Clamp(extraVy * 0.35, -350.0, 250.0);
        double spinMag = 140.0 + _rng.NextDouble() * 140.0;
        double spinSign = _rng.Next(2) == 0 ? -1.0 : 1.0;

        _falling.Add(new FallingArrow
        {
            Window = stuck.Window,
            Rotate = stuck.Rotate,
            X = stuck.TipX,
            Y = stuck.TipY,
            Vx = vx,
            Vy = vy,
            AngleDeg = stuck.BaseAngleDeg + stuck.WobbleAngle,
            AngularVelocityDeg = spinMag * spinSign
        });

        if (playSound && _popSoundCooldown <= 0.0)
        {
            _popSoundCooldown = PopSoundCooldownSeconds;
            OnArrowPop?.Invoke();
        }
    }

    private void ReleaseWindow(ArrowWindow window)
    {
        window.ResetForPool();
        _pool.Push(window);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ClearAll();

        while (_pool.Count > 0)
        {
            var window = _pool.Pop();
            try
            {
                window.Close();
            }
            catch
            {
                // Ignore close failures during shutdown.
            }
        }
    }
}
