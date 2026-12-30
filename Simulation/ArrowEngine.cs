using System.Windows;
using System.Windows.Media;
using WinArcherPet.Characters;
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
    private const int MaxStuckArrows = 18;
    public const double WobbleDurationSeconds = 0.65;
    private const double StickHoldSeconds = 6.0;
    private const double FadeDurationSeconds = 1.5;
    private const double ImpactBurstDurationSeconds = 0.22;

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
        public required RotateTransform Rotate { get; init; }
        public required double BaseAngleDeg { get; init; }
        public double Age { get; set; }
        public bool WobbleSettled { get; set; }
        public bool BurstFinished { get; set; }
        public bool ForceFade { get; set; }
        public double FadeAge { get; set; }
        public double LastOpacity { get; set; } = 1.0;
    }

    private readonly Stack<ArrowWindow> _pool = new();
    private readonly List<FlyingArrow> _flying = [];
    private readonly List<StuckArrow> _stuck = [];
    private bool _isUpdating;
    private bool _disposed;

    public event Action? OnArrowStick;

    public int FlyingCount => _flying.Count;
    public int StuckCount => _stuck.Count;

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

    public void SpawnArrow(Point startPx, Point targetPx, IProjectileVisual projectile)
    {
        if (_disposed)
        {
            return;
        }

        var shot = ComputeBallisticShot(startPx, targetPx);
        var rotate = new RotateTransform(Math.Atan2(shot.Vy, shot.Vx) * 180.0 / Math.PI);

        projectile.SetEmbedded(false);

        ArrowWindow window;
        if (_pool.Count > 0)
        {
            window = _pool.Pop();
            window.HideScreenCrack();
            window.HideImpactBurst();
            window.AttachProjectile(projectile, rotate);
            window.Opacity = 1.0;
            window.MoveTipToScreenPx(startPx.X, startPx.Y);
            window.Visibility = Visibility.Visible;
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

                    arrow.Projectile.SetEmbedded(true);
                    arrow.Rotate.Angle = impactAngleDeg;
                    arrow.Window.MoveTipToScreenPx(arrow.Shot.Target.X, arrow.Shot.Target.Y);
                    arrow.Window.ShowScreenCrack(impactAngleDeg);
                    arrow.Window.ShowImpactBurst(impactAngleDeg);

                    AddStuckArrow(arrow.Window, arrow.Rotate, impactAngleDeg);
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

            // 2. Update stuck arrows (burst -> lively wobble -> idle hold -> fade)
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

                if (!stuck.WobbleSettled)
                {
                    if (stuck.Age < WobbleDurationSeconds)
                    {
                        stuck.Rotate.Angle = stuck.BaseAngleDeg + ComputeWobbleAngleDeg(stuck.Age);
                    }
                    else
                    {
                        stuck.Rotate.Angle = stuck.BaseAngleDeg;
                        stuck.WobbleSettled = true;
                    }
                }

                double opacity = 1.0;
                if (stuck.ForceFade)
                {
                    stuck.FadeAge += dt;
                    double fastFade = Math.Min(0.45, FadeDurationSeconds);
                    opacity = 1.0 - (stuck.FadeAge / fastFade);
                }
                else if (stuck.Age > StickHoldSeconds)
                {
                    opacity = 1.0 - ((stuck.Age - StickHoldSeconds) / FadeDurationSeconds);
                }

                if (opacity <= 0.0)
                {
                    _stuck.RemoveAt(i);
                    ReleaseWindow(stuck.Window);
                }
                else if (Math.Abs(opacity - stuck.LastOpacity) > 0.005)
                {
                    stuck.LastOpacity = opacity;
                    stuck.Window.Opacity = opacity;
                }
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    public void ClearAll()
    {
        foreach (var arrow in _flying)
        {
            ReleaseWindow(arrow.Window);
        }
        _flying.Clear();

        foreach (var stuck in _stuck)
        {
            ReleaseWindow(stuck.Window);
        }
        _stuck.Clear();
    }

    private void AddStuckArrow(ArrowWindow window, RotateTransform rotate, double baseAngleDeg)
    {
        _stuck.Add(new StuckArrow
        {
            Window = window,
            Rotate = rotate,
            BaseAngleDeg = baseAngleDeg
        });

        int activeCount = _stuck.Count(s => !s.ForceFade);
        if (activeCount > MaxStuckArrows)
        {
            foreach (var old in _stuck)
            {
                if (!old.ForceFade)
                {
                    old.ForceFade = true;
                    old.FadeAge = 0.0;
                    activeCount--;
                    if (activeCount <= MaxStuckArrows)
                    {
                        break;
                    }
                }
            }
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
