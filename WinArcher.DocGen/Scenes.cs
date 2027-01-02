using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WinArcherPet.Characters;
using WinArcherPet.Simulation;
using WinArcherPet.Windows;

namespace WinArcher.DocGen;

public sealed record SceneContext(string OutputDir, string CharacterId, string? PreviewDir);

public sealed record SceneResult(string OutputPath, int Width, int Height, int FrameCount);

public sealed record SceneDefinition(string Name, string Kind, string Description, Func<SceneContext, SceneResult> Run);

public static class Scenes
{
    private const double ImpactBurstDurationSeconds = 0.22;
    private const double FallGravityPxPerSec2 = 1650.0;

    public static IReadOnlyList<SceneDefinition> GetAll() =>
    [
        new("hero-demo", "gif", "Click-to-shoot arc, crack burst, wobble, and quiver reload", RenderHeroDemo),
        new("window-physics", "gif", "3-beat drag inertia wobble, Z-order occlusion, and shake-to-dislodge", RenderWindowPhysics),
        new("bored-walking", "gif", "Bored side-to-side waypoint roaming, crisp stops, and shooting from new spots", RenderBoredWalking),
        new("archer-animations", "gif", "2x zoomed showcase of idle/bored/walk, aim/draw/shoot, and quiver reload", RenderArcherAnimations),
        new("impact-closeup", "png", "3.2x macro comparison of impact burst vs. embedded puncture crack", RenderImpactCloseup),
        new("context-menu", "png", "Shared WPF context menu with expanded Arrows & Lifetime submenus", RenderContextMenu),
        new("size-presets", "png", "1:1 comparison of Small (75), Medium (96), and Large (128) DIP sizes", RenderSizePresets)
    ];

    private static Point MapCharacterLocalToStage(
        ICharacterVisual character,
        double left,
        double top,
        double heightDips,
        Point local)
    {
        double widthDips = heightDips * (character.LogicalWidth / Math.Max(1.0, character.LogicalHeight));
        return new Point(
            left + (local.X / character.LogicalWidth) * widthDips,
            top + (local.Y / character.LogicalHeight) * heightDips);
    }

    private static (double Width, double Height) CharacterStageSize(ICharacterVisual character, double heightDips)
    {
        double widthDips = heightDips * (character.LogicalWidth / Math.Max(1.0, character.LogicalHeight));
        return (widthDips, heightDips);
    }

    private static Viewbox WrapCharacter(ICharacterVisual character, double heightDips)
    {
        var (w, h) = CharacterStageSize(character, heightDips);
        return new Viewbox
        {
            Width = w,
            Height = h,
            Stretch = Stretch.Uniform,
            Child = character.RootVisual
        };
    }

    private sealed class SimArrow
    {
        public required DetachedArrow Visual { get; init; }
        public required BallisticShot Shot { get; init; }
        public double FlightElapsed { get; set; }
        public bool Stuck { get; set; }
        public double StuckAge { get; set; }
        public double BaseAngleDeg { get; set; }
        public double WobbleAngle { get; set; }
        public double WobbleVelocity { get; set; }
        public bool WobbleSettled { get; set; }
        public bool BurstFinished { get; set; }
        public required int CrackSeed { get; init; }
    }

    private static SceneResult RenderHeroDemo(SceneContext ctx)
    {
        const int width = 680;
        const int height = 380;
        const int totalFrames = 126; // 4.20 s at 30 fps
        const double fps = 30.0;
        const double dt = 1.0 / fps;

        var stage = StageRenderer.BuildDesktopBackdrop(width, height, includeTaskbar: true);

        var terminalWin = StageRenderer.BuildMockAppWindow("Windows PowerShell", 300, 195, darkTheme: true);
        Canvas.SetLeft(terminalWin, 28);
        Canvas.SetTop(terminalWin, 28);
        stage.Children.Add(terminalWin);

        var notesWin = StageRenderer.BuildMockAppWindow("Project Notes - Notepad", 315, 210, darkTheme: false);
        Canvas.SetLeft(notesWin, 170);
        Canvas.SetTop(notesWin, 105);
        stage.Children.Add(notesWin);

        var archer = CharacterRegistry.Create(ctx.CharacterId);
        const double archerH = 96.0;
        const double archerLeft = 556.0;
        const double archerTop = 250.0;
        var archerBox = WrapCharacter(archer, archerH);
        Canvas.SetLeft(archerBox, archerLeft);
        Canvas.SetTop(archerBox, archerTop);
        stage.Children.Add(archerBox);

        var overlayLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(overlayLayer);

        var arrowLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(arrowLayer);

        var cursorLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(cursorLayer);

        var badge = StageRenderer.BuildPillBadge("Click-to-Shoot  •  Ballistic Arc  •  Quiver Reload", "#2A9D8F", 11);
        Canvas.SetLeft(badge, 16);
        Canvas.SetTop(badge, height - 34 - 30);
        // Place cleanly at top-right instead of overlapping taskbar/windows.
        Canvas.SetLeft(badge, 378);
        Canvas.SetTop(badge, 14);
        stage.Children.Add(badge);

        // Two scripted click shots: Shot 1 on light Notes, Shot 2 on dark Terminal.
        var target1 = new Point(310, 200);
        var target2 = new Point(145, 98);
        const double click1Time = 0.50;
        const double drawDuration = 0.14;
        const double recoilDuration = 0.18;
        const double reloadDuration = 0.48;
        const double click2Time = 2.15;

        double aimAngle = Math.PI;
        bool shot1Fired = false;
        bool shot2Fired = false;
        var activeArrows = new List<SimArrow>();
        var frames = new List<GifFrame>(totalFrames);

        // Prime archer into calm resting pose.
        for (int w = 0; w < 20; w++)
        {
            archer.Update(new CharacterRenderState(
                aimAngle, FacingLeft: true, 0, 0, CharacterActivity.Idle, w * 0.05, w * 0.05, false));
        }

        for (int f = 0; f < totalFrames; f++)
        {
            double t = f * dt;

            // Cursor choreography
            double cursorX, cursorY;
            if (t < 0.50)
            {
                double p = StageRenderer.SmoothStep(t / 0.50);
                cursorX = StageRenderer.Lerp(430, target1.X, p);
                cursorY = StageRenderer.Lerp(248, target1.Y, p);
            }
            else if (t < 1.65)
            {
                cursorX = target1.X;
                cursorY = target1.Y;
            }
            else if (t < 2.15)
            {
                double p = StageRenderer.SmoothStep((t - 1.65) / 0.50);
                cursorX = StageRenderer.Lerp(target1.X, target2.X, p);
                cursorY = StageRenderer.Lerp(target1.Y, target2.Y, p);
            }
            else if (t < 3.45)
            {
                cursorX = target2.X;
                cursorY = target2.Y;
            }
            else
            {
                double p = StageRenderer.SmoothStep((t - 3.45) / 0.70);
                cursorX = StageRenderer.Lerp(target2.X, 430, p);
                cursorY = StageRenderer.Lerp(target2.Y, 248, p);
            }

            // Archer state machine
            CharacterActivity activity = CharacterActivity.Idle;
            double drawP = 0.0;
            double recoilP = 0.0;
            double reloadP = 0.0;
            double activityTime = t;

            if (t >= click1Time && t < click1Time + drawDuration)
            {
                activity = CharacterActivity.Drawing;
                drawP = (t - click1Time) / drawDuration;
                aimAngle = ComputeWorldAim(archer, archerLeft, archerTop, archerH, target1);
            }
            else if (t >= click1Time + drawDuration && t < click1Time + drawDuration + recoilDuration)
            {
                if (!shot1Fired)
                {
                    shot1Fired = true;
                    aimAngle = ComputeWorldAim(archer, archerLeft, archerTop, archerH, target1);
                    archer.Update(new CharacterRenderState(aimAngle, true, 1.0, 0.0, CharacterActivity.Drawing, drawDuration, t, false));
                    SpawnArrow(archer, archerLeft, archerTop, archerH, target1, 101, activeArrows, arrowLayer);
                }
                activity = CharacterActivity.Recoil;
                recoilP = (t - (click1Time + drawDuration)) / recoilDuration;
            }
            else if (t >= click1Time + drawDuration + recoilDuration &&
                     t < click1Time + drawDuration + recoilDuration + reloadDuration)
            {
                activity = CharacterActivity.Reloading;
                reloadP = (t - (click1Time + drawDuration + recoilDuration)) / reloadDuration;
            }
            else if (t >= click2Time && t < click2Time + drawDuration)
            {
                activity = CharacterActivity.Drawing;
                drawP = (t - click2Time) / drawDuration;
                aimAngle = ComputeWorldAim(archer, archerLeft, archerTop, archerH, target2);
            }
            else if (t >= click2Time + drawDuration && t < click2Time + drawDuration + recoilDuration)
            {
                if (!shot2Fired)
                {
                    shot2Fired = true;
                    aimAngle = ComputeWorldAim(archer, archerLeft, archerTop, archerH, target2);
                    archer.Update(new CharacterRenderState(aimAngle, true, 1.0, 0.0, CharacterActivity.Drawing, drawDuration, t, false));
                    SpawnArrow(archer, archerLeft, archerTop, archerH, target2, 202, activeArrows, arrowLayer);
                }
                activity = CharacterActivity.Recoil;
                recoilP = (t - (click2Time + drawDuration)) / recoilDuration;
            }
            else if (t >= click2Time + drawDuration + recoilDuration &&
                     t < click2Time + drawDuration + recoilDuration + reloadDuration)
            {
                activity = CharacterActivity.Reloading;
                reloadP = (t - (click2Time + drawDuration + recoilDuration)) / reloadDuration;
            }

            bool isBlinking = (t >= 3.55 && t <= 3.67);
            archer.Update(new CharacterRenderState(
                aimAngle,
                FacingLeft: true,
                drawP,
                recoilP,
                activity,
                activityTime,
                t,
                isBlinking,
                reloadP));

            // Step arrows (with gentle loop fade-out at end of cycle).
            double loopFade = t >= 3.85 ? 1.0 - Math.Clamp((t - 3.85) / 0.30, 0.0, 1.0) : 1.0;
            UpdateSimArrows(activeArrows, dt, loopFade);

            // Click ripples + cursor
            overlayLayer.Children.Clear();
            if (t >= click1Time && t < click1Time + 0.35)
            {
                overlayLayer.Children.Add(StageRenderer.BuildClickRipple(target1.X, target1.Y, (t - click1Time) / 0.35));
            }
            if (t >= click2Time && t < click2Time + 0.35)
            {
                overlayLayer.Children.Add(StageRenderer.BuildClickRipple(target2.X, target2.Y, (t - click2Time) / 0.35));
            }

            cursorLayer.Children.Clear();
            cursorLayer.Children.Add(StageRenderer.BuildCursor(cursorX, cursorY));

            byte[] bgra = StageRenderer.RenderFrameBgra(stage, width, height);
            int delayCs = (f % 3 == 2) ? 4 : 3; // Exact 30 fps (3+3+4 = 10 cs per 3 frames)
            frames.Add(new GifFrame(bgra, delayCs));
        }

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "hero-demo.gif");
        var encoded = GifEncoder.SaveAnimatedGif(outPath, width, height, frames);
        MaybeWritePreview(ctx, "hero-demo.png", width, height, encoded, [18, 25, 72, 92]);
        return new SceneResult(outPath, width, height, frames.Count);
    }

    private sealed class PhysicsArrow
    {
        public required DetachedArrow Visual { get; init; }
        public required double OffsetX { get; init; }
        public required double OffsetY { get; init; }
        public required double BaseAngleDeg { get; init; }
        public required WindowAnchor Anchor { get; init; }
        public double WobbleAngle { get; set; }
        public double WobbleVelocity { get; set; }
        public bool WobbleSettled { get; set; } = true;
        public bool Falling { get; set; }
        public double FallX { get; set; }
        public double FallY { get; set; }
        public double FallVx { get; set; }
        public double FallVy { get; set; }
        public double FallAngle { get; set; }
        public double FallSpin { get; set; }
    }

    private static SceneResult RenderWindowPhysics(SceneContext ctx)
    {
        const int width = 680;
        const int height = 380;
        const int totalFrames = 168; // 5.60 s at 30 fps
        const double dt = 1.0 / 30.0;

        var stage = StageRenderer.BuildDesktopBackdrop(width, height, includeTaskbar: true);

        var archer = CharacterRegistry.Create(ctx.CharacterId);
        const double archerH = 92.0;
        var archerBox = WrapCharacter(archer, archerH);
        Canvas.SetLeft(archerBox, 566);
        Canvas.SetTop(archerBox, 254);
        stage.Children.Add(archerBox);

        // Notes window (lower Z-order) with 2 embedded arrows.
        const double notesW = 280.0;
        const double notesH = 195.0;
        double notesX = 180.0;
        double notesY = 112.0;
        var notesWin = StageRenderer.BuildMockAppWindow("Project Notes - Notepad", notesW, notesH, darkTheme: false);
        Canvas.SetLeft(notesWin, notesX);
        Canvas.SetTop(notesWin, notesY);
        stage.Children.Add(notesWin);

        var notesArrowLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(notesArrowLayer);

        // Terminal window (higher Z-order, slides over Arrow #1 in Beat 2).
        const double termW = 240.0;
        const double termH = 165.0;
        double termX = 20.0;
        const double termY = 48.0;
        var termWin = StageRenderer.BuildMockAppWindow("Windows PowerShell", termW, termH, darkTheme: true);
        Canvas.SetLeft(termWin, termX);
        Canvas.SetTop(termWin, termY);
        stage.Children.Add(termWin);

        var fallingArrowLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(fallingArrowLayer);

        var cursorLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(cursorLayer);

        var badgeHost = new ContentControl();
        Canvas.SetLeft(badgeHost, 16);
        Canvas.SetTop(badgeHost, 12);
        stage.Children.Add(badgeHost);

        var physicsArrows = new List<PhysicsArrow>
        {
            CreateStuckPhysicsArrow(archer, 92, 82, 162.0, notesX, notesY, 301, 2.7),
            CreateStuckPhysicsArrow(archer, 198, 134, 154.0, notesX, notesY, 402, 3.0)
        };
        foreach (var pa in physicsArrows)
        {
            notesArrowLayer.Children.Add(pa.Visual.RootCanvas);
        }

        double prevNotesX = notesX;
        double prevNotesY = notesY;
        bool arrowsPopped = false;
        var rng = new Random(1234);
        var frames = new List<GifFrame>(totalFrames);

        for (int f = 0; f < totalFrames; f++)
        {
            double t = f * dt;
            double cursorX, cursorY;
            string badgeText;
            string badgeAccent;

            if (t < 1.90)
            {
                badgeText = "1. Window Drag & Inertia Wobble";
                badgeAccent = "#2A9D8F";

                // Two crisp diagonal flicks (out and back) so arrows visibly whip from inertia.
                const double flickDur = 0.26;
                double dragP;
                if (t < 0.10) dragP = 0.0;
                else if (t < 0.10 + flickDur) dragP = FlickProfile((t - 0.10) / flickDur);
                else if (t < 0.95) dragP = 1.0;
                else if (t < 0.95 + flickDur) dragP = 1.0 - FlickProfile((t - 0.95) / flickDur);
                else dragP = 0.0;
                notesX = StageRenderer.Lerp(180.0, 305.0, dragP);
                notesY = StageRenderer.Lerp(112.0, 62.0, dragP);

                termX = 20.0;
                cursorX = notesX + 140.0;
                cursorY = notesY + 14.0;
            }
            else if (t < 3.65)
            {
                badgeText = "2. Z-Order Window Occlusion";
                badgeAccent = "#38BDF8";

                notesX = 180.0;
                notesY = 112.0;
                double bt = t - 1.90;
                if (bt < 0.75)
                {
                    double p = StageRenderer.SmoothStep(bt / 0.75);
                    termX = StageRenderer.Lerp(20.0, 165.0, p);
                }
                else if (bt < 1.05)
                {
                    termX = 165.0;
                }
                else
                {
                    double p = StageRenderer.SmoothStep((bt - 1.05) / 0.65);
                    termX = StageRenderer.Lerp(165.0, 20.0, p);
                }

                cursorX = termX + 120.0;
                cursorY = termY + 14.0;
            }
            else
            {
                badgeText = "3. Shake Window to Pop Loose & Fall";
                badgeAccent = "#E76F51";

                termX = 20.0;
                notesY = 112.0;
                double bt = t - 3.65;
                if (!arrowsPopped && bt < 1.10)
                {
                    notesX = 248.0 + Math.Sin(bt * Math.PI * 11.0) * 32.0;
                }
                else
                {
                    double returnT = Math.Clamp((bt - 0.65) / 0.40, 0.0, 1.0);
                    notesX = StageRenderer.Lerp(notesX, 240.0, StageRenderer.SmoothStep(returnT) * 0.25);
                    if (Math.Abs(notesX - 240.0) < 0.5) notesX = 240.0;
                }

                cursorX = notesX + 140.0;
                cursorY = notesY + 14.0;
            }

            badgeHost.Content = StageRenderer.BuildPillBadge(badgeText, badgeAccent, 11.5);
            Canvas.SetLeft(notesWin, notesX);
            Canvas.SetTop(notesWin, notesY);
            Canvas.SetLeft(termWin, termX);

            // Step window motion & wobble using the real WindowTracker and ArrowEngine solvers (2x substeps).
            const int subSteps = 2;
            double subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                double sampleX = StageRenderer.Lerp(prevNotesX, notesX, (s + 1.0) / subSteps);
                int sampleIntX = (int)Math.Round(sampleX);
                double sampleY = StageRenderer.Lerp(prevNotesY, notesY, (s + 1.0) / subSteps);
                int sampleIntY = (int)Math.Round(sampleY);

                foreach (var pa in physicsArrows)
                {
                    if (pa.Falling)
                    {
                        pa.FallVy += FallGravityPxPerSec2 * subDt;
                        pa.FallX += pa.FallVx * subDt;
                        pa.FallY += pa.FallVy * subDt;
                        pa.FallAngle += pa.FallSpin * subDt;
                        pa.Visual.Rotate.Angle = pa.FallAngle;
                        pa.Visual.SetTipPosition(pa.FallX, pa.FallY);
                        continue;
                    }

                    WindowTracker.UpdateMotionAndShake(
                        pa.Anchor,
                        sampleIntX,
                        sampleIntY,
                        subDt,
                        out _,
                        out double dvX,
                        out double dvY,
                        out double vx,
                        out double vy,
                        out bool shakenLoose);

                    if (t >= 3.65 && shakenLoose)
                    {
                        arrowsPopped = true;
                        TriggerPopLoose(pa, notesX, notesY, vx, vy, rng, notesArrowLayer, fallingArrowLayer);
                        continue;
                    }

                    if (dvX != 0.0 || dvY != 0.0)
                    {
                        double kick = ArrowEngine.ComputeWobbleImpulseDegPerSec(pa.BaseAngleDeg, dvX, dvY);
                        if (Math.Abs(kick) > 1.0)
                        {
                            pa.WobbleVelocity += kick;
                            pa.WobbleSettled = false;
                        }
                    }

                    if (!pa.WobbleSettled)
                    {
                        double a = pa.WobbleAngle;
                        double v = pa.WobbleVelocity;
                        ArrowEngine.StepWobbleSpring(ref a, ref v, subDt, out bool settled);
                        pa.WobbleAngle = a;
                        pa.WobbleVelocity = v;
                        pa.WobbleSettled = settled;
                    }
                }
            }

            // Force clean pop if Beat 3 passes 4.30s in case rounding delays trigger.
            if (!arrowsPopped && t >= 4.30)
            {
                arrowsPopped = true;
                foreach (var pa in physicsArrows)
                {
                    if (!pa.Falling)
                    {
                        TriggerPopLoose(pa, notesX, notesY, 260.0, -40.0, rng, notesArrowLayer, fallingArrowLayer);
                    }
                }
            }

            // Update attached visual positions and occlusion.
            foreach (var pa in physicsArrows)
            {
                if (pa.Falling) continue;

                double tipX = notesX + pa.OffsetX;
                double tipY = notesY + pa.OffsetY;
                bool occluded = tipX >= termX && tipX < termX + termW &&
                                tipY >= termY && tipY < termY + termH;
                pa.Visual.SetVisible(!occluded);
                pa.Visual.SetTipPosition(tipX, tipY);
                pa.Visual.Rotate.Angle = pa.BaseAngleDeg + pa.WobbleAngle;
            }

            prevNotesX = notesX;
            prevNotesY = notesY;

            archer.Update(new CharacterRenderState(
                Math.PI, FacingLeft: true, 0, 0, CharacterActivity.Idle, t, t, t >= 2.8 && t <= 2.92));

            cursorLayer.Children.Clear();
            cursorLayer.Children.Add(StageRenderer.BuildCursor(cursorX, cursorY));

            byte[] bgra = StageRenderer.RenderFrameBgra(stage, width, height);
            int delayCs = (f % 3 == 2) ? 4 : 3;
            frames.Add(new GifFrame(bgra, delayCs));
        }

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "window-physics.gif");
        var encoded = GifEncoder.SaveAnimatedGif(outPath, width, height, frames);
        MaybeWritePreview(ctx, "window-physics.png", width, height, encoded, [6, 11, 82, 130]);
        return new SceneResult(outPath, width, height, frames.Count);
    }

    // Position profile (0..1) of a human flick: quick accel, cruise, crisp stop.
    private static double FlickProfile(double u)
    {
        u = Math.Clamp(u, 0.0, 1.0);
        const double ta = 0.14, td = 0.08;
        const double tc = 1.0 - ta - td;
        double vmax = 1.0 / (0.5 * ta + tc + 0.5 * td);
        if (u < ta) return 0.5 * (vmax / ta) * u * u;
        if (u < ta + tc) return 0.5 * vmax * ta + vmax * (u - ta);
        double r = 1.0 - u;
        return 1.0 - 0.5 * (vmax / td) * r * r;
    }

    private static PhysicsArrow CreateStuckPhysicsArrow(
        ICharacterVisual character,
        double offsetX,
        double offsetY,
        double baseAngleDeg,
        double winX,
        double winY,
        int crackSeed,
        double shakeThreshold)
    {
        var visual = new DetachedArrow(character.CreateProjectileVisual(), baseAngleDeg);
        visual.Projectile.SetEmbedded(true);
        visual.Window.ShowScreenCrack(baseAngleDeg, crackSeed);
        visual.Window.HideImpactBurst();
        visual.SetTipPosition(winX + offsetX, winY + offsetY);

        var anchor = WindowAnchor.ForWindow(
            new IntPtr(100),
            offsetX,
            offsetY,
            (int)Math.Round(winX),
            (int)Math.Round(winY),
            96u,
            shakeThreshold);

        return new PhysicsArrow
        {
            Visual = visual,
            OffsetX = offsetX,
            OffsetY = offsetY,
            BaseAngleDeg = baseAngleDeg,
            Anchor = anchor
        };
    }

    private static void TriggerPopLoose(
        PhysicsArrow pa,
        double notesX,
        double notesY,
        double extraVx,
        double extraVy,
        Random rng,
        Canvas notesArrowLayer,
        Canvas fallingArrowLayer)
    {
        pa.Falling = true;
        notesArrowLayer.Children.Remove(pa.Visual.RootCanvas);
        if (!fallingArrowLayer.Children.Contains(pa.Visual.RootCanvas))
        {
            fallingArrowLayer.Children.Add(pa.Visual.RootCanvas);
        }

        pa.Visual.SetVisible(true);
        pa.Visual.Window.HideScreenCrack();
        pa.Visual.Window.HideImpactBurst();
        pa.Visual.Projectile.SetEmbedded(false);

        double backRad = (pa.BaseAngleDeg + 180.0) * Math.PI / 180.0;
        double popSpeed = 80.0 + rng.NextDouble() * 55.0;
        double driftX = (rng.NextDouble() * 80.0) - 40.0;
        double hopY = -(120.0 + rng.NextDouble() * 50.0);

        pa.FallX = notesX + pa.OffsetX;
        pa.FallY = notesY + pa.OffsetY;
        pa.FallVx = Math.Cos(backRad) * popSpeed + driftX + Math.Clamp(extraVx * 0.25, -180.0, 180.0);
        pa.FallVy = Math.Sin(backRad) * popSpeed + hopY + Math.Clamp(extraVy * 0.25, -120.0, 120.0);
        pa.FallAngle = pa.BaseAngleDeg + pa.WobbleAngle;
        pa.FallSpin = (170.0 + rng.NextDouble() * 110.0) * (rng.Next(2) == 0 ? -1.0 : 1.0);
    }

    private static SceneResult RenderBoredWalking(SceneContext ctx)
    {
        const int width = 680;
        const int height = 360;
        const int totalFrames = 168; // 5.60 s at 30 fps
        const double fps = 30.0;
        const double dt = 1.0 / fps;

        var stage = StageRenderer.BuildDesktopBackdrop(width, height, includeTaskbar: true);

        var notesWin = StageRenderer.BuildMockAppWindow("Project Notes - Notepad", 265, 182, darkTheme: false);
        Canvas.SetLeft(notesWin, 26);
        Canvas.SetTop(notesWin, 48);
        stage.Children.Add(notesWin);

        var archer = CharacterRegistry.Create(ctx.CharacterId);
        const double archerH = 96.0;
        var (archerW, _) = CharacterStageSize(archer, archerH);
        const double archerTop = 230.0; // taskbar top = 360 - 34 = 326
        const double leftWaypointX = 384.0;
        const double homeWaypointX = 468.0;
        const double rightWaypointX = 552.0;

        // Subtle patrol track and 3 waypoint markers just above the taskbar
        double trackY = 321.0;
        double leftCenterX = leftWaypointX + archerW * 0.5;
        double homeCenterX = homeWaypointX + archerW * 0.5;
        double rightCenterX = rightWaypointX + archerW * 0.5;
        stage.Children.Add(new Line
        {
            X1 = leftCenterX,
            Y1 = trackY,
            X2 = rightCenterX,
            Y2 = trackY,
            Stroke = StageRenderer.CreateFrozenBrush("#38BDF8", 110),
            StrokeThickness = 1.4,
            StrokeDashArray = new DoubleCollection { 3, 3 }
        });

        foreach (var (cx, hex) in new[] { (leftCenterX, "#38BDF8"), (homeCenterX, "#5EEAD4"), (rightCenterX, "#38BDF8") })
        {
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = StageRenderer.CreateFrozenBrush(hex)
            };
            Canvas.SetLeft(dot, cx - 3.0);
            Canvas.SetTop(dot, trackY - 3.0);
            stage.Children.Add(dot);
        }

        var archerBox = WrapCharacter(archer, archerH);
        Canvas.SetLeft(archerBox, homeWaypointX);
        Canvas.SetTop(archerBox, archerTop);
        stage.Children.Add(archerBox);

        var overlayLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(overlayLayer);

        var arrowLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(arrowLayer);

        var cursorLayer = new Canvas { Width = width, Height = height };
        stage.Children.Add(cursorLayer);

        var badgeHost = new ContentControl();
        Canvas.SetLeft(badgeHost, 16);
        Canvas.SetTop(badgeHost, 12);
        stage.Children.Add(badgeHost);

        // Prime archer into calm resting pose facing left toward the desktop
        for (int w = 0; w < 20; w++)
        {
            archer.Update(new CharacterRenderState(
                Math.PI, FacingLeft: true, 0, 0, CharacterActivity.Idle, w * 0.05, w * 0.05, false));
        }

        var target = new Point(182, 136);
        const double clickTime = 1.75;
        const double drawDuration = 0.14;
        const double recoilDuration = 0.18;
        const double reloadDuration = 0.48;

        double archerX = homeWaypointX;
        double prevArcherX = homeWaypointX;
        double walkPhase = 0.0;
        double aimAngle = Math.PI;
        bool shotFired = false;
        var activeArrows = new List<SimArrow>();
        var frames = new List<GifFrame>(totalFrames);

        for (int f = 0; f < totalFrames; f++)
        {
            double t = f * dt;
            string badgeText;
            string badgeAccent;
            CharacterActivity activity = CharacterActivity.Idle;
            bool facingLeft = true;
            double drawP = 0.0;
            double recoilP = 0.0;
            double reloadP = 0.0;
            double walkAmt = 0.0;
            double activityTime = t;
            bool isBlinking = false;

            double cursorX = 310.0;
            double cursorY = 210.0;

            if (t < 1.45)
            {
                badgeText = "1. Bored: Strolls to a Side Spot & Stops";
                badgeAccent = "#38BDF8";

                if (t < 0.30)
                {
                    archerX = homeWaypointX;
                    facingLeft = true;
                    activity = CharacterActivity.Idle;
                    walkAmt = 0.0;
                }
                else if (t < 1.25)
                {
                    double p = (t - 0.30) / 0.95;
                    archerX = StageRenderer.Lerp(homeWaypointX, leftWaypointX, p);
                    facingLeft = true;
                    activity = CharacterActivity.BoredWalk;
                    walkAmt = 1.0;
                }
                else
                {
                    archerX = leftWaypointX;
                    facingLeft = true;
                    activity = CharacterActivity.Idle;
                    walkAmt = 0.0;
                }
            }
            else if (t < 3.15)
            {
                badgeText = "2. Stays Put & Shoots From New Spot";
                badgeAccent = "#F4D35E";
                archerX = leftWaypointX;
                facingLeft = true;

                if (t < clickTime)
                {
                    double cp = StageRenderer.SmoothStep((t - 1.45) / (clickTime - 1.45));
                    cursorX = StageRenderer.Lerp(310.0, target.X, cp);
                    cursorY = StageRenderer.Lerp(210.0, target.Y, cp);
                }
                else
                {
                    cursorX = target.X;
                    cursorY = target.Y;
                }

                if (t >= clickTime && t < clickTime + drawDuration)
                {
                    activity = CharacterActivity.Drawing;
                    drawP = (t - clickTime) / drawDuration;
                    aimAngle = ComputeWorldAim(archer, archerX, archerTop, archerH, target);
                }
                else if (t >= clickTime + drawDuration && t < clickTime + drawDuration + recoilDuration)
                {
                    if (!shotFired)
                    {
                        shotFired = true;
                        aimAngle = ComputeWorldAim(archer, archerX, archerTop, archerH, target);
                        archer.Update(new CharacterRenderState(
                            aimAngle, FacingLeft: true, 1.0, 0.0, CharacterActivity.Drawing, drawDuration, t, false));
                        SpawnArrow(archer, archerX, archerTop, archerH, target, 505, activeArrows, arrowLayer);
                    }
                    activity = CharacterActivity.Recoil;
                    recoilP = (t - (clickTime + drawDuration)) / recoilDuration;
                }
                else if (t >= clickTime + drawDuration + recoilDuration &&
                         t < clickTime + drawDuration + recoilDuration + reloadDuration)
                {
                    activity = CharacterActivity.Reloading;
                    reloadP = (t - (clickTime + drawDuration + recoilDuration)) / reloadDuration;
                }
                else if (t >= clickTime + drawDuration + recoilDuration + reloadDuration)
                {
                    activity = CharacterActivity.BoredLookRight;
                    activityTime = t - (clickTime + drawDuration + recoilDuration + reloadDuration);
                }
            }
            else
            {
                badgeText = "3. Crosses Straight to Other Side & Returns Home";
                badgeAccent = "#2A9D8F";
                cursorX = target.X;
                cursorY = target.Y;

                if (t < 4.45)
                {
                    double p = (t - 3.15) / 1.30;
                    archerX = StageRenderer.Lerp(leftWaypointX, rightWaypointX, p);
                    facingLeft = false;
                    activity = CharacterActivity.BoredWalk;
                    walkAmt = 1.0;
                }
                else if (t < 4.75)
                {
                    archerX = rightWaypointX;
                    facingLeft = false;
                    activity = CharacterActivity.Idle;
                    isBlinking = t >= 4.52 && t <= 4.64;
                    walkAmt = 0.0;
                }
                else if (t < 5.42)
                {
                    double p = (t - 4.75) / 0.67;
                    archerX = StageRenderer.Lerp(rightWaypointX, homeWaypointX, p);
                    facingLeft = true;
                    activity = CharacterActivity.BoredWalk;
                    walkAmt = 1.0;
                }
                else
                {
                    archerX = homeWaypointX;
                    facingLeft = true;
                    activity = CharacterActivity.Idle;
                    walkAmt = 0.0;
                }
            }

            if (walkAmt > 0.0)
            {
                double stepPx = Math.Abs(archerX - prevArcherX);
                double logicalStep = (stepPx / Math.Max(1.0, archerW)) * archer.LogicalWidth;
                walkPhase = (walkPhase + (logicalStep / 25.0) * (2.0 * Math.PI)) % (2.0 * Math.PI);
            }
            else
            {
                walkPhase = 0.0;
            }
            prevArcherX = archerX;

            badgeHost.Content = StageRenderer.BuildPillBadge(badgeText, badgeAccent, 11.2);
            Canvas.SetLeft(archerBox, archerX);

            archer.Update(new CharacterRenderState(
                aimAngle,
                facingLeft,
                drawP,
                recoilP,
                activity,
                activityTime,
                t,
                isBlinking,
                reloadP,
                walkPhase,
                walkAmt));

            double loopFade = t >= 5.20 ? 1.0 - Math.Clamp((t - 5.20) / 0.32, 0.0, 1.0) : 1.0;
            UpdateSimArrows(activeArrows, dt, loopFade);

            overlayLayer.Children.Clear();
            if (t >= clickTime && t < clickTime + 0.35)
            {
                overlayLayer.Children.Add(StageRenderer.BuildClickRipple(target.X, target.Y, (t - clickTime) / 0.35));
            }

            cursorLayer.Children.Clear();
            cursorLayer.Children.Add(StageRenderer.BuildCursor(cursorX, cursorY));

            byte[] bgra = StageRenderer.RenderFrameBgra(stage, width, height);
            int delayCs = (f % 3 == 2) ? 4 : 3;
            frames.Add(new GifFrame(bgra, delayCs));
        }

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "bored-walking.gif");
        var encoded = GifEncoder.SaveAnimatedGif(outPath, width, height, frames);
        MaybeWritePreview(ctx, "bored-walking.png", width, height, encoded, [22, 62, 114, 148]);
        return new SceneResult(outPath, width, height, frames.Count);
    }

    private static SceneResult RenderArcherAnimations(SceneContext ctx)
    {
        const int width = 660;
        const int height = 260;
        const int totalFrames = 150; // 6.00 s at 25 fps
        const double fps = 25.0;
        const double dt = 1.0 / fps;

        var stage = new Canvas
        {
            Width = width,
            Height = height,
            Background = StageRenderer.CreateFrozenBrush("#0F172A")
        };

        var card1Archer = CharacterRegistry.Create(ctx.CharacterId);
        var card2Archer = CharacterRegistry.Create(ctx.CharacterId);
        var card3Archer = CharacterRegistry.Create(ctx.CharacterId);

        var (card1, sub1, card1Box, card1BaseLeft) = BuildShowcaseCard("Idle & Bored", "#38BDF8", card1Archer, 148);
        var (card2, sub2, _, _) = BuildShowcaseCard("Aim, Draw & Shoot", "#F4D35E", card2Archer, 148);
        var (card3, sub3, _, _) = BuildShowcaseCard("Quiver Reload", "#2A9D8F", card3Archer, 148);
        var (card1W, _) = CharacterStageSize(card1Archer, 148);

        Canvas.SetLeft(card1, 14);
        Canvas.SetTop(card1, 14);
        Canvas.SetLeft(card2, 228);
        Canvas.SetTop(card2, 14);
        Canvas.SetLeft(card3, 442);
        Canvas.SetTop(card3, 14);

        stage.Children.Add(card1);
        stage.Children.Add(card2);
        stage.Children.Add(card3);

        // Optional flying arrow inside card 2 during recoil
        var card2Canvas = (Canvas)card2.Child;
        var card2Arrow = new DetachedArrow(card2Archer.CreateProjectileVisual(), 0.0);
        card2Arrow.SetVisible(false);
        card2Canvas.Children.Add(card2Arrow.RootCanvas);

        double prevC1Offset = 0.0;
        double c1WalkPhase = 0.0;
        var frames = new List<GifFrame>(totalFrames);

        for (int f = 0; f < totalFrames; f++)
        {
            double t = f * dt;

            // Card 1: Idle, Bored & Walk cycle (6.00 s)
            CharacterActivity c1Act;
            double c1ActTime;
            string c1Caption;
            bool c1Blink = t >= 0.42 && t <= 0.54;
            bool c1FacingLeft = false;
            double c1OffsetX = 0.0;
            double c1WalkAmt = 0.0;
            if (t < 0.85)
            {
                c1Act = CharacterActivity.Idle;
                c1ActTime = t;
                c1Caption = "Breathing & blinking";
            }
            else if (t < 1.35)
            {
                c1Act = CharacterActivity.BoredLookLeft;
                c1ActTime = t - 0.85;
                c1Caption = "Looking left";
            }
            else if (t < 1.85)
            {
                c1Act = CharacterActivity.BoredLookRight;
                c1ActTime = t - 1.35;
                c1Caption = "Looking right";
            }
            else if (t < 2.70)
            {
                c1Act = CharacterActivity.BoredFootTap;
                c1ActTime = t - 1.85;
                c1Caption = "Foot tapping";
            }
            else if (t < 3.75)
            {
                c1Act = CharacterActivity.BoredYawn;
                c1ActTime = t - 2.70;
                c1Caption = "Yawning";
            }
            else if (t < 4.65)
            {
                double p = (t - 3.75) / 0.90;
                c1OffsetX = StageRenderer.Lerp(0.0, 18.0, p);
                c1FacingLeft = false;
                c1Act = CharacterActivity.BoredWalk;
                c1ActTime = t - 3.75;
                c1WalkAmt = 1.0;
                c1Caption = "Walking side-to-side";
            }
            else if (t < 4.90)
            {
                c1OffsetX = 18.0;
                c1FacingLeft = false;
                c1Act = CharacterActivity.Idle;
                c1ActTime = t - 4.65;
                c1WalkAmt = 0.0;
                c1Caption = "Walking side-to-side";
            }
            else if (t < 5.80)
            {
                double p = (t - 4.90) / 0.90;
                c1OffsetX = StageRenderer.Lerp(18.0, 0.0, p);
                c1FacingLeft = true;
                c1Act = CharacterActivity.BoredWalk;
                c1ActTime = t - 4.90;
                c1WalkAmt = 1.0;
                c1Caption = "Walking side-to-side";
            }
            else
            {
                c1OffsetX = 0.0;
                c1FacingLeft = false;
                c1Act = CharacterActivity.Idle;
                c1ActTime = t - 5.80;
                c1WalkAmt = 0.0;
                c1Caption = "Breathing & blinking";
            }

            if (c1WalkAmt > 0.0)
            {
                double step = Math.Abs(c1OffsetX - prevC1Offset);
                double logicalStep = (step / Math.Max(1.0, card1W)) * card1Archer.LogicalWidth;
                c1WalkPhase = (c1WalkPhase + (logicalStep / 25.0) * (2.0 * Math.PI)) % (2.0 * Math.PI);
            }
            else
            {
                c1WalkPhase = 0.0;
            }
            prevC1Offset = c1OffsetX;
            Canvas.SetLeft(card1Box, card1BaseLeft + c1OffsetX);

            sub1.Text = c1Caption;
            card1Archer.Update(new CharacterRenderState(
                0.0,
                c1FacingLeft,
                0,
                0,
                c1Act,
                c1ActTime,
                t,
                c1Blink,
                0.0,
                c1WalkPhase,
                c1WalkAmt));

            // Card 2: Two Aim / Draw / Recoil cycles at different angles (3.0 s each)
            double c2Cycle = t % 3.0;
            double c2Aim = t < 3.0 ? -0.45 : 0.12;
            CharacterActivity c2Act;
            double c2Draw = 0.0;
            double c2Recoil = 0.0;
            string c2Caption;
            if (c2Cycle < 0.6)
            {
                c2Act = CharacterActivity.Aiming;
                c2Caption = "Aiming";
                card2Arrow.SetVisible(false);
            }
            else if (c2Cycle < 1.45)
            {
                c2Act = CharacterActivity.Drawing;
                c2Draw = (c2Cycle - 0.6) / 0.85;
                c2Caption = "Drawing bowstring";
                card2Arrow.SetVisible(false);
            }
            else if (c2Cycle < 2.10)
            {
                c2Act = CharacterActivity.Recoil;
                c2Recoil = (c2Cycle - 1.45) / 0.65;
                c2Caption = "Release & recoil";

                double elapsed = c2Cycle - 1.45;
                Point localSpawn = card2Archer.GetProjectileSpawnLocal();
                Point stageSpawn = MapCharacterLocalToStage(card2Archer, 34, 48, 148, localSpawn);
                double speed = 260.0;
                double ax = stageSpawn.X + Math.Cos(c2Aim) * speed * elapsed;
                double ay = stageSpawn.Y + Math.Sin(c2Aim) * speed * elapsed;
                bool insideCard = ax > 0 && ax < 204 && ay > 0 && ay < 232;
                card2Arrow.SetVisible(insideCard);
                card2Arrow.Rotate.Angle = c2Aim * 180.0 / Math.PI;
                card2Arrow.SetTipPosition(ax, ay);
            }
            else
            {
                c2Act = CharacterActivity.Aiming;
                c2Caption = "Following target";
                card2Arrow.SetVisible(false);
            }
            sub2.Text = c2Caption;
            card2Archer.Update(new CharacterRenderState(c2Aim, FacingLeft: false, c2Draw, c2Recoil, c2Act, c2Cycle, t, false));

            // Card 3: 3-phase Quiver Reload loop (twice over 6.0 s)
            double c3Cycle = t % 3.0;
            if (c3Cycle < 2.1)
            {
                double rp = c3Cycle / 2.1;
                sub3.Text = rp < 0.28 ? "1. Reach to quiver"
                    : rp < 0.60 ? "2. Pull arrow out"
                    : "3. Nock on string";
                card3Archer.Update(new CharacterRenderState(-0.15, FacingLeft: false, 0, 0, CharacterActivity.Reloading, c3Cycle, t, false, rp));
            }
            else
            {
                sub3.Text = "Ready!";
                card3Archer.Update(new CharacterRenderState(-0.15, FacingLeft: false, 0, 0, CharacterActivity.Aiming, c3Cycle - 2.1, t, false, 0.0));
            }

            byte[] bgra = StageRenderer.RenderFrameBgra(stage, width, height);
            frames.Add(new GifFrame(bgra, 4)); // 25 fps
        }

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "archer-animations.gif");
        var encoded = GifEncoder.SaveAnimatedGif(outPath, width, height, frames);
        MaybeWritePreview(ctx, "archer-animations.png", width, height, encoded, [26, 55, 80, 110]);
        return new SceneResult(outPath, width, height, frames.Count);
    }

    private static (Border Card, TextBlock Subtitle, Viewbox CharacterBox, double BaseCharLeft) BuildShowcaseCard(
        string title,
        string accentHex,
        ICharacterVisual character,
        double charHeight)
    {
        var canvas = new Canvas { Width = 204, Height = 232, ClipToBounds = true };

        var badge = StageRenderer.BuildPillBadge(title, accentHex, 11.2);
        Canvas.SetLeft(badge, 12);
        Canvas.SetTop(badge, 12);
        canvas.Children.Add(badge);

        var (cw, _) = CharacterStageSize(character, charHeight);
        double baseCharLeft = (204 - cw) * 0.5;
        var viewbox = WrapCharacter(character, charHeight);
        Canvas.SetLeft(viewbox, baseCharLeft);
        Canvas.SetTop(viewbox, 48);
        canvas.Children.Add(viewbox);

        var subtitle = new TextBlock
        {
            Width = 188,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.5,
            Foreground = StageRenderer.CreateFrozenBrush("#CBD5E1")
        };
        Canvas.SetLeft(subtitle, 8);
        Canvas.SetTop(subtitle, 203);
        canvas.Children.Add(subtitle);

        var card = new Border
        {
            Width = 204,
            Height = 232,
            CornerRadius = new CornerRadius(10),
            Background = StageRenderer.CreateFrozenBrush("#1E293B"),
            BorderBrush = StageRenderer.CreateFrozenBrush("#334155"),
            BorderThickness = new Thickness(1),
            Child = canvas
        };

        return (card, subtitle, viewbox, baseCharLeft);
    }

    private static SceneResult RenderImpactCloseup(SceneContext ctx)
    {
        const int width = 640;
        const int height = 250;

        var stage = new Canvas
        {
            Width = width,
            Height = height,
            Background = StageRenderer.CreateFrozenBrush("#0F172A")
        };

        var character = CharacterRegistry.Create(ctx.CharacterId);

        // Left card: On Impact (spark burst + peak wobble)
        var leftArrow = new DetachedArrow(character.CreateProjectileVisual(), -24.0 + 14.0);
        leftArrow.Projectile.SetEmbedded(true);
        leftArrow.Window.ShowScreenCrack(-24.0, seed: 7);
        leftArrow.Window.ShowImpactBurst(-24.0);
        leftArrow.Window.UpdateImpactBurst(0.15);
        var leftCard = BuildMacroCard("On Impact (Spark Burst & Wobble)", "#F4D35E", leftArrow, 3.2, 198, 128);
        Canvas.SetLeft(leftCard, 16);
        Canvas.SetTop(leftCard, 16);
        stage.Children.Add(leftCard);

        // Right card: Settled Embedded & Screen Rupture
        var rightArrow = new DetachedArrow(character.CreateProjectileVisual(), -24.0);
        rightArrow.Projectile.SetEmbedded(true);
        rightArrow.Window.ShowScreenCrack(-24.0, seed: 7);
        rightArrow.Window.HideImpactBurst();
        var rightCard = BuildMacroCard("Embedded & Screen Rupture", "#2A9D8F", rightArrow, 3.2, 198, 128);
        Canvas.SetLeft(rightCard, 326);
        Canvas.SetTop(rightCard, 16);
        stage.Children.Add(rightCard);

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "impact-closeup.png");
        StageRenderer.SavePng(outPath, stage, width, height, scale: 2);
        return new SceneResult(outPath, width * 2, height * 2, 1);
    }

    private static FrameworkElement BuildMacroCard(
        string title,
        string accentHex,
        DetachedArrow arrow,
        double zoom,
        double focusX,
        double focusY)
    {
        var canvas = new Canvas { Width = 298, Height = 218, ClipToBounds = true };

        // Subtle grid lines so macro scale reads clearly.
        var gridBrush = StageRenderer.CreateFrozenBrush("#E2E8F0");
        for (int gx = 24; gx < 298; gx += 24)
        {
            canvas.Children.Add(new Line { X1 = gx, Y1 = 0, X2 = gx, Y2 = 218, Stroke = gridBrush, StrokeThickness = 1 });
        }
        for (int gy = 24; gy < 218; gy += 24)
        {
            canvas.Children.Add(new Line { X1 = 0, Y1 = gy, X2 = 298, Y2 = gy, Stroke = gridBrush, StrokeThickness = 1 });
        }

        // Scale the real ArrowWindow canvas around its tip (50, 50) -> (focusX, focusY).
        var zoomLayer = new Canvas
        {
            Width = 100,
            Height = 100,
            RenderTransform = new ScaleTransform(zoom, zoom, ArrowWindow.CenterX, ArrowWindow.CenterY)
        };
        Canvas.SetLeft(arrow.RootCanvas, 0);
        Canvas.SetTop(arrow.RootCanvas, 0);
        zoomLayer.Children.Add(arrow.RootCanvas);

        Canvas.SetLeft(zoomLayer, focusX - ArrowWindow.CenterX);
        Canvas.SetTop(zoomLayer, focusY - ArrowWindow.CenterY);
        canvas.Children.Add(zoomLayer);

        var badge = StageRenderer.BuildPillBadge(title, accentHex, 11.2);
        Canvas.SetLeft(badge, 12);
        Canvas.SetTop(badge, 12);
        canvas.Children.Add(badge);

        return new Border
        {
            Width = 298,
            Height = 218,
            CornerRadius = new CornerRadius(10),
            Background = StageRenderer.CreateFrozenBrush("#F8FAFC"),
            BorderBrush = StageRenderer.CreateFrozenBrush("#334155"),
            BorderThickness = new Thickness(1.2),
            Child = canvas
        };
    }

    private static SceneResult RenderContextMenu(SceneContext ctx)
    {
        const int width = 640;
        const int height = 450;

        var stage = StageRenderer.BuildDesktopBackdrop(width, height, includeTaskbar: true);

        var archer = CharacterRegistry.Create(ctx.CharacterId);
        archer.Update(new CharacterRenderState(0.0, FacingLeft: false, 0, 0, CharacterActivity.Idle, 0.2, 0.2, false));
        var archerBox = WrapCharacter(archer, 118.0);
        Canvas.SetLeft(archerBox, 38);
        Canvas.SetTop(archerBox, 288);
        stage.Children.Add(archerBox);

        var dummyCallbacks = new MenuCallbacks
        {
            TogglePause = () => { },
            ToggleShootOnClick = () => { },
            ToggleRandomShooting = () => { },
            ToggleWalkWhenBored = () => { },
            ToggleSound = () => { },
            SetFrequency = _ => { },
            SetSizePreset = _ => { },
            SetCharacter = _ => { },
            ToggleStickToWindows = () => { },
            SetArrowLifetimeSeconds = _ => { },
            SetMaxStuckArrows = _ => { },
            ClearArrows = () => { },
            ResetPosition = () => { },
            ShowAbout = () => { },
            ExitApp = () => { }
        };

        var petMenu = new PetContextMenu(dummyCallbacks, CharacterRegistry.GetAll(), "docgen");
        petMenu.SyncState(new MenuStateSnapshot(
            IsPaused: false,
            ShootOnClick: true,
            RandomShooting: true,
            WalkWhenBored: true,
            SoundEnabled: false,
            Frequency: "Normal",
            SizePreset: "Medium",
            CharacterId: ctx.CharacterId,
            StickToWindows: true,
            ArrowLifetimeSeconds: 30,
            MaxStuckArrows: 20));

        // Build crisp Windows 11-styled menu cards directly from the live PetContextMenu item tree.
        var mainCard = BuildMenuCard(petMenu.Menu.Items, minWidth: 182, highlightHeader: "Arrows", out double arrowsRowTop);
        double mainLeft = 178;
        double mainTop = 44;
        Canvas.SetLeft(mainCard, mainLeft);
        Canvas.SetTop(mainCard, mainTop);
        stage.Children.Add(mainCard);

        var arrowsItem = petMenu.Menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, "Arrows"));
        if (arrowsItem is not null)
        {
            var arrowsCard = BuildMenuCard(arrowsItem.Items, minWidth: 162, highlightHeader: "Lifetime", out double lifetimeRowTop);
            double arrowsLeft = mainLeft + 176;
            double arrowsTop = mainTop + arrowsRowTop - 4;
            Canvas.SetLeft(arrowsCard, arrowsLeft);
            Canvas.SetTop(arrowsCard, arrowsTop);
            stage.Children.Add(arrowsCard);

            var lifetimeItem = arrowsItem.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, "Lifetime"));
            if (lifetimeItem is not null)
            {
                var lifetimeCard = BuildMenuCard(lifetimeItem.Items, minWidth: 108, highlightHeader: null, out _);
                Canvas.SetLeft(lifetimeCard, arrowsLeft + 156);
                Canvas.SetTop(lifetimeCard, arrowsTop + lifetimeRowTop - 4);
                stage.Children.Add(lifetimeCard);
            }
        }

        var caption = StageRenderer.BuildPillBadge("Shared WPF Context Menu  •  Arrows Submenu Expanded", "#2A9D8F", 11);
        Canvas.SetLeft(caption, 18);
        Canvas.SetTop(caption, 14);
        stage.Children.Add(caption);

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "context-menu.png");
        StageRenderer.SavePng(outPath, stage, width, height, scale: 2);
        return new SceneResult(outPath, width * 2, height * 2, 1);
    }

    private static FrameworkElement BuildMenuCard(
        ItemCollection items,
        double minWidth,
        string? highlightHeader,
        out double highlightedRowTop)
    {
        highlightedRowTop = 0;

        var panel = new StackPanel { Margin = new Thickness(4) };
        double cursorY = 4;

        foreach (object raw in items)
        {
            if (raw is Separator)
            {
                panel.Children.Add(new Border
                {
                    Height = 1,
                    Background = StageRenderer.CreateFrozenBrush("#E2E8F0"),
                    Margin = new Thickness(6, 4, 6, 4)
                });
                cursorY += 9;
                continue;
            }

            if (raw is not MenuItem mi)
            {
                continue;
            }

            string header = mi.Header?.ToString() ?? string.Empty;
            bool isHighlighted = highlightHeader is not null && string.Equals(header, highlightHeader, StringComparison.Ordinal);
            bool hasSubmenu = mi.Items.Count > 0;

            if (isHighlighted)
            {
                highlightedRowTop = cursorY;
            }

            var row = new Grid { Height = 26 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

            if (mi.IsCheckable && mi.IsChecked)
            {
                var check = new TextBlock
                {
                    Text = "\u2713",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = StageRenderer.CreateFrozenBrush("#0F766E"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(check, 0);
                row.Children.Add(check);
            }

            var label = new TextBlock
            {
                Text = header,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.2,
                Foreground = StageRenderer.CreateFrozenBrush("#1E293B"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0)
            };
            Grid.SetColumn(label, 1);
            row.Children.Add(label);

            if (hasSubmenu)
            {
                var chevron = new TextBlock
                {
                    Text = "\u203A",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 15,
                    Foreground = StageRenderer.CreateFrozenBrush("#64748B"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -2, 0, 0)
                };
                Grid.SetColumn(chevron, 2);
                row.Children.Add(chevron);
            }

            var rowBorder = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = isHighlighted ? StageRenderer.CreateFrozenBrush("#E0F2F1") : Brushes.Transparent,
                Child = row
            };
            panel.Children.Add(rowBorder);
            cursorY += 26;
        }

        var card = new Border
        {
            MinWidth = minWidth,
            CornerRadius = new CornerRadius(8),
            Background = StageRenderer.CreateFrozenBrush("#FFFFFF", 252),
            BorderBrush = StageRenderer.CreateFrozenBrush("#CBD5E1"),
            BorderThickness = new Thickness(1),
            Child = panel
        };

        var wrapper = new Canvas();
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double cw = Math.Max(minWidth, card.DesiredSize.Width);
        double ch = card.DesiredSize.Height;
        wrapper.Width = cw;
        wrapper.Height = ch;

        var shadow = new Border
        {
            Width = cw,
            Height = ch,
            CornerRadius = new CornerRadius(8),
            Background = StageRenderer.CreateFrozenBrush("#000000", 52)
        };
        Canvas.SetLeft(shadow, 2);
        Canvas.SetTop(shadow, 5);
        wrapper.Children.Add(shadow);
        wrapper.Children.Add(card);
        return wrapper;
    }

    private static SceneResult RenderSizePresets(SceneContext ctx)
    {
        const int width = 620;
        const int height = 240;
        const double baselineY = 182.0;

        var stage = new Canvas
        {
            Width = width,
            Height = height,
            Background = StageRenderer.CreateFrozenBrush("#0F172A")
        };

        var card = new Border
        {
            Width = width - 28,
            Height = height - 28,
            CornerRadius = new CornerRadius(12),
            Background = StageRenderer.CreateFrozenBrush("#1E293B"),
            BorderBrush = StageRenderer.CreateFrozenBrush("#334155"),
            BorderThickness = new Thickness(1)
        };
        Canvas.SetLeft(card, 14);
        Canvas.SetTop(card, 14);
        stage.Children.Add(card);

        var title = StageRenderer.BuildPillBadge("Size Presets (1:1 Relative Scale)", "#38BDF8", 11.2);
        Canvas.SetLeft(title, 28);
        Canvas.SetTop(title, 26);
        stage.Children.Add(title);

        // Shared floor baseline
        stage.Children.Add(new Line
        {
            X1 = 44,
            Y1 = baselineY,
            X2 = width - 44,
            Y2 = baselineY,
            Stroke = StageRenderer.CreateFrozenBrush("#475569"),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 4 }
        });

        var presets = new (string Label, double HeightDips, double CenterX, CharacterActivity Activity, double Aim)[]
        {
            ("Small - 75 DIP", 75.0, 128.0, CharacterActivity.Idle, 0.0),
            ("Medium - 96 DIP (Default)", 96.0, 304.0, CharacterActivity.Aiming, -0.25),
            ("Large - 128 DIP", 128.0, 492.0, CharacterActivity.BoredFootTap, 0.0)
        };

        foreach (var (label, h, cx, act, aim) in presets)
        {
            var character = CharacterRegistry.Create(ctx.CharacterId);
            character.Update(new CharacterRenderState(aim, FacingLeft: false, 0, 0, act, 0.25, 0.5, false));
            var (cw, _) = CharacterStageSize(character, h);
            var box = WrapCharacter(character, h);
            Canvas.SetLeft(box, cx - cw * 0.5);
            Canvas.SetTop(box, baselineY - h);
            stage.Children.Add(box);

            var tb = new TextBlock
            {
                Text = label,
                Width = 170,
                TextAlignment = TextAlignment.Center,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = h == 96.0 ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = h == 96.0
                    ? StageRenderer.CreateFrozenBrush("#5EEAD4")
                    : StageRenderer.CreateFrozenBrush("#CBD5E1")
            };
            Canvas.SetLeft(tb, cx - 85);
            Canvas.SetTop(tb, baselineY + 12);
            stage.Children.Add(tb);
        }

        string outPath = System.IO.Path.Combine(ctx.OutputDir, "size-presets.png");
        StageRenderer.SavePng(outPath, stage, width, height, scale: 2);
        return new SceneResult(outPath, width * 2, height * 2, 1);
    }

    private static double ComputeWorldAim(
        ICharacterVisual character,
        double left,
        double top,
        double heightDips,
        Point target)
    {
        Point localSpawn = character.GetProjectileSpawnLocal();
        Point spawn = MapCharacterLocalToStage(character, left, top, heightDips, localSpawn);
        return Math.Atan2(target.Y - spawn.Y, target.X - spawn.X);
    }

    private static void SpawnArrow(
        ICharacterVisual character,
        double left,
        double top,
        double heightDips,
        Point target,
        int crackSeed,
        List<SimArrow> list,
        Canvas arrowLayer)
    {
        Point start = MapCharacterLocalToStage(character, left, top, heightDips, character.GetProjectileSpawnLocal());
        var shot = ArrowEngine.ComputeBallisticShot(start, target);
        double initAngle = Math.Atan2(shot.Vy, shot.Vx) * 180.0 / Math.PI;
        var visual = new DetachedArrow(character.CreateProjectileVisual(), initAngle);
        visual.Projectile.SetEmbedded(false);
        visual.SetTipPosition(start.X, start.Y);
        arrowLayer.Children.Add(visual.RootCanvas);

        list.Add(new SimArrow
        {
            Visual = visual,
            Shot = shot,
            BaseAngleDeg = initAngle,
            CrackSeed = crackSeed
        });
    }

    private static void UpdateSimArrows(List<SimArrow> arrows, double dt, double loopFade)
    {
        foreach (var arrow in arrows)
        {
            arrow.Visual.RootCanvas.Opacity = loopFade;

            if (!arrow.Stuck)
            {
                arrow.FlightElapsed += dt;
                if (arrow.FlightElapsed >= arrow.Shot.Duration)
                {
                    arrow.Stuck = true;
                    double impactVy = arrow.Shot.Vy + arrow.Shot.Gravity * arrow.Shot.Duration;
                    arrow.BaseAngleDeg = Math.Atan2(impactVy, arrow.Shot.Vx) * 180.0 / Math.PI;
                    arrow.Visual.Projectile.SetEmbedded(true);
                    arrow.Visual.Rotate.Angle = arrow.BaseAngleDeg;
                    arrow.Visual.SetTipPosition(arrow.Shot.Target.X, arrow.Shot.Target.Y);
                    arrow.Visual.Window.ShowScreenCrack(arrow.BaseAngleDeg, arrow.CrackSeed);
                    arrow.Visual.Window.ShowImpactBurst(arrow.BaseAngleDeg);
                    arrow.WobbleAngle = 0.0;
                    arrow.WobbleVelocity = 760.0;
                    arrow.WobbleSettled = false;
                }
                else
                {
                    double t = arrow.FlightElapsed;
                    double x = arrow.Shot.Start.X + arrow.Shot.Vx * t;
                    double y = arrow.Shot.Start.Y + arrow.Shot.Vy * t + 0.5 * arrow.Shot.Gravity * t * t;
                    double vy = arrow.Shot.Vy + arrow.Shot.Gravity * t;
                    arrow.Visual.Rotate.Angle = Math.Atan2(vy, arrow.Shot.Vx) * 180.0 / Math.PI;
                    arrow.Visual.SetTipPosition(x, y);
                }
            }
            else
            {
                arrow.StuckAge += dt;
                if (!arrow.BurstFinished)
                {
                    if (arrow.StuckAge >= ImpactBurstDurationSeconds)
                    {
                        arrow.Visual.Window.HideImpactBurst();
                        arrow.BurstFinished = true;
                    }
                    else
                    {
                        arrow.Visual.Window.UpdateImpactBurst(arrow.StuckAge / ImpactBurstDurationSeconds);
                    }
                }

                if (!arrow.WobbleSettled)
                {
                    double a = arrow.WobbleAngle;
                    double v = arrow.WobbleVelocity;
                    ArrowEngine.StepWobbleSpring(ref a, ref v, dt, out bool settled);
                    arrow.WobbleAngle = a;
                    arrow.WobbleVelocity = v;
                    arrow.WobbleSettled = settled;
                    arrow.Visual.Rotate.Angle = arrow.BaseAngleDeg + arrow.WobbleAngle;
                }
            }
        }
    }

    private static void MaybeWritePreview(
        SceneContext ctx,
        string previewFileName,
        int width,
        int height,
        GifEncodeResult encoded,
        int[] sampleIndices)
    {
        if (string.IsNullOrWhiteSpace(ctx.PreviewDir))
        {
            return;
        }

        string previewPath = System.IO.Path.Combine(ctx.PreviewDir, previewFileName);
        GifEncoder.SaveContactSheetPng(
            previewPath,
            width,
            height,
            encoded.PaletteRgb,
            encoded.CompositedIndexedFrames,
            sampleIndices);
    }
}
