# AGENTS.md - WinArcherPet

Technical manual and project guardrails for AI coding agents and developers working in this repository.

## Stack & Requirements
- **Platform**: Windows 10 / 11
- **Runtime / SDK**: C# on .NET 9 (`net9.0-windows`), WPF (`UseWPF=true`), WinForms (`UseWindowsForms=true`, isolated strictly to `TrayIconManager.cs`)
- **Dependencies**: Zero external NuGet packages
- **DPI Model**: `PerMonitorV2` via [app.manifest](app.manifest)

## Architecture Overview
WinArcherPet uses a **two-tier transparent window model** operating in **Win32 physical screen pixels** under `PerMonitorV2`:

1. **Interactive Character Window** ([Windows/ArcherWindow.xaml](Windows/ArcherWindow.xaml), [Windows/ArcherWindow.xaml.cs](Windows/ArcherWindow.xaml.cs))
   - Small, borderless, `Topmost`, `AllowsTransparency="True"`, hidden from Alt+Tab and taskbar (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`).
   - Hosts the active `ICharacterVisual.RootVisual` inside a `Viewbox` sized to the chosen preset (`Small` 75, `Medium` 96, `Large` 128 height DIPs; exact unrounded width to prevent letterboxing).
   - Default placement uses `SystemParameters.WorkArea` lower-right corner so vertical taskbars on either edge are respected.
   - Maps local bow coordinates and hit-testing through `GetWindowRect` directly into physical screen pixels.

2. **Pooled Click-Through Arrow Windows** ([Windows/ArrowWindow.xaml](Windows/ArrowWindow.xaml), [Windows/ArrowWindow.xaml.cs](Windows/ArrowWindow.xaml.cs))
   - Each arrow uses a tiny `100 x 100` DIP click-through window (`WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), pooled and recycled by `ArrowEngine`.
   - Strict Z-order inside `RootCanvas`:
     1. `_crackCanvas` (bottom): jagged puncture hole, radiating dual-stroke cracks, spiderweb cross-cracks.
     2. `_projectileHost` (middle): `IProjectileVisual.RootVisual` with tip at `(0, 0)` pointing `+X`, rotated around the impact point.
     3. `_burstCanvas` (top): brief 3-line impact burst.

3. **Coordinate & Physics Pipeline**
   - `GetCursorPos`, `WH_MOUSE_LL`, `GetWindowRect`, and `SetWindowPos` all use Win32 physical screen pixels (including negative coordinates on left/top monitors).
   - [Simulation/ArrowEngine.cs](Simulation/ArrowEngine.cs) computes exact ballistic arcs (`duration` clamped to `0.12..0.85 s`, `gravity` clamped to `300..1400 px/s^2`), transitions arrows to embedded mode on impact, drives a damped wobble (`20.0 * exp(-4.2 * t) * sin(38.0 * t)` deg over `0.65 s`), holds for `6.0 s`, and fades over `1.5 s` (max `18` active stuck arrows).
   - Stuck arrows stop updating transforms once wobble settles until fade-out begins.

4. **Character & Projectile Abstraction**
   - [Characters/ICharacterVisual.cs](Characters/ICharacterVisual.cs) defines `ICharacterVisual`, `IProjectileVisual`, `CharacterActivity`, and `CharacterRenderState`.
   - [Characters/CharacterRegistry.cs](Characters/CharacterRegistry.cs) registers available characters and drives both the archer context menu and tray menu.
   - [Characters/IndianArcherVisual.cs](Characters/IndianArcherVisual.cs) implements the default cartoon archer (`110 x 120` logical canvas, bow shoulder at `(56, 66)`, brown quiver pouch mouth at `(18, 61)` tilted at `+68 deg`, 3-phase quiver reload animation).

5. **Loop, Audio & Persistence**
   - [App.xaml.cs](App.xaml.cs) runs the `Stopwatch`-timed `CompositionTarget.Rendering` loop (delta clamped `<= 0.1 s`), single-instance `Mutex`, random/click shot state machine (`ClickDraw = 0.14 s`, `RandomDraw = 0.30 s`, `Recoil = 0.18 s`, `Reload = 0.48 s`), bored idle cycle (`4.5 s` threshold), blinking, and `--verify` self-test mode.
   - [Audio/SoundEffects.cs](Audio/SoundEffects.cs) synthesizes 44.1 kHz 16-bit mono PCM WAV files (`bow_release.wav`, `arrow_stick.wav`) into `%LOCALAPPDATA%\WinArcherPet\sounds\` and plays them through pooled `MediaPlayer` instances (disabled by default).
   - [Settings/AppSettings.cs](Settings/AppSettings.cs) stores JSON settings (including physical pixel `WindowLeft` / `WindowTop`) at `%LOCALAPPDATA%\WinArcherPet\settings.json`.

## File Map
- [WinArcherPet.csproj](WinArcherPet.csproj) - .NET 9 WPF project configuration (`Using Remove` isolates WinForms/`System.Drawing`).
- [app.manifest](app.manifest) - Windows 10/11 compatibility and `PerMonitorV2` DPI awareness manifest.
- [App.xaml](App.xaml) / [App.xaml.cs](App.xaml.cs) - Startup, `--verify` self-tests, render loop, shot/reload state machine, exit cleanup.
- [TrayIconManager.cs](TrayIconManager.cs) - System tray icon and menu (only file allowed to import `System.Windows.Forms` / `System.Drawing`).
- [Audio/SoundEffects.cs](Audio/SoundEffects.cs) - Procedural WAV synthesis and pooled playback.
- [Characters/ICharacterVisual.cs](Characters/ICharacterVisual.cs) - Extensible character and projectile interfaces.
- [Characters/CharacterRegistry.cs](Characters/CharacterRegistry.cs) - Character factory registry.
- [Characters/IndianArcherVisual.cs](Characters/IndianArcherVisual.cs) - Default cartoon archer visual, bow physics, and quiver reload animation.
- [Interop/NativeMethods.cs](Interop/NativeMethods.cs) - Win32 P/Invoke helpers for window styles, rects, topmost moves, virtual screen metrics, and DPI checks.
- [Interop/GlobalMouseHook.cs](Interop/GlobalMouseHook.cs) - Non-blocking `WH_MOUSE_LL` left-click listener.
- [Settings/AppSettings.cs](Settings/AppSettings.cs) - JSON settings load/save and normalization.
- [Simulation/ArrowEngine.cs](Simulation/ArrowEngine.cs) - Pooled `ArrowWindow` manager, ballistic solver, wobble, and lifecycle.
- [Windows/ArcherWindow.xaml](Windows/ArcherWindow.xaml) / [Windows/ArcherWindow.xaml.cs](Windows/ArcherWindow.xaml.cs) - Draggable archer window, context menu, and pixel coordinate mapping.
- [Windows/ArrowWindow.xaml](Windows/ArrowWindow.xaml) / [Windows/ArrowWindow.xaml.cs](Windows/ArrowWindow.xaml.cs) - Tiny click-through arrow window with screen crack and impact burst layers.

## Build & Verification Commands
Run from the repository root:

```powershell
# Release build (must finish with 0 warnings, 0 errors)
dotnet build -c Release

# Debug build (must finish with 0 warnings, 0 errors)
dotnet build

# Headless self-test (must exit with code 0)
.\bin\Release\net9.0-windows\WinArcherPet.exe --verify

# Tiny single-file publish (requires .NET 9 Desktop Runtime on target PC)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None
```

### Sandboxed Agent Builds
Keep [WinArcherPet.csproj](WinArcherPet.csproj) standard for normal developer builds. When building inside a restricted Windows sandbox, pass these MSBuild flags to avoid Windows Registry lookup (`MSB4184`), system git config access (`C:\ProgramData\git\config`), and Roslyn named-pipe server timeouts (drop `-c Release` for Debug; run standard `dotnet restore` once if `obj/` is clean):

```powershell
dotnet build -c Release --no-restore -p:TargetPlatformMoniker=Windows,Version=7.0 -p:TargetPlatformDisplayName="Windows 7.0" -p:GitRepositoryConfigurationScope=local -p:UseSharedCompilation=false
```

When checking the `--verify` exit code from PowerShell (because it is a `WinExe`), use `Start-Process -Wait -PassThru`:

```powershell
$p = Start-Process -FilePath ".\bin\Release\net9.0-windows\WinArcherPet.exe" -ArgumentList "--verify" -Wait -PassThru -NoNewWindow
Write-Output "VERIFY_EXIT:$($p.ExitCode)"
```

`--verify` asserts:
1. `NativeMethods.IsPerMonitorV2Aware()` is `true`.
2. `ArrowEngine.ComputeBallisticShot` lands within `< 0.5 px` across short, medium, and 3-screen-wide trajectories (including negative coordinates).
3. `ArrowEngine.ComputeWobbleAngleDeg` swings past `+/-10 deg` and settles to `0.0` at `WobbleDurationSeconds`.
4. Synthesized WAV bytes have valid `RIFF`/`WAVE`/`data` headers and non-zero PCM payloads.
5. `CharacterRegistry` instantiates the archer, updates all `CharacterActivity` values (including a full `Reloading` sweep), returns finite spawn coordinates, and toggles `IProjectileVisual.SetEmbedded(true/false)`.
6. `AppSettings` JSON round-trip preserves all fields.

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
