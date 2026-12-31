using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinArcherPet.Characters;
using WinArcherPet.Windows;

namespace WinArcher.DocGen;

public sealed class DetachedArrow
{
    public ArrowWindow Window { get; }
    public Canvas RootCanvas { get; }
    public IProjectileVisual Projectile { get; }
    public RotateTransform Rotate { get; }

    public DetachedArrow(IProjectileVisual projectile, double initialAngleDeg = 0.0)
    {
        Window = new ArrowWindow();
        var root = (Canvas)Window.Content;
        Window.Content = null;
        RootCanvas = root;
        Projectile = projectile;
        Rotate = new RotateTransform(initialAngleDeg);
        Window.AttachProjectile(projectile, Rotate);
        Window.SetVisualVisible(true);
    }

    public void SetTipPosition(double tipX, double tipY)
    {
        Canvas.SetLeft(RootCanvas, tipX - ArrowWindow.CenterX);
        Canvas.SetTop(RootCanvas, tipY - ArrowWindow.CenterY);
    }

    public void SetVisible(bool visible)
    {
        RootCanvas.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }
}

public static class StageRenderer
{
    private static readonly SolidColorBrush TaskbarBrush = CreateFrozenBrush("#0F172A", 242);
    private static readonly SolidColorBrush TaskbarBorderBrush = CreateFrozenBrush("#2A3B54");
    private static readonly SolidColorBrush LightTitlebarBrush = CreateFrozenBrush("#EEF2F6");
    private static readonly SolidColorBrush LightBodyBrush = CreateFrozenBrush("#F8FAFC");
    private static readonly SolidColorBrush LightBorderBrush = CreateFrozenBrush("#CBD5E1");
    private static readonly SolidColorBrush DarkTitlebarBrush = CreateFrozenBrush("#1E293B");
    private static readonly SolidColorBrush DarkBodyBrush = CreateFrozenBrush("#0F172A");
    private static readonly SolidColorBrush DarkBorderBrush = CreateFrozenBrush("#334155");

    public static byte[] RenderFrameBgra(FrameworkElement root, int width, int height)
    {
        const int scale = 2;
        int hiW = width * scale;
        int hiH = height * scale;

        root.Width = width;
        root.Height = height;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
        root.UpdateLayout();

        var rtb = new RenderTargetBitmap(hiW, hiH, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32);
        rtb.Render(root);

        int hiStride = hiW * 4;
        byte[] hiPixels = new byte[hiH * hiStride];
        rtb.CopyPixels(hiPixels, hiStride, 0);

        // 2x2 box-filter downsample into crisp BGRA32.
        byte[] outPixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int sy = y * 2;
            for (int x = 0; x < width; x++)
            {
                int sx = x * 2;
                int p00 = (sy * hiW + sx) * 4;
                int p10 = p00 + 4;
                int p01 = p00 + hiStride;
                int p11 = p01 + 4;

                int b = (hiPixels[p00] + hiPixels[p10] + hiPixels[p01] + hiPixels[p11] + 2) >> 2;
                int g = (hiPixels[p00 + 1] + hiPixels[p10 + 1] + hiPixels[p01 + 1] + hiPixels[p11 + 1] + 2) >> 2;
                int r = (hiPixels[p00 + 2] + hiPixels[p10 + 2] + hiPixels[p01 + 2] + hiPixels[p11 + 2] + 2) >> 2;

                int dst = (y * width + x) * 4;
                outPixels[dst] = (byte)b;
                outPixels[dst + 1] = (byte)g;
                outPixels[dst + 2] = (byte)r;
                outPixels[dst + 3] = 255;
            }
        }

        return outPixels;
    }

    public static void SavePng(string outputPath, FrameworkElement root, int width, int height, int scale = 2)
    {
        root.Width = width;
        root.Height = height;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
        root.UpdateLayout();

        var rtb = new RenderTargetBitmap(width * scale, height * scale, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32);
        rtb.Render(root);
        rtb.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outputPath)!);
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(fs);
    }

    public static Canvas BuildDesktopBackdrop(int width, int height, bool includeTaskbar = true)
    {
        var canvas = new Canvas
        {
            Width = width,
            Height = height,
            ClipToBounds = true,
            Background = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#152033"),
                (Color)ColorConverter.ConvertFromString("#1E314D"),
                new Point(0, 0),
                new Point(1, 1))
        };

        // Soft decorative corner glow blobs for Windows 11 wallpaper feel.
        var glow1 = new Ellipse
        {
            Width = width * 0.65,
            Height = height * 0.85,
            Fill = new RadialGradientBrush(
                Color.FromArgb(42, 42, 157, 143),
                Color.FromArgb(0, 42, 157, 143))
        };
        Canvas.SetLeft(glow1, width * 0.42);
        Canvas.SetTop(glow1, -height * 0.18);
        canvas.Children.Add(glow1);

        var glow2 = new Ellipse
        {
            Width = width * 0.55,
            Height = height * 0.75,
            Fill = new RadialGradientBrush(
                Color.FromArgb(30, 56, 189, 248),
                Color.FromArgb(0, 56, 189, 248))
        };
        Canvas.SetLeft(glow2, -width * 0.15);
        Canvas.SetTop(glow2, height * 0.25);
        canvas.Children.Add(glow2);

        // Subtle wallpaper grid dots
        var dotBrush = CreateFrozenBrush("#FFFFFF", 18);
        for (int gx = 32; gx < width; gx += 48)
        {
            for (int gy = 28; gy < (includeTaskbar ? height - 42 : height - 16); gy += 48)
            {
                var dot = new Ellipse { Width = 2, Height = 2, Fill = dotBrush };
                Canvas.SetLeft(dot, gx);
                Canvas.SetTop(dot, gy);
                canvas.Children.Add(dot);
            }
        }

        if (includeTaskbar)
        {
            const double taskbarH = 34.0;
            var taskbar = new Border
            {
                Width = width,
                Height = taskbarH,
                Background = TaskbarBrush,
                BorderBrush = TaskbarBorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0)
            };

            var barGrid = new Grid();
            // Centered Start & app icon stubs
            var icons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            icons.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(2),
                Background = CreateFrozenBrush("#38BDF8"),
                Margin = new Thickness(5, 0, 5, 0)
            });
            icons.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(3),
                Background = CreateFrozenBrush("#94A3B8", 160),
                Margin = new Thickness(5, 0, 5, 0)
            });
            icons.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(3),
                Background = CreateFrozenBrush("#F4D35E", 190),
                Margin = new Thickness(5, 0, 5, 0)
            });
            barGrid.Children.Add(icons);

            // Right system tray with turquoise arrow icon + clock
            var tray = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            var trayArrow = new Polygon
            {
                Points = new PointCollection { new(0, 9), new(7, 3), new(10, 6), new(4, 12) },
                Fill = CreateFrozenBrush("#2A9D8F"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            tray.Children.Add(trayArrow);
            tray.Children.Add(new TextBlock
            {
                Text = "3:42 PM",
                Foreground = CreateFrozenBrush("#CBD5E1"),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });
            barGrid.Children.Add(tray);

            taskbar.Child = barGrid;
            Canvas.SetLeft(taskbar, 0);
            Canvas.SetTop(taskbar, height - taskbarH);
            canvas.Children.Add(taskbar);
        }

        return canvas;
    }

    public static FrameworkElement BuildMockAppWindow(string title, double width, double height, bool darkTheme)
    {
        var container = new Canvas { Width = width, Height = height };

        // Lightweight offset shadow (faster & sharper than DropShadowEffect on offscreen RTB).
        var shadow = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(9),
            Background = CreateFrozenBrush("#000000", 72)
        };
        Canvas.SetLeft(shadow, 2);
        Canvas.SetTop(shadow, 6);
        container.Children.Add(shadow);

        var frame = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(8),
            Background = darkTheme ? DarkBodyBrush : LightBodyBrush,
            BorderBrush = darkTheme ? DarkBorderBrush : LightBorderBrush,
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };

        var stack = new DockPanel { LastChildFill = true };

        // Titlebar
        var titleBar = new Border
        {
            Height = 30,
            Background = darkTheme ? DarkTitlebarBrush : LightTitlebarBrush,
            BorderBrush = darkTheme ? DarkBorderBrush : LightBorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        DockPanel.SetDock(titleBar, Dock.Top);

        var titleGrid = new Grid();
        var leftTitle = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 0, 0)
        };
        leftTitle.Children.Add(new Border
        {
            Width = 10,
            Height = 10,
            CornerRadius = new CornerRadius(2),
            Background = darkTheme ? CreateFrozenBrush("#38BDF8") : CreateFrozenBrush("#2A9D8F"),
            Margin = new Thickness(0, 0, 7, 0)
        });
        leftTitle.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = darkTheme ? CreateFrozenBrush("#E2E8F0") : CreateFrozenBrush("#1E293B")
        });
        titleGrid.Children.Add(leftTitle);

        var captions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        var capBrush = darkTheme ? CreateFrozenBrush("#94A3B8") : CreateFrozenBrush("#64748B");
        foreach (string glyph in new[] { "\u2013", "\u25A1", "\u00D7" })
        {
            captions.Children.Add(new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = capBrush,
                Margin = new Thickness(8, 0, 0, 0)
            });
        }
        titleGrid.Children.Add(captions);
        titleBar.Child = titleGrid;
        stack.Children.Add(titleBar);

        // Faux body content
        var body = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        if (darkTheme)
        {
            body.Children.Add(MakeTerminalLine("PS>", " dotnet build -c Release", "#38BDF8", "#E2E8F0"));
            body.Children.Add(MakeTerminalLine("  WinArcherPet", " -> net10.0", "#A7F3D0", "#94A3B8"));
            body.Children.Add(MakeTerminalLine("  Build succeeded.", " 0 errors", "#4ADE80", "#CBD5E1"));
            body.Children.Add(MakeTerminalLine("", "", "#38BDF8", "#94A3B8"));
            body.Children.Add(MakeTerminalLine("PS>", " WinArcherPet --verify", "#38BDF8", "#E2E8F0"));
            body.Children.Add(MakeTerminalLine("  VERIFY_EXIT: 0", " (passed)", "#4ADE80", "#94A3B8"));
        }
        else
        {
            body.Children.Add(new TextBlock
            {
                Text = "Desktop Archer Notes",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = CreateFrozenBrush("#1E293B"),
                Margin = new Thickness(0, 0, 0, 8)
            });
            body.Children.Add(MakeNoteLine("\u2713  Stick arrows to open windows", "#0F766E"));
            body.Children.Add(MakeNoteLine("\u2713  Follow window drag with inertia wobble", "#334155"));
            body.Children.Add(MakeNoteLine("\u2713  Hide cleanly when occluded behind apps", "#334155"));
            body.Children.Add(MakeNoteLine("\u2713  Shake window hard to dislodge arrows", "#334155"));

            body.Children.Add(new Border
            {
                Height = 1,
                Background = CreateFrozenBrush("#E2E8F0"),
                Margin = new Thickness(0, 8, 0, 8)
            });

            // Subtle placeholder lines for extra visual balance.
            body.Children.Add(new Border { Height = 6, Width = width * 0.62, CornerRadius = new CornerRadius(3), Background = CreateFrozenBrush("#CBD5E1"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(new Border { Height = 6, Width = width * 0.44, CornerRadius = new CornerRadius(3), Background = CreateFrozenBrush("#E2E8F0"), HorizontalAlignment = HorizontalAlignment.Left });
        }

        stack.Children.Add(body);
        frame.Child = stack;
        container.Children.Add(frame);
        return container;
    }

    public static FrameworkElement BuildCursor(double x, double y)
    {
        var cursor = new Polygon
        {
            Points = new PointCollection
            {
                new(0, 0),
                new(0, 17),
                new(4.2, 13.2),
                new(7.4, 20),
                new(9.8, 18.8),
                new(6.6, 12.2),
                new(12, 12.2)
            },
            Fill = Brushes.White,
            Stroke = CreateFrozenBrush("#111827"),
            StrokeThickness = 1.25,
            StrokeLineJoin = PenLineJoin.Round
        };
        Canvas.SetLeft(cursor, x);
        Canvas.SetTop(cursor, y);
        return cursor;
    }

    public static FrameworkElement BuildClickRipple(double cx, double cy, double progress)
    {
        double p = Math.Clamp(progress, 0.0, 1.0);
        double radius = 4.0 + p * 22.0;
        var ring = new Ellipse
        {
            Width = radius * 2.0,
            Height = radius * 2.0,
            Stroke = CreateFrozenBrush("#2A9D8F", (byte)((1.0 - p) * 235)),
            StrokeThickness = 2.4 - p * 1.1
        };
        Canvas.SetLeft(ring, cx - radius);
        Canvas.SetTop(ring, cy - radius);
        return ring;
    }

    public static FrameworkElement BuildPillBadge(string text, string accentHex = "#2A9D8F", double fontSize = 11.5)
    {
        return new Border
        {
            Background = CreateFrozenBrush("#0F172A", 222),
            BorderBrush = CreateFrozenBrush(accentHex, 210),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 4, 11, 4),
            Child = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            }
        };
    }

    public static SolidColorBrush CreateFrozenBrush(string hex, byte alpha = 255)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static TextBlock MakeTerminalLine(string prefix, string rest, string prefixHex, string restHex)
    {
        var tb = new TextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.5,
            Margin = new Thickness(0, 0, 0, 4)
        };
        tb.Inlines.Add(new System.Windows.Documents.Run(prefix) { Foreground = CreateFrozenBrush(prefixHex) });
        tb.Inlines.Add(new System.Windows.Documents.Run(rest) { Foreground = CreateFrozenBrush(restHex) });
        return tb;
    }

    private static TextBlock MakeNoteLine(string text, string hex) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 11.2,
        Foreground = CreateFrozenBrush(hex),
        Margin = new Thickness(0, 0, 0, 5)
    };
}
