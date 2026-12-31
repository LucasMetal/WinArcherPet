using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WinArcherPet.Audio;
using WinArcherPet.Characters;
using WinArcherPet.Interop;
using WinArcherPet.Settings;
using WinArcherPet.Simulation;
using WinArcherPet.Windows;

namespace WinArcherPet;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\WinArcherPet.SingleInstance";
    private const double IdleBoredThresholdSeconds = 4.5;
    private const double RandomDrawDurationSeconds = 0.30;
    private const double ClickDrawDurationSeconds = 0.14;
    private const double RecoilDurationSeconds = 0.18;
    private const double ReloadDurationSeconds = 0.48;
    private const double ClickCooldownSeconds = 0.24;
    private const double BlinkDurationSeconds = 0.12;
    private const long MenuCloseClickGraceMs = 200;

    private readonly Random _rng = new();
    private readonly Stopwatch _frameClock = new();
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;

    private AppSettings _settings = new();
    private SoundEffects? _soundEffects;
    private ArcherWindow? _archerWindow;
    private AboutWindow? _aboutWindow;
    private ArrowEngine? _arrowEngine;
    private GlobalMouseHook? _mouseHook;
    private TrayIconManager? _trayIcon;
    private DispatcherTimer? _resumeAudioResetTimer;

    private bool _isPaused;
    private bool _isShuttingDown;
    private volatile bool _isMenuOpenFlag;
    private long _suppressClickUntilTick;
    private bool IsAnyOwnMenuOpen =>
        (_trayIcon?.IsMenuOpen == true) || (_archerWindow?.IsContextMenuOpen == true);
    private double _lastFrameSeconds;
    private double _totalTime;

    // Shot & animation state
    private bool _isDrawing;
    private double _drawElapsed;
    private double _drawDuration;
    private bool _isClickShot;
    private Point _clickTargetScreenPx;

    private bool _isRecoiling;
    private double _recoilElapsed;

    private bool _isReloading;
    private double _reloadElapsed;

    private double _timeSinceLastShot = 10.0; // Start calm so he looks around naturally right away.
    private double _nextRandomShotTimer = 5.0;
    private double _clickCooldownTimer;

    private double _worldAimAngleRad;
    private bool _facingLeft = true; // Lower-right default faces inward toward the desktop.

    // Bored & blink state
    private CharacterActivity _boredActivity = CharacterActivity.Idle;
    private double _boredActivityTime;
    private double _boredNextSwitchTime = 3.5;

    private bool _isBlinking;
    private double _blinkTimer = 3.0;
    private double _blinkElapsed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => string.Equals(a, "--verify", StringComparison.OrdinalIgnoreCase)))
        {
            int exitCode = RunHeadlessVerification();
            Shutdown(exitCode);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--debug-menu", StringComparison.OrdinalIgnoreCase)))
        {
            MenuDebugLog.Enabled = true;
            MenuDebugLog.Init();
        }

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            MenuDebugLog.Write("Another WinArcherPet instance is already running; exiting.");
            Shutdown(0);
            return;
        }

        _settings = AppSettings.Load();
        MenuDebugLog.Write($"Startup settings: SoundEnabled={_settings.SoundEnabled}, StickToWindows={_settings.StickToWindows}, Lifetime={_settings.ArrowLifetimeSeconds}");

        _soundEffects = new SoundEffects
        {
            Enabled = _settings.SoundEnabled
        };

        _arrowEngine = new ArrowEngine
        {
            StickHoldSeconds = _settings.ArrowLifetimeSeconds
        };
        _arrowEngine.SetStickToWindows(_settings.StickToWindows);
        _arrowEngine.SetMaxStuckArrows(_settings.MaxStuckArrows);
        _arrowEngine.OnArrowStick += () => _soundEffects?.PlayArrowStick();
        _arrowEngine.OnArrowPop += () => _soundEffects?.PlayArrowPop();

        _archerWindow = new ArcherWindow();
        var character = CharacterRegistry.Create(_settings.CharacterId);
        _settings.CharacterId = character.Id;
        _archerWindow.SetCharacter(character, _settings.GetTargetHeightDips());

        bool hasSavedPos = _settings.WindowLeft.HasValue && _settings.WindowTop.HasValue;
        if (!hasSavedPos)
        {
            _archerWindow.PositionDefault();
        }

        _archerWindow.PositionChanged += OnArcherPositionChanged;

        var callbacks = new MenuCallbacks
        {
            TogglePause = TogglePause,
            ToggleShootOnClick = ToggleShootOnClick,
            ToggleRandomShooting = ToggleRandomShooting,
            ToggleSound = ToggleSound,
            SetFrequency = SetFrequency,
            SetSizePreset = SetSizePreset,
            SetCharacter = SetCharacter,
            ToggleStickToWindows = ToggleStickToWindows,
            SetArrowLifetimeSeconds = SetArrowLifetimeSeconds,
            SetMaxStuckArrows = SetMaxStuckArrows,
            ClearArrows = ClearArrows,
            ResetPosition = ResetPosition,
            ShowAbout = ShowAbout,
            ExitApp = RequestExit
        };

        var descriptors = CharacterRegistry.GetAll();
        _archerWindow.AttachMenu(callbacks, descriptors);
        _trayIcon = new TrayIconManager(callbacks, descriptors);
        _archerWindow.MenuOpened += OnOwnMenuOpened;
        _archerWindow.MenuClosed += OnOwnMenuClosed;
        _trayIcon.MenuOpened += OnOwnMenuOpened;
        _trayIcon.MenuClosed += OnOwnMenuClosed;
        SyncAllMenus();

        _archerWindow.Show();

        if (hasSavedPos)
        {
            _archerWindow.SetPositionPx(
                (int)Math.Round(_settings.WindowLeft!.Value),
                (int)Math.Round(_settings.WindowTop!.Value));
        }
        else
        {
            _archerWindow.ClampToVirtualScreen();
        }

        _mouseHook = new GlobalMouseHook(Dispatcher);
        _mouseHook.ShouldSuppressClick = ShouldSuppressClickShot;
        _mouseHook.LeftClick += OnGlobalLeftClick;
        _mouseHook.Start();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        ScheduleNextRandomShot();
        _frameClock.Start();
        _lastFrameSeconds = _frameClock.Elapsed.TotalSeconds;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_isShuttingDown || _archerWindow is null || _arrowEngine is null)
        {
            return;
        }

        double nowSeconds = _frameClock.Elapsed.TotalSeconds;
        double dt = nowSeconds - _lastFrameSeconds;
        _lastFrameSeconds = nowSeconds;

        if (dt <= 0.0)
        {
            return;
        }

        dt = Math.Min(dt, 0.1);
        _totalTime += dt;

        if (_clickCooldownTimer > 0.0)
        {
            _clickCooldownTimer = Math.Max(0.0, _clickCooldownTimer - dt);
        }

        _arrowEngine.Update(dt);

        if (_isPaused)
        {
            return;
        }

        _timeSinceLastShot += dt;
        UpdateBlink(dt);
        UpdateBoredCycle(dt);

        var character = _archerWindow.CurrentCharacter;
        if (character is null)
        {
            return;
        }

        Point aimTargetScreenPx = GetCurrentCursorScreenPx();
        if (_isDrawing && _isClickShot)
        {
            aimTargetScreenPx = _clickTargetScreenPx;
        }

        if (_settings.RandomShooting && !_isDrawing && !_isRecoiling && !_isReloading && !_archerWindow.IsDragging && !IsAnyOwnMenuOpen && !IsPointOnArcher(aimTargetScreenPx))
        {
            _nextRandomShotTimer -= dt;
            if (_nextRandomShotTimer <= 0.0)
            {
                StartRandomShot();
            }
        }

        bool isAimingActive = _isDrawing || _isRecoiling || _isReloading || _timeSinceLastShot < IdleBoredThresholdSeconds;

        if (isAimingActive && _archerWindow.TryGetScreenPointForLocal(
                new Point(character.LogicalWidth * 0.5, character.LogicalHeight * 0.55),
                out Point archerCenterPx))
        {
            double dx = aimTargetScreenPx.X - archerCenterPx.X;
            double dy = aimTargetScreenPx.Y - archerCenterPx.Y;
            if (Math.Abs(dx) > 4.0)
            {
                _facingLeft = dx < 0;
            }
            _worldAimAngleRad = Math.Atan2(dy, dx);
        }

        double drawProgress = 0.0;
        double recoilProgress = 0.0;
        double reloadProgress = 0.0;
        CharacterActivity activity = _boredActivity;

        if (_isDrawing && (IsAnyOwnMenuOpen || (!_isClickShot && IsPointOnArcher(aimTargetScreenPx))))
        {
            _isDrawing = false;
            _drawElapsed = 0.0;
        }

        if (_isDrawing)
        {
            _drawElapsed += dt;
            drawProgress = Math.Clamp(_drawElapsed / _drawDuration, 0.0, 1.0);
            activity = CharacterActivity.Drawing;

            if (_drawElapsed >= _drawDuration)
            {
                _isDrawing = false;
                _isRecoiling = true;
                _recoilElapsed = 0.0;
                FireArrowAtScreenPoint(aimTargetScreenPx);
            }
        }
        else if (_isRecoiling)
        {
            _recoilElapsed += dt;
            recoilProgress = Math.Clamp(_recoilElapsed / RecoilDurationSeconds, 0.0, 1.0);
            activity = CharacterActivity.Recoil;

            if (_recoilElapsed >= RecoilDurationSeconds)
            {
                _isRecoiling = false;
                _isReloading = true;
                _reloadElapsed = 0.0;
            }
        }
        else if (_isReloading)
        {
            _reloadElapsed += dt;
            reloadProgress = Math.Clamp(_reloadElapsed / ReloadDurationSeconds, 0.0, 1.0);
            activity = CharacterActivity.Reloading;

            if (_reloadElapsed >= ReloadDurationSeconds)
            {
                _isReloading = false;
            }
        }
        else if (isAimingActive)
        {
            activity = CharacterActivity.Aiming;
        }

        character.Update(new CharacterRenderState(
            WorldAimAngleRad: _worldAimAngleRad,
            FacingLeft: _facingLeft,
            DrawProgress: drawProgress,
            RecoilProgress: recoilProgress,
            Activity: activity,
            ActivityTime: _boredActivityTime,
            TotalTime: _totalTime,
            IsBlinking: _isBlinking,
            ReloadProgress: reloadProgress));
    }

    // Shooting is currently paused while either own menu is open (including cancelling
    // in-progress draws and suppressing menu clicks). Possible future change: allow
    // random/background shooting to continue while a menu is open, since ArrowWindow now
    // swallows WM_DPICHANGED during menu-open state so flying/falling arrows will not
    // steal focus (only clicks on or dismissing the menu would still need suppression).
    private void OnOwnMenuOpened()
    {
        _isMenuOpenFlag = true;
        ArrowWindow.SuppressDpiChange = true;
        if (_isDrawing)
        {
            _isDrawing = false;
            _drawElapsed = 0.0;
        }
    }

    private void OnOwnMenuClosed()
    {
        bool stillOpen = IsAnyOwnMenuOpen;
        _isMenuOpenFlag = stillOpen;
        ArrowWindow.SuppressDpiChange = stillOpen;
        if (!stillOpen)
        {
            Volatile.Write(ref _suppressClickUntilTick, Environment.TickCount64 + MenuCloseClickGraceMs);
        }
    }

    private bool IsPointOnArcher(Point screenPx)
    {
        return _archerWindow is not null &&
               _archerWindow.ContainsScreenPoint((int)Math.Round(screenPx.X), (int)Math.Round(screenPx.Y));
    }

    private bool ShouldSuppressClickShot(int screenX, int screenY)
    {
        return _isMenuOpenFlag ||
               Environment.TickCount64 < Volatile.Read(ref _suppressClickUntilTick) ||
               (_archerWindow is not null && (_archerWindow.IsDragging || _archerWindow.ContainsScreenPoint(screenX, screenY)));
    }

    private void OnGlobalLeftClick(int screenX, int screenY)
    {
        if (_isPaused || _isShuttingDown || !_settings.ShootOnClick || _archerWindow is null || IsAnyOwnMenuOpen || ShouldSuppressClickShot(screenX, screenY))
        {
            return;
        }

        if (_clickCooldownTimer > 0.0)
        {
            return;
        }

        _clickCooldownTimer = ClickCooldownSeconds;
        _clickTargetScreenPx = new Point(screenX, screenY);
        _isClickShot = true;
        _isDrawing = true;
        _isRecoiling = false;
        _isReloading = false;
        _drawElapsed = 0.0;
        _drawDuration = ClickDrawDurationSeconds;
        _timeSinceLastShot = 0.0;
        ScheduleNextRandomShot();
    }

    private void StartRandomShot()
    {
        _isClickShot = false;
        _isDrawing = true;
        _isRecoiling = false;
        _drawElapsed = 0.0;
        _drawDuration = RandomDrawDurationSeconds;
        _timeSinceLastShot = 0.0;
        ScheduleNextRandomShot();
    }

    private void FireArrowAtScreenPoint(Point targetScreenPx)
    {
        if (_archerWindow is null || _arrowEngine is null)
        {
            return;
        }

        var character = _archerWindow.CurrentCharacter;
        if (character is null)
        {
            return;
        }

        Point spawnLocal = character.GetProjectileSpawnLocal();
        if (!_archerWindow.TryGetScreenPointForLocal(spawnLocal, out Point spawnScreenPx))
        {
            return;
        }

        if (IsAnyOwnMenuOpen || IsPointOnArcher(targetScreenPx))
        {
            return;
        }

        var arrowVisual = character.CreateProjectileVisual();
        _arrowEngine.SpawnArrow(spawnScreenPx, targetScreenPx, arrowVisual);
        _timeSinceLastShot = 0.0;
        _soundEffects?.PlayBowRelease();
    }

    private void UpdateBlink(double dt)
    {
        if (_isBlinking)
        {
            _blinkElapsed += dt;
            if (_blinkElapsed >= BlinkDurationSeconds)
            {
                _isBlinking = false;
                _blinkTimer = 2.5 + _rng.NextDouble() * 3.5;
            }
        }
        else
        {
            _blinkTimer -= dt;
            if (_blinkTimer <= 0.0)
            {
                _isBlinking = true;
                _blinkElapsed = 0.0;
            }
        }
    }

    private void UpdateBoredCycle(double dt)
    {
        _boredActivityTime += dt;
        if (_timeSinceLastShot < IdleBoredThresholdSeconds)
        {
            return;
        }

        if (_boredActivityTime >= _boredNextSwitchTime)
        {
            _boredActivityTime = 0.0;
            _boredNextSwitchTime = 3.0 + _rng.NextDouble() * 2.2;
            _boredActivity = PickNextBoredActivity();
        }
    }

    private CharacterActivity PickNextBoredActivity()
    {
        int roll = _rng.Next(100);
        if (roll < 28) return CharacterActivity.Idle;
        if (roll < 50) return CharacterActivity.BoredLookLeft;
        if (roll < 72) return CharacterActivity.BoredLookRight;
        if (roll < 88) return CharacterActivity.BoredFootTap;
        return CharacterActivity.BoredYawn;
    }

    private void ScheduleNextRandomShot()
    {
        var (minSec, maxSec) = _settings.GetRandomShotIntervalRange();
        _nextRandomShotTimer = minSec + _rng.NextDouble() * (maxSec - minSec);
    }

    private static Point GetCurrentCursorScreenPx()
    {
        if (NativeMethods.GetCursorPos(out var pt))
        {
            return new Point(pt.X, pt.Y);
        }

        return new Point(0, 0);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _archerWindow?.ClampToVirtualScreen();
            _soundEffects?.ResetPools();
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            Dispatcher.BeginInvoke(() => _soundEffects?.ResetPools());
        }
        else if (e.Mode == PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_isShuttingDown)
                {
                    return;
                }

                _soundEffects?.ResetPools();
                ScheduleDelayedAudioReset();
            });
        }
    }

    private void ScheduleDelayedAudioReset()
    {
        _resumeAudioResetTimer?.Stop();
        _resumeAudioResetTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _resumeAudioResetTimer.Tick += (_, _) =>
        {
            _resumeAudioResetTimer?.Stop();
            _resumeAudioResetTimer = null;
            if (!_isShuttingDown)
            {
                _soundEffects?.ResetPools();
            }
        };
        _resumeAudioResetTimer.Start();
    }

    private void OnArcherPositionChanged(double leftPx, double topPx)
    {
        _settings.WindowLeft = leftPx;
        _settings.WindowTop = topPx;
        _settings.Save();
    }

    private void TogglePause()
    {
        _isPaused = !_isPaused;
        if (_isPaused)
        {
            _isDrawing = false;
            _isRecoiling = false;
            _isReloading = false;
        }
        SyncAllMenus();
    }

    private void ToggleShootOnClick()
    {
        _settings.ShootOnClick = !_settings.ShootOnClick;
        _settings.Save();
        SyncAllMenus();
    }

    private void ToggleRandomShooting()
    {
        _settings.RandomShooting = !_settings.RandomShooting;
        _settings.Save();
        ScheduleNextRandomShot();
        SyncAllMenus();
    }

    private void ToggleSound()
    {
        _settings.SoundEnabled = !_settings.SoundEnabled;
        if (_soundEffects is not null)
        {
            _soundEffects.Enabled = _settings.SoundEnabled;
        }
        _settings.Save();
        SyncAllMenus();
    }

    private void SetFrequency(string frequency)
    {
        _settings.Frequency = frequency;
        _settings.Normalize();
        _settings.Save();
        ScheduleNextRandomShot();
        SyncAllMenus();
    }

    private void SetSizePreset(string sizePreset)
    {
        _settings.SizePreset = sizePreset;
        _settings.Normalize();
        _archerWindow?.ApplySize(_settings.GetTargetHeightDips());
        if (_archerWindow is not null && _archerWindow.TryGetPositionPx(out int leftPx, out int topPx))
        {
            _settings.WindowLeft = leftPx;
            _settings.WindowTop = topPx;
        }
        _settings.Save();
        SyncAllMenus();
    }

    private void SetCharacter(string characterId)
    {
        var newCharacter = CharacterRegistry.Create(characterId);
        _settings.CharacterId = newCharacter.Id;
        _archerWindow?.SetCharacter(newCharacter, _settings.GetTargetHeightDips());
        _settings.Save();
        SyncAllMenus();
    }

    private void ToggleStickToWindows()
    {
        _settings.StickToWindows = !_settings.StickToWindows;
        _arrowEngine?.SetStickToWindows(_settings.StickToWindows);
        _settings.Save();
        SyncAllMenus();
    }

    private void SetArrowLifetimeSeconds(int seconds)
    {
        _settings.ArrowLifetimeSeconds = seconds;
        _settings.Normalize();
        if (_arrowEngine is not null)
        {
            _arrowEngine.StickHoldSeconds = _settings.ArrowLifetimeSeconds;
        }
        _settings.Save();
        SyncAllMenus();
    }

    private void SetMaxStuckArrows(int maxCount)
    {
        _settings.MaxStuckArrows = maxCount;
        _settings.Normalize();
        _arrowEngine?.SetMaxStuckArrows(_settings.MaxStuckArrows);
        _settings.Save();
        SyncAllMenus();
    }

    private void ClearArrows()
    {
        _arrowEngine?.DropAllArrows();
    }

    private void ResetPosition()
    {
        if (_archerWindow is null)
        {
            return;
        }

        _archerWindow.PositionDefault();
        if (_archerWindow.TryGetPositionPx(out int leftPx, out int topPx))
        {
            _settings.WindowLeft = leftPx;
            _settings.WindowTop = topPx;
            _settings.Save();
        }
    }

    private void SyncAllMenus()
    {
        var snapshot = new MenuStateSnapshot(
            IsPaused: _isPaused,
            ShootOnClick: _settings.ShootOnClick,
            RandomShooting: _settings.RandomShooting,
            SoundEnabled: _settings.SoundEnabled,
            Frequency: _settings.Frequency,
            SizePreset: _settings.SizePreset,
            CharacterId: _settings.CharacterId,
            StickToWindows: _settings.StickToWindows,
            ArrowLifetimeSeconds: _settings.ArrowLifetimeSeconds,
            MaxStuckArrows: _settings.MaxStuckArrows);

        _archerWindow?.SyncMenuState(snapshot);
        _trayIcon?.SyncMenuState(snapshot);
    }

    private void ShowAbout()
    {
        if (_aboutWindow is not null)
        {
            if (_aboutWindow.WindowState == WindowState.Minimized)
            {
                _aboutWindow.WindowState = WindowState.Normal;
            }
            _aboutWindow.Activate();
            return;
        }

        _aboutWindow = new AboutWindow(_settings.CharacterId);
        _aboutWindow.Closed += (_, _) => _aboutWindow = null;
        _aboutWindow.Show();
        _aboutWindow.Activate();
    }

    private void RequestExit()
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _resumeAudioResetTimer?.Stop();
        _resumeAudioResetTimer = null;

        if (_ownsMutex)
        {
            if (_archerWindow is not null && _archerWindow.TryGetPositionPx(out int leftPx, out int topPx))
            {
                _settings.WindowLeft = leftPx;
                _settings.WindowTop = topPx;
                _settings.Save();
            }

            _mouseHook?.Dispose();
            _arrowEngine?.Dispose();
            _trayIcon?.Dispose();
            _soundEffects?.Dispose();
            _aboutWindow?.Close();
            _archerWindow?.Close();

            _singleInstanceMutex?.ReleaseMutex();
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static int RunHeadlessVerification()
    {
        try
        {
            // 1. Verify PerMonitorV2 DPI awareness is truly active.
            if (!NativeMethods.IsPerMonitorV2Aware())
            {
                Console.Error.WriteLine("FAIL: Process is not PerMonitorV2 DPI aware");
                return 1;
            }

            // 2. Verify ballistic shot accuracy across short, medium, and 3-screen-wide trajectories (including negative coords).
            (Point Start, Point Target)[] testCases =
            [
                (new Point(500, 500), new Point(560, 480)),       // short up-right
                (new Point(500, 500), new Point(1200, 200)),      // medium up-right
                (new Point(500, 500), new Point(100, 150)),       // up-left
                (new Point(500, 500), new Point(900, 820)),       // down-right
                (new Point(500, 500), new Point(120, 900)),       // down-left
                (new Point(500, 500), new Point(500, 100)),       // straight up
                (new Point(1850, 980), new Point(-1950, 150)),    // 3-screen-wide shot onto negative left monitor
                (new Point(-1800, 800), new Point(2000, -120))    // 3-screen-wide shot up-right from negative coords
            ];

            foreach (var (start, target) in testCases)
            {
                var shot = ArrowEngine.ComputeBallisticShot(start, target);
                double endX = shot.Start.X + shot.Vx * shot.Duration;
                double endY = shot.Start.Y + shot.Vy * shot.Duration + 0.5 * shot.Gravity * shot.Duration * shot.Duration;
                double err = Math.Sqrt(Math.Pow(endX - target.X, 2) + Math.Pow(endY - target.Y, 2));
                if (double.IsNaN(err) || err >= 0.5)
                {
                    Console.Error.WriteLine($"FAIL: Ballistic error {err:F4} for {start} -> {target}");
                    return 1;
                }
            }

            // 3. Verify lively sticking wobble oscillates cleanly and settles to 0.
            double maxPos = 0.0;
            double maxNeg = 0.0;
            for (double t = 0.0; t < ArrowEngine.WobbleDurationSeconds; t += 0.01)
            {
                double ang = ArrowEngine.ComputeWobbleAngleDeg(t);
                if (ang > maxPos) maxPos = ang;
                if (ang < maxNeg) maxNeg = ang;
            }

            if (maxPos < 10.0 || maxNeg > -10.0)
            {
                Console.Error.WriteLine($"FAIL: Wobble amplitude too weak (maxPos={maxPos:F2}, maxNeg={maxNeg:F2})");
                return 1;
            }

            double settled = ArrowEngine.ComputeWobbleAngleDeg(ArrowEngine.WobbleDurationSeconds);
            if (settled != 0.0)
            {
                Console.Error.WriteLine($"FAIL: Wobble did not settle to 0 at duration end ({settled:F4})");
                return 1;
            }

            // 4. Verify synthesized WAV bytes have valid RIFF/WAVE headers & non-zero PCM payload.
            foreach (SoundEffects.SoundKind kind in Enum.GetValues<SoundEffects.SoundKind>())
            {
                byte[] wav = SoundEffects.SynthesizeWavBytes(kind);
                if (wav.Length <= 100)
                {
                    Console.Error.WriteLine($"FAIL: WAV {kind} too short ({wav.Length} bytes)");
                    return 1;
                }

                string riff = Encoding.ASCII.GetString(wav, 0, 4);
                string wave = Encoding.ASCII.GetString(wav, 8, 4);
                string data = Encoding.ASCII.GetString(wav, 36, 4);
                if (riff != "RIFF" || wave != "WAVE" || data != "data")
                {
                    Console.Error.WriteLine($"FAIL: WAV {kind} invalid headers: {riff}/{wave}/{data}");
                    return 1;
                }

                bool hasNonZero = false;
                for (int i = 44; i < wav.Length; i++)
                {
                    if (wav[i] != 0)
                    {
                        hasNonZero = true;
                        break;
                    }
                }

                if (!hasNonZero)
                {
                    Console.Error.WriteLine($"FAIL: WAV {kind} payload is silent");
                    return 1;
                }
            }

            // 5. Verify CharacterRegistry creates archer, updates all activities, and builds projectile visual.
            var chars = CharacterRegistry.GetAll();
            if (chars.Count == 0)
            {
                Console.Error.WriteLine("FAIL: CharacterRegistry returned no characters");
                return 1;
            }

            var visual = CharacterRegistry.Create("indian_archer");
            foreach (CharacterActivity activity in Enum.GetValues<CharacterActivity>())
            {
                visual.Update(new CharacterRenderState(
                    WorldAimAngleRad: -0.4,
                    FacingLeft: activity is CharacterActivity.BoredLookLeft or CharacterActivity.Aiming,
                    DrawProgress: activity == CharacterActivity.Drawing ? 0.75 : 0.0,
                    RecoilProgress: activity == CharacterActivity.Recoil ? 0.5 : 0.0,
                    Activity: activity,
                    ActivityTime: 0.6,
                    TotalTime: 2.5,
                    IsBlinking: activity == CharacterActivity.Idle,
                    ReloadProgress: activity == CharacterActivity.Reloading ? 0.5 : 0.0));
            }

            foreach (double rp in new[] { 0.0, 0.2, 0.5, 0.85, 1.0 })
            {
                visual.Update(new CharacterRenderState(
                    WorldAimAngleRad: -0.35,
                    FacingLeft: true,
                    DrawProgress: 0.0,
                    RecoilProgress: 0.0,
                    Activity: CharacterActivity.Reloading,
                    ActivityTime: 0.2,
                    TotalTime: 3.0 + rp,
                    IsBlinking: false,
                    ReloadProgress: rp));
            }

            Point spawn = visual.GetProjectileSpawnLocal();
            if (double.IsNaN(spawn.X) || double.IsNaN(spawn.Y))
            {
                Console.Error.WriteLine("FAIL: Projectile spawn returned NaN");
                return 1;
            }

            var projectile = visual.CreateProjectileVisual();
            if (projectile is null || projectile.RootVisual is null)
            {
                Console.Error.WriteLine("FAIL: CreateProjectileVisual returned null");
                return 1;
            }

            projectile.SetEmbedded(true);
            projectile.SetEmbedded(false);

            // 6. Verify AppSettings JSON round-trip.
            var original = new AppSettings
            {
                CharacterId = "indian_archer",
                ShootOnClick = false,
                RandomShooting = true,
                SoundEnabled = true,
                Frequency = "Frequent",
                SizePreset = "Large",
                StickToWindows = false,
                ArrowLifetimeSeconds = 0,
                MaxStuckArrows = 30,
                WindowLeft = -1234.0,
                WindowTop = 678.0
            };
            var roundTripped = AppSettings.FromJson(original.ToJson());
            if (roundTripped.CharacterId != original.CharacterId ||
                roundTripped.ShootOnClick != original.ShootOnClick ||
                roundTripped.RandomShooting != original.RandomShooting ||
                roundTripped.SoundEnabled != original.SoundEnabled ||
                roundTripped.Frequency != original.Frequency ||
                roundTripped.SizePreset != original.SizePreset ||
                roundTripped.StickToWindows != original.StickToWindows ||
                roundTripped.ArrowLifetimeSeconds != original.ArrowLifetimeSeconds ||
                roundTripped.MaxStuckArrows != original.MaxStuckArrows ||
                roundTripped.WindowLeft != original.WindowLeft ||
                roundTripped.WindowTop != original.WindowTop)
            {
                Console.Error.WriteLine("FAIL: AppSettings JSON round-trip mismatch");
                return 1;
            }

            // 7. Verify spring-damper wobble swings on impact, settles cleanly, and wakes on drag impulse.
            double sAngle = 0.0;
            double sVel = 760.0;
            double sMaxPos = 0.0;
            double sMaxNeg = 0.0;
            bool sSettled = false;
            for (int step = 0; step < 108; step++) // 1.8s at 60Hz
            {
                ArrowEngine.StepWobbleSpring(ref sAngle, ref sVel, 1.0 / 60.0, out sSettled);
                if (sAngle > sMaxPos) sMaxPos = sAngle;
                if (sAngle < sMaxNeg) sMaxNeg = sAngle;
            }

            if (sMaxPos < 10.0 || sMaxNeg > -10.0 || !sSettled || sAngle != 0.0)
            {
                Console.Error.WriteLine($"FAIL: Spring wobble invalid (maxPos={sMaxPos:F2}, maxNeg={sMaxNeg:F2}, settled={sSettled}, angle={sAngle:F3})");
                return 1;
            }

            double impulse = ArrowEngine.ComputeWobbleImpulseDegPerSec(0.0, 0.0, 800.0);
            if (Math.Abs(impulse) < 50.0)
            {
                Console.Error.WriteLine($"FAIL: Drag wobble impulse too weak ({impulse:F2})");
                return 1;
            }

            sVel += impulse;
            for (int step = 0; step < 108; step++)
            {
                ArrowEngine.StepWobbleSpring(ref sAngle, ref sVel, 1.0 / 60.0, out sSettled);
            }
            if (!sSettled || sAngle != 0.0)
            {
                Console.Error.WriteLine($"FAIL: Spring wobble did not re-settle after impulse (settled={sSettled}, angle={sAngle:F3})");
                return 1;
            }

            // 8. Verify WindowTracker shake detection: steady drag & teleport keep energy 0; rapid reversals shake loose.
            var testAnchor = WindowAnchor.ForWindow(new IntPtr(12345), 10, 10, 100, 100, 96, 3.0);
            for (int i = 1; i <= 20; i++)
            {
                WindowTracker.UpdateMotionAndShake(testAnchor, 100 + i * 10, 100, 1.0 / 60.0,
                    out _, out _, out _, out _, out _, out bool shakenSteady);
                if (shakenSteady || testAnchor.ShakeEnergy != 0.0)
                {
                    Console.Error.WriteLine($"FAIL: Steady drag raised shake energy ({testAnchor.ShakeEnergy:F3})");
                    return 1;
                }
            }

            // Single-frame >220px jump (e.g. Maximize / Aero Snap) must not add shake energy.
            WindowTracker.UpdateMotionAndShake(testAnchor, 700, 100, 1.0 / 60.0,
                out _, out _, out _, out _, out _, out bool shakenTeleport);
            if (shakenTeleport || testAnchor.ShakeEnergy != 0.0)
            {
                Console.Error.WriteLine($"FAIL: Teleport jump raised shake energy ({testAnchor.ShakeEnergy:F3})");
                return 1;
            }

            // Vigorous back-and-forth shake including 0-velocity turnaround frames.
            int[] shakePositions = [700, 720, 740, 740, 718, 696, 696, 720, 744, 744, 718, 692, 692, 720, 748];
            bool everShakenLoose = false;
            for (int i = 0; i < shakePositions.Length; i++)
            {
                WindowTracker.UpdateMotionAndShake(testAnchor, shakePositions[i], 100, 1.0 / 60.0,
                    out _, out _, out _, out _, out _, out bool shaken);
                if (shaken)
                {
                    everShakenLoose = true;
                    break;
                }
            }
            if (!everShakenLoose)
            {
                Console.Error.WriteLine($"FAIL: Rapid reversals did not shake loose (energy={testAnchor.ShakeEnergy:F3})");
                return 1;
            }

            // 9. Verify WindowTracker snapshot and Screen/Desktop anchor evaluation run cleanly.
            var tracker = new WindowTracker();
            tracker.CaptureSnapshot();
            var screenAnchor = tracker.CreateAnchorAtPoint(new Point(100, 100), stickToWindows: false);
            var screenEval = tracker.EvaluateAnchor(screenAnchor, 1.0 / 60.0);
            if (screenEval.Status != AnchorStatus.Alive || screenEval.IsOccluded)
            {
                Console.Error.WriteLine("FAIL: Screen anchor evaluation unexpected");
                return 1;
            }
            var desktopAnchor = WindowAnchor.ForDesktop(new Point(100, 100));
            var desktopEval = tracker.EvaluateAnchor(desktopAnchor, 1.0 / 60.0);
            if (desktopEval.Status != AnchorStatus.Alive)
            {
                Console.Error.WriteLine("FAIL: Desktop anchor evaluation unexpected");
                return 1;
            }

            // 10. Verify shared WPF PetContextMenu constructs, syncs state, and closes cleanly.
            var dummyCallbacks = new MenuCallbacks
            {
                TogglePause = () => { },
                ToggleShootOnClick = () => { },
                ToggleRandomShooting = () => { },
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
            var testMenu = new PetContextMenu(dummyCallbacks, chars);
            if (testMenu.IsOpen || testMenu.Menu.Items.Count == 0)
            {
                Console.Error.WriteLine("FAIL: PetContextMenu initial state unexpected");
                return 1;
            }
            testMenu.SyncState(new MenuStateSnapshot(
                IsPaused: false,
                ShootOnClick: true,
                RandomShooting: true,
                SoundEnabled: false,
                Frequency: "Normal",
                SizePreset: "Medium",
                CharacterId: "indian_archer",
                StickToWindows: true,
                ArrowLifetimeSeconds: 30,
                MaxStuckArrows: 20));
            testMenu.SyncState(new MenuStateSnapshot(
                IsPaused: true,
                ShootOnClick: false,
                RandomShooting: false,
                SoundEnabled: true,
                Frequency: "Frequent",
                SizePreset: "Large",
                CharacterId: "indian_archer",
                StickToWindows: false,
                ArrowLifetimeSeconds: 0,
                MaxStuckArrows: 30));
            testMenu.Close();

            // 11. Verify AboutWindow constructs, loads XAML, and populates metadata and repo link.
            var aboutWindow = new AboutWindow("indian_archer");
            if (aboutWindow.RepoLink.NavigateUri is null ||
                !aboutWindow.VersionBadgeText.Text.StartsWith("v", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("FAIL: AboutWindow metadata or repository link unexpected");
                return 1;
            }
            aboutWindow.Close();

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL: {ex}");
            return 1;
        }
    }
}
