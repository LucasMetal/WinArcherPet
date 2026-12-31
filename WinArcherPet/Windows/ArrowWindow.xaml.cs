using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using WinArcherPet.Characters;
using WinArcherPet.Interop;

namespace WinArcherPet.Windows;

public partial class ArrowWindow : Window
{
    public const double CenterX = 50.0;
    public const double CenterY = 50.0;

    public static bool SuppressDpiChange { get; set; }
    public bool HasSkippedDpiChange { get; private set; }

    private static readonly Brush BurstBrush = CreateFrozenBrush("#F4D35E");
    private static readonly Brush HoleCoreBrush = CreateFrozenBrush("#181A1F", 230);
    private static readonly Brush HoleRimBrush = CreateFrozenBrush("#F0F4F8", 185);
    private static readonly Brush CrackDarkBrush = CreateFrozenBrush("#1D2128", 217);
    private static readonly Brush CrackLightBrush = CreateFrozenBrush("#FFFFFF", 166);

    private readonly Random _rng = new();
    private readonly Canvas _crackCanvas;
    private readonly Canvas _projectileHost;
    private readonly Canvas _burstCanvas;
    private readonly ScaleTransform _burstScale;
    private readonly Line[] _burstLines;
    private FrameworkElement? _projectileVisual;
    private Point? _pendingInitialTipPx;
    private HwndSource? _hwndSource;

    public ArrowWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        // Z-order 1 (bottom): screen rupture / crack at impact point
        _crackCanvas = new Canvas
        {
            Width = 0,
            Height = 0,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        Canvas.SetLeft(_crackCanvas, CenterX);
        Canvas.SetTop(_crackCanvas, CenterY);
        RootCanvas.Children.Add(_crackCanvas);

        // Z-order 2 (middle): arrow visual centered with tip at (CenterX, CenterY)
        _projectileHost = new Canvas
        {
            Width = 0,
            Height = 0,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_projectileHost, CenterX);
        Canvas.SetTop(_projectileHost, CenterY);
        RootCanvas.Children.Add(_projectileHost);

        // Z-order 3 (top): brief golden impact burst
        _burstScale = new ScaleTransform(0.65, 0.65);
        _burstCanvas = new Canvas
        {
            Width = 0,
            Height = 0,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            RenderTransform = _burstScale
        };

        _burstLines = new Line[3];
        for (int i = 0; i < _burstLines.Length; i++)
        {
            var line = new Line
            {
                Stroke = BurstBrush,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _burstLines[i] = line;
            _burstCanvas.Children.Add(line);
        }

        Canvas.SetLeft(_burstCanvas, CenterX);
        Canvas.SetTop(_burstCanvas, CenterY);
        RootCanvas.Children.Add(_burstCanvas);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        NativeMethods.MakeOverlayClickThrough(this);

        _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
        _hwndSource?.AddHook(WndProc);

        if (_pendingInitialTipPx.HasValue)
        {
            Point initial = _pendingInitialTipPx.Value;
            _pendingInitialTipPx = null;
            MoveTipToScreenPx(initial.X, initial.Y);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        else if (msg == NativeMethods.WM_DPICHANGED)
        {
            if (SuppressDpiChange)
            {
                HasSkippedDpiChange = true;
                if (MenuDebugLog.Enabled)
                {
                    MenuDebugLog.Write($"ArrowWindow[0x{hwnd.ToInt64():X}] swallowed WM_DPICHANGED wParam=0x{wParam.ToInt64():X} {MenuDebugLog.DescribeFocusState()}");
                }

                handled = true;
                return IntPtr.Zero;
            }

            if (MenuDebugLog.Enabled)
            {
                MenuDebugLog.Write($"ArrowWindow[0x{hwnd.ToInt64():X}] WM_DPICHANGED wParam=0x{wParam.ToInt64():X} {MenuDebugLog.DescribeFocusState()}");
            }
        }

        return IntPtr.Zero;
    }

    public void SetInitialTipScreenPx(double tipX, double tipY)
    {
        _pendingInitialTipPx = new Point(tipX, tipY);
    }

    public void AttachProjectile(IProjectileVisual projectile, RotateTransform rotate)
    {
        if (_projectileVisual is not null)
        {
            _projectileHost.Children.Remove(_projectileVisual);
        }

        _projectileVisual = projectile.RootVisual;
        _projectileVisual.RenderTransform = rotate;
        _projectileVisual.IsHitTestVisible = false;
        _projectileVisual.Opacity = 1.0;

        Canvas.SetLeft(_projectileVisual, 0);
        Canvas.SetTop(_projectileVisual, 0);
        _projectileHost.Children.Add(_projectileVisual);
    }

    public void MoveTipToScreenPx(double tipX, double tipY)
    {
        if (!NativeMethods.TryGetWindowRect(this, out var rect))
        {
            return;
        }

        int leftPx = (int)Math.Round(tipX - rect.Width * 0.5);
        int topPx = (int)Math.Round(tipY - rect.Height * 0.5);
        NativeMethods.MoveWindowNoZOrderPx(this, leftPx, topPx);
    }

    public void SetVisualVisible(bool visible)
    {
        RootCanvas.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowScreenCrack(double impactAngleDeg, int? seed = null)
    {
        _crackCanvas.Children.Clear();

        Random rng = seed.HasValue ? new Random(seed.Value) : _rng;
        double impactRad = impactAngleDeg * Math.PI / 180.0;

        // 1. Six jagged radiating crack rays with dark core + subtle bright offset highlight
        const int rayCount = 6;
        double baseOffset = rng.NextDouble() * Math.PI * 2.0;
        var midPoints = new Point[rayCount];

        for (int i = 0; i < rayCount; i++)
        {
            double ang = baseOffset + (i * Math.PI * 2.0 / rayCount) + (rng.NextDouble() - 0.5) * 0.42;
            double totalLen = 9.0 + rng.NextDouble() * 11.0;
            double midLen = totalLen * (0.40 + rng.NextDouble() * 0.16);
            double midJitter = (rng.NextDouble() - 0.5) * 0.36;
            double endJitter = (rng.NextDouble() - 0.5) * 0.40;

            var p0 = new Point(Math.Cos(ang) * 2.0, Math.Sin(ang) * 2.0);
            var p1 = new Point(Math.Cos(ang + midJitter) * midLen, Math.Sin(ang + midJitter) * midLen);
            var p2 = new Point(Math.Cos(ang + endJitter) * totalLen, Math.Sin(ang + endJitter) * totalLen);
            midPoints[i] = new Point(
                Math.Cos(ang + midJitter) * (5.2 + rng.NextDouble() * 2.8),
                Math.Sin(ang + midJitter) * (5.2 + rng.NextDouble() * 2.8));

            var highlight = new Polyline
            {
                Stroke = CrackLightBrush,
                StrokeThickness = 0.85,
                StrokeLineJoin = PenLineJoin.Bevel,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Points = new PointCollection
                {
                    new(p0.X + 0.9, p0.Y + 0.8),
                    new(p1.X + 0.9, p1.Y + 0.8),
                    new(p2.X + 0.9, p2.Y + 0.8)
                }
            };
            _crackCanvas.Children.Add(highlight);

            var crack = new Polyline
            {
                Stroke = CrackDarkBrush,
                StrokeThickness = 1.25,
                StrokeLineJoin = PenLineJoin.Bevel,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Points = new PointCollection { p0, p1, p2 }
            };
            _crackCanvas.Children.Add(crack);
        }

        // 2. Two to three short spiderweb cross-cracks linking adjacent rays near radius 5-8
        int crossCount = rng.Next(2, 4);
        int startRay = rng.Next(rayCount);
        for (int c = 0; c < crossCount; c++)
        {
            int a = (startRay + c * 2) % rayCount;
            int b = (a + 1) % rayCount;
            var pa = midPoints[a];
            var pb = midPoints[b];

            _crackCanvas.Children.Add(new Line
            {
                X1 = pa.X + 0.7,
                Y1 = pa.Y + 0.7,
                X2 = pb.X + 0.7,
                Y2 = pb.Y + 0.7,
                Stroke = CrackLightBrush,
                StrokeThickness = 0.7
            });
            _crackCanvas.Children.Add(new Line
            {
                X1 = pa.X,
                Y1 = pa.Y,
                X2 = pb.X,
                Y2 = pb.Y,
                Stroke = CrackDarkBrush,
                StrokeThickness = 0.95
            });
        }

        // 3. Compact jagged puncture hole oriented slightly along the arrow impact angle
        var holePoints = new PointCollection();
        const int rimVerts = 8;
        for (int v = 0; v < rimVerts; v++)
        {
            double theta = v * Math.PI * 2.0 / rimVerts;
            double jitter = 0.78 + rng.NextDouble() * 0.42;
            double lx = Math.Cos(theta) * 3.25 * jitter;
            double ly = Math.Sin(theta) * 2.25 * jitter;
            double rx = lx * Math.Cos(impactRad) - ly * Math.Sin(impactRad);
            double ry = lx * Math.Sin(impactRad) + ly * Math.Cos(impactRad);
            holePoints.Add(new Point(rx, ry));
        }

        var hole = new Polygon
        {
            Points = holePoints,
            Fill = HoleCoreBrush,
            Stroke = HoleRimBrush,
            StrokeThickness = 0.95,
            StrokeLineJoin = PenLineJoin.Round
        };
        _crackCanvas.Children.Add(hole);

        _crackCanvas.Visibility = Visibility.Visible;
    }

    public void HideScreenCrack()
    {
        _crackCanvas.Children.Clear();
        _crackCanvas.Visibility = Visibility.Collapsed;
    }

    public void ShowImpactBurst(double impactAngleDeg)
    {
        double backRad = (impactAngleDeg + 180.0) * Math.PI / 180.0;
        double[] offsets = [-0.65, 0.0, 0.65];
        for (int i = 0; i < _burstLines.Length; i++)
        {
            double ang = backRad + offsets[i];
            _burstLines[i].X1 = Math.Cos(ang) * 3.0;
            _burstLines[i].Y1 = Math.Sin(ang) * 3.0;
            _burstLines[i].X2 = Math.Cos(ang) * 13.0;
            _burstLines[i].Y2 = Math.Sin(ang) * 13.0;
        }

        _burstScale.ScaleX = 0.65;
        _burstScale.ScaleY = 0.65;
        _burstCanvas.Opacity = 1.0;
        _burstCanvas.Visibility = Visibility.Visible;
    }

    public void UpdateImpactBurst(double progress)
    {
        double p = Math.Clamp(progress, 0.0, 1.0);
        double s = 0.65 + p * 0.95;
        _burstScale.ScaleX = s;
        _burstScale.ScaleY = s;
        _burstCanvas.Opacity = 1.0 - p;
    }

    public void HideImpactBurst()
    {
        _burstCanvas.Visibility = Visibility.Collapsed;
    }

    public void ResetForPool()
    {
        if (_projectileVisual is not null)
        {
            _projectileHost.Children.Remove(_projectileVisual);
            _projectileVisual = null;
        }

        _pendingInitialTipPx = null;
        HideScreenCrack();
        HideImpactBurst();
        Opacity = 1.0;
        SetVisualVisible(false);
    }

    private static SolidColorBrush CreateFrozenBrush(string hex, byte alpha = 255)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
