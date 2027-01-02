# AGENTS.md - WinArcherPet

Technical manual and project guardrails for AI coding agents and developers working in this repository.

## Stack & Requirements
- **Platform**: Windows 10 / 11
- **Runtime / SDK**: C# on .NET 10 (`net10.0-windows`), WPF (`UseWPF=true`), WinForms (`UseWindowsForms=true`, isolated strictly to `TrayIconManager.cs`)
- **Dependencies**: Zero external NuGet packages
- **DPI Model**: `PerMonitorV2` via [app.manifest](app.manifest)

## Architecture Overview
WinArcherPet is organized as a flat 2-project .NET 10 solution ([WinArcherPet.sln](WinArcherPet.sln)):
- **`WinArcherPet/`**: the desktop pet application (published for releases).
- **`WinArcher.DocGen/`**: deterministic offscreen WPF media generator referencing `WinArcherPet` to regenerate all README screenshots and GIFs into `docs/media/` (see [WinArcher.DocGen/README.md](WinArcher.DocGen/README.md)).

WinArcherPet uses a **two-tier transparent window model** operating in **Win32 physical screen pixels** under `PerMonitorV2`:

1. **Interactive Character Window** ([WinArcherPet/Windows/ArcherWindow.xaml](WinArcherPet/Windows/ArcherWindow.xaml), [WinArcherPet/Windows/ArcherWindow.xaml.cs](WinArcherPet/Windows/ArcherWindow.xaml.cs))
   - Small, borderless, `Topmost`, `AllowsTransparency="True"`, hidden from Alt+Tab and taskbar (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`).
   - Hosts the active `ICharacterVisual.RootVisual` inside a `Viewbox` sized to the chosen preset (`Small` 75, `Medium` 96, `Large` 128 height DIPs; exact unrounded width to prevent letterboxing).
   - Default placement uses `SystemParameters.WorkArea` lower-right corner so vertical taskbars on either edge are respected.
   - Maps local bow coordinates and hit-testing through `GetWindowRect` directly into physical screen pixels.

2. **Pooled Click-Through Arrow Windows** ([WinArcherPet/Windows/ArrowWindow.xaml](WinArcherPet/Windows/ArrowWindow.xaml), [WinArcherPet/Windows/ArrowWindow.xaml.cs](WinArcherPet/Windows/ArrowWindow.xaml.cs))
   - Each arrow uses a tiny `100 x 100` DIP click-through window (`WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), pooled and recycled by `ArrowEngine`.
   - Strict Z-order inside `RootCanvas`:
     1. `_crackCanvas` (bottom): jagged puncture hole, radiating dual-stroke cracks, spiderweb cross-cracks.
     2. `_projectileHost` (middle): `IProjectileVisual.RootVisual` with tip at `(0, 0)` pointing `+X`, rotated around the impact point.
     3. `_burstCanvas` (top): brief 3-line impact burst.

3. **Coordinate & Physics Pipeline**
   - `GetCursorPos`, `WH_MOUSE_LL`, `GetWindowRect`, and `SetWindowPos` all use Win32 physical screen pixels (including negative coordinates on left/top monitors).
   - [WinArcherPet/Simulation/ArrowEngine.cs](WinArcherPet/Simulation/ArrowEngine.cs) computes exact ballistic arcs (`duration` clamped to `0.12..0.85 s`, `gravity` clamped to `300..1400 px/s^2`), transitions arrows to embedded mode on impact, drives spring-damper wobble, anchors arrows to windows via `WindowTracker`, and pops loose arrows to fall under gravity (`1650 px/s^2`).

4. **Character & Projectile Abstraction**
   - [WinArcherPet/Characters/ICharacterVisual.cs](WinArcherPet/Characters/ICharacterVisual.cs) defines `ICharacterVisual`, `IProjectileVisual`, `CharacterActivity`, and `CharacterRenderState`.
   - [WinArcherPet/Characters/CharacterRegistry.cs](WinArcherPet/Characters/CharacterRegistry.cs) registers available characters and drives both the archer context menu and tray menu.
   - [WinArcherPet/Characters/IndianArcherVisual.cs](WinArcherPet/Characters/IndianArcherVisual.cs) implements the default cartoon archer (`110 x 120` logical canvas, bow shoulder at `(56, 66)`, brown quiver pouch mouth at `(18, 61)` tilted at `+68 deg`, 3-phase quiver reload animation, and hip-pivoted procedural walking that resets strictly to zero at rest).

5. **Loop, Audio & Persistence**
   - [WinArcherPet/App.xaml.cs](WinArcherPet/App.xaml.cs) runs the `Stopwatch`-timed `CompositionTarget.Rendering` loop (delta clamped `<= 0.1 s`), single-instance `Mutex`, random/click shot state machine (`ClickDraw = 0.14 s`, `RandomDraw = 0.30 s`, `Recoil = 0.18 s`, `Reload = 0.48 s`), bored idle cycle (`4.5 s` threshold), 3-zone bored waypoint roaming clamped to the current monitor's work area (`MonitorFromPoint` / `GetMonitorInfo`), blinking, and `--verify` self-test mode.
   - [WinArcherPet/Audio/SoundEffects.cs](WinArcherPet/Audio/SoundEffects.cs) synthesizes 44.1 kHz 16-bit mono PCM WAV files (`bow_release.wav`, `arrow_stick.wav`, `arrow_pop.wav`) into `%LOCALAPPDATA%\WinArcherPet\sounds\` and plays them through pooled `MediaPlayer` instances (disabled by default).
   - [WinArcherPet/Settings/AppSettings.cs](WinArcherPet/Settings/AppSettings.cs) stores JSON settings (including physical pixel `WindowLeft` / `WindowTop`) at `%LOCALAPPDATA%\WinArcherPet\settings.json`.

## File Map
- [WinArcherPet.sln](WinArcherPet.sln) - Root solution containing `WinArcherPet` and `WinArcher.DocGen`.
- [WinArcherPet/WinArcherPet.csproj](WinArcherPet/WinArcherPet.csproj) - .NET 10 WPF project configuration (`Using Remove` isolates WinForms/`System.Drawing`).
- [WinArcherPet/app.manifest](WinArcherPet/app.manifest) - Windows 10/11 compatibility and `PerMonitorV2` DPI awareness manifest.
- [WinArcherPet/app.ico](WinArcherPet/app.ico) - Multi-resolution executable icon matching the system tray arrow badge.
- [WinArcherPet/App.xaml](WinArcherPet/App.xaml) / [WinArcherPet/App.xaml.cs](WinArcherPet/App.xaml.cs) - Startup, `--verify` self-tests, render loop, shot/reload state machine, exit cleanup.
- [WinArcherPet/TrayIconManager.cs](WinArcherPet/TrayIconManager.cs) - System tray icon and menu (only file allowed to import `System.Windows.Forms` / `System.Drawing`).
- [WinArcherPet/Audio/SoundEffects.cs](WinArcherPet/Audio/SoundEffects.cs) - Procedural WAV synthesis and pooled playback.
- [WinArcherPet/Characters/ICharacterVisual.cs](WinArcherPet/Characters/ICharacterVisual.cs) - Extensible character and projectile interfaces.
- [WinArcherPet/Characters/CharacterRegistry.cs](WinArcherPet/Characters/CharacterRegistry.cs) - Character factory registry.
- [WinArcherPet/Characters/IndianArcherVisual.cs](WinArcherPet/Characters/IndianArcherVisual.cs) - Default cartoon archer visual, bow physics, and quiver reload animation.
- [WinArcherPet/Interop/NativeMethods.cs](WinArcherPet/Interop/NativeMethods.cs) - Win32 P/Invoke helpers for window styles, rects, topmost moves, virtual screen metrics, and DPI checks.
- [WinArcherPet/Interop/GlobalMouseHook.cs](WinArcherPet/Interop/GlobalMouseHook.cs) - Non-blocking `WH_MOUSE_LL` left-click listener.
- [WinArcherPet/Interop/MenuDebugLog.cs](WinArcherPet/Interop/MenuDebugLog.cs) - Opt-in `--debug-menu` logging helper.
- [WinArcherPet/Settings/AppSettings.cs](WinArcherPet/Settings/AppSettings.cs) - JSON settings load/save and normalization.
- [WinArcherPet/Simulation/ArrowEngine.cs](WinArcherPet/Simulation/ArrowEngine.cs) - Pooled `ArrowWindow` manager, ballistic solver, spring wobble, and falling arrow lifecycle.
- [WinArcherPet/Simulation/WindowTracker.cs](WinArcherPet/Simulation/WindowTracker.cs) - Window Z-order tracking, move/DPI offset scaling, occlusion, and shake detection.
- [WinArcherPet/Windows/ArcherWindow.xaml](WinArcherPet/Windows/ArcherWindow.xaml) / [WinArcherPet/Windows/ArcherWindow.xaml.cs](WinArcherPet/Windows/ArcherWindow.xaml.cs) - Draggable archer window, context menu, and pixel coordinate mapping.
- [WinArcherPet/Windows/ArrowWindow.xaml](WinArcherPet/Windows/ArrowWindow.xaml) / [WinArcherPet/Windows/ArrowWindow.xaml.cs](WinArcherPet/Windows/ArrowWindow.xaml.cs) - Tiny click-through arrow window with screen crack and impact burst layers.
- [WinArcherPet/Windows/PetContextMenu.cs](WinArcherPet/Windows/PetContextMenu.cs) - Shared WPF context menu used by both `ArcherWindow` and `TrayIconManager`.
- [WinArcher.DocGen/WinArcher.DocGen.csproj](WinArcher.DocGen/WinArcher.DocGen.csproj) / [WinArcher.DocGen/README.md](WinArcher.DocGen/README.md) - Offscreen README media generator and regeneration recipe.
- [docs/media/](docs/media/) - Generated showcase GIFs and `@2x` PNGs embedded in [README.md](README.md).

## Build & Verification Commands
Run from the repository root:

- **Default to Debug Builds ONLY:** During local development, feature work, bug fixes, and quick checks, **only run the `Debug` build** (`dotnet build`). Do **not** run `Release` builds, `--verify`, `WinArcher.DocGen`, or `dotnet publish` during iterative dev turns.
- **When to Run `Release` Builds & `--verify`:** Only run `Release` builds and `--verify` **before committing or cutting a release**, when a publish is coming up, when explicitly requested by the user, or when finalizing changes to a covered area (DPI setup, arrow physics, `WindowTracker`, audio synthesis, `CharacterRegistry`/characters, `AppSettings`, `PetContextMenu`, or `AboutWindow`).
- **When to Trigger a Release Publish Test:** Run `dotnet publish WinArcherPet/WinArcherPet.csproj -c Release -p:PublishProfile=Win64SingleFile` and verify the standalone `.exe` **before cutting a release**, or **whenever changes touch**:
  - Asset loading, embedded resources, or file/directory path resolution (which can behave differently inside a single-file bundle).
  - Timers, background threading, or animation loop pacing (where `Release` JIT optimizations can expose timing or race conditions).
  - `.csproj` properties or NuGet package dependencies.
- **Automated Releases:** Pushing a version tag matching `v*` (e.g., `v1.0.0`) triggers [.github/workflows/release.yml](.github/workflows/release.yml) to build and publish the standalone `WinArcherPet.exe` asset to GitHub Releases automatically. Local development continues using `dotnet build` (`Debug`) by default.
- **Packaging Guardrails:** Keep `PublishTrimmed`, `PublishAot`, and `InvariantGlobalization` disabled on `WinArcherPet` (WPF/WinForms runtime reflection requires full metadata, and WPF `MultiBinding` throws `Cannot find non-neutral culture related to 'en-us'` when `InvariantGlobalization=true`), and keep `<IsPublishable>false</IsPublishable>` on `WinArcher.DocGen` so solution-level publish commands never bundle it.

```powershell
# Debug build of the full solution (default during normal work; 0 warnings, 0 errors)
dotnet build

# Release build of the full solution (must finish with 0 warnings, 0 errors)
dotnet build -c Release

# Headless self-test (must exit with code 0)
.\WinArcherPet\bin\Release\net10.0-windows\WinArcherPet.exe --verify

# Regenerate all README GIFs and PNGs into docs/media/
dotnet run -c Release --project WinArcher.DocGen

# Standalone single-file publish (self-contained, compressed, no separate runtime required)
dotnet publish WinArcherPet/WinArcherPet.csproj -c Release -p:PublishProfile=Win64SingleFile
```

### Sandboxed Agent Builds
Keep [WinArcherPet/WinArcherPet.csproj](WinArcherPet/WinArcherPet.csproj) standard for normal developer builds. When building inside a restricted Windows sandbox, pass these MSBuild flags to avoid Windows Registry lookup (`MSB4184`), system git config access (`C:\ProgramData\git\config`), and Roslyn named-pipe server timeouts (default to `Debug`; add `-c Release` only when pre-commit/release/publish verification is due; run standard `dotnet restore` once if `obj/` is clean):

```powershell
dotnet build WinArcherPet.sln --no-restore -p:TargetPlatformMoniker=Windows%2CVersion=7.0 -p:TargetPlatformDisplayName="Windows 7.0" -p:GitRepositoryConfigurationScope=local -p:UseSharedCompilation=false -m:1
```

(The comma in `TargetPlatformMoniker` must be escaped as `%2C`; otherwise MSBuild splits it into a separate `-p:Version=7.0` property and overrides `<Version>` in `.csproj`.)

When checking the `--verify` exit code from PowerShell (because it is a `WinExe`), use `Start-Process -Wait -PassThru`:

```powershell
$p = Start-Process -FilePath ".\WinArcherPet\bin\Release\net10.0-windows\WinArcherPet.exe" -ArgumentList "--verify" -Wait -PassThru -NoNewWindow
Write-Output "VERIFY_EXIT:$($p.ExitCode)"
```

`--verify` asserts:
1. `NativeMethods.IsPerMonitorV2Aware()` is `true`.
2. `ArrowEngine.ComputeBallisticShot` lands within `< 0.5 px` across short, medium, and 3-screen-wide trajectories (including negative coordinates).
3. `ArrowEngine.ComputeWobbleAngleDeg` swings past `+/-10 deg` and settles to `0.0` at `WobbleDurationSeconds`.
4. Synthesized WAV bytes have valid `RIFF`/`WAVE`/`data` headers and non-zero PCM payloads.
5. `CharacterRegistry` instantiates the archer, updates all `CharacterActivity` values (including a full `Reloading` sweep), returns finite spawn coordinates, and toggles `IProjectileVisual.SetEmbedded(true/false)`.
6. `AppSettings` JSON round-trip preserves all fields.
7. Spring-damper wobble (`ArrowEngine.StepWobbleSpring` / `ComputeWobbleImpulseDegPerSec`) swings on impact, settles to `0.0`, wakes on drag impulse, and re-settles.
8. `WindowTracker.UpdateMotionAndShake` keeps shake energy at `0` for steady drags and large single-frame jumps, and shakes loose on rapid reversals.
9. `WindowTracker` snapshot capture plus screen and desktop anchor evaluation return `AnchorStatus.Alive`.
10. `PetContextMenu` constructs, syncs state snapshots, and closes cleanly.
11. `AboutWindow` constructs, loads XAML, and populates version badge and repository link.
12. Monitor horizontal patrol bounds clamping (`ComputeMonitorHorizontalBoundsPx`), 3-zone waypoint selection (`PickNextWalkTargetPx`), live `TryGetMonitorBoundsForPointPx`, and bored-walk streak scheduling (`ShouldRollBoredWalk`).

## Adding a New Character
1. Create a class under `Characters/` implementing `ICharacterVisual` and a matching `IProjectileVisual` (with projectile tip strictly at `(0, 0)` pointing along `+X`, hiding tip when `SetEmbedded(true)`).
2. Handle all `CharacterActivity` states in `Update(CharacterRenderState state)`, including `Reloading` and flip-safe aim math.
3. Register `(id, displayName, factory)` in `CharacterRegistry.Entries` inside [Characters/CharacterRegistry.cs](Characters/CharacterRegistry.cs). Both menus pick it up automatically.

## Critical Invariants & Gotchas
- **Keep `PerMonitorV2` in `app.manifest`**: Do not move DPI configuration to `<ApplicationHighDpiMode>` in `.csproj` (that only configures WinForms, not WPF). Keep `<NoWarn>$(NoWarn);WFO0003</NoWarn>` in [WinArcherPet.csproj](WinArcherPet.csproj).
- **Never replace pooled `ArrowWindow`s with a giant multi-monitor layered window**: Full virtual-screen `AllowsTransparency="True"` windows drop WPF to single-digit FPS due to `UpdateLayeredWindow` redraw cost.
- **Avoid offscreen `Opacity = 0 -> 1` creation on new `ArrowWindow`s**: Always initialize brand-new arrow windows at `Opacity = 1.0` and call `SetInitialTipScreenPx(...)` so `OnSourceInitialized` places them before the first frame renders.
- **Isolate WinForms & `System.Drawing`**: Keep them only in [TrayIconManager.cs](TrayIconManager.cs) (`Using Remove` entries in `.csproj` prevent namespace collisions with WPF).
- **Keep `LowLevelMouseProc` rooted**: Store the hook delegate in an instance field on [Interop/GlobalMouseHook.cs](Interop/GlobalMouseHook.cs), dispatch callbacks asynchronously via `Dispatcher.BeginInvoke`, and always return `CallNextHookEx`.
- **Preserve static archer art**: Do not modify the resting shape, colors, or placement of `IndianArcherVisual` (headband feathers, quiver bag, tunic, face) unless explicitly asked.
