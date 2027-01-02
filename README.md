# Windows Archer Pet

A lightweight decorative desktop toy for Windows: a little cartoon archer who sits on your screen, looks around and strolls a little to each side when bored, aims at your mouse pointer, and shoots arrows across your desktop at random intervals or whenever you click.

Mainly an experiment for testing Google Antigravity. Not a single line of code was given... :P

<p align="center">
  <img src="docs/media/hero-demo.gif" width="680" alt="WinArcherPet hero demo: click-to-shoot ballistic arc, impact burst, screen cracks, wobble, and quiver reload" />
</p>

## In Action

### Window Interaction Physics
Arrows anchor to open Windows windows, follow them with spring-damper inertia wobble, hide cleanly when occluded behind another window, and pop loose to fall off screen when shaken violently.

<p align="center">
  <img src="docs/media/window-physics.gif" width="680" alt="Window physics demo: drag inertia wobble, Z-order occlusion, and shake to dislodge" />
</p>

### Bored Walking & Waypoint Roaming
When idle, the archer strolls at a steady pace to either side of his home spot, stops sharply and stays put at the new location (aiming, shooting, and reloading right from where he stands), and later wanders back home or crosses straight over to the opposite side, clamped within the current monitor's work area.

<p align="center">
  <img src="docs/media/bored-walking.gif" width="680" alt="Bored walking demo: strolling to a side spot, staying put to shoot and reload, crossing to the other side, and returning home" />
</p>

### Character Animations & Quiver Reload
Zoomed view of the bored idle cycle (breathing, blinking, looking around, foot-tapping, yawning, and walking side-to-side), aiming/drawing/recoil, and the 3-phase quiver reload animation.

<p align="center">
  <img src="docs/media/archer-animations.gif" width="660" alt="Archer animations: idle, bored, and walking cycle, aim/draw/shoot, and quiver reload" />
</p>

### Impact Burst & Screen Cracks
Macro comparison showing the golden 3-line spark burst and wobble frame on impact (left) next to the settled embedded shaft with jagged puncture hole and dual-stroke spiderweb cracks (right).

<p align="center">
  <img src="docs/media/impact-closeup.png" width="640" alt="Macro comparison of arrow impact burst and settled screen crack" />
</p>

## Features
- **Cartoon desktop archer**: sits above other windows (always on top), blinks, breathes, taps his foot, looks left/right, yawns, and strolls side-to-side when idle.
- **Bored waypoint roaming**: patrols left and right around his placed home spot within the current monitor's work area, hangs out and shoots from the new spot, crosses directly between sides, pauses if hovered so clicking or dragging stays effortless, and always saves the user's home anchor rather than mid-walk offsets.
- **Random & click-triggered shots**: shoots automatically at random intervals aimed at your cursor, and responds immediately to left-clicks anywhere on Windows (skipping hovers, clicks, and drags on the archer, and pausing while either context menu is open).
- **Window interaction**: arrows anchor to open Windows windows, move with them (with cross-DPI offset scaling), hide and reappear when occluded by other windows, wobble from inertia when dragged, and pop loose if shaken violently, closed, minimized, or resized past the impact point.
- **Sticking arrows, screen cracks & falling physics**: arrows arc smoothly onto the target point, hide their arrowhead on impact, leave a small rupture/crack with an impact spark burst, wobble briefly, stay visible for a configurable duration (default 30 seconds, or forever), and pop loose to fall off the screen when expiring, evicted (default cap 20), or cleared.
- **Quiver reload animation**: after each shot, the archer reaches back to his quiver, pulls a fresh arrow fletching-first out of the pouch, and swings it onto the bowstring.
- **Multi-monitor & mixed-DPI ready**: uses Per-Monitor DPI v2 and physical screen coordinates so shots stay accurate across multiple screens with different resolutions and scaling (including vertical taskbars).
- **Optional sound effects**: silent by default, with a menu toggle for synthesized bow-release, arrow-stick, and arrow-pop sounds (with automatic recovery after sleep or hibernation).
- **Extensible character system**: designed so additional characters and projectiles can be added cleanly via `ICharacterVisual` and `CharacterRegistry`.

## Requirements
- Windows 10 or Windows 11
- Prebuilt release binaries are standalone single-file Windows executables requiring no separate `.NET 10 Desktop Runtime` installation.
- .NET 10 SDK (only if building from source; zero external NuGet packages required)

## Download
Download the latest standalone `WinArcherPet.exe` from the [GitHub Releases](https://github.com/LucasMetal/WinArcherPet/releases) page (no separate `.NET` runtime installation required).

> **Note:** On first launch, Windows Defender SmartScreen may show a standard *"Windows protected your PC"* prompt for unsigned indie releases. Click **More info** -> **Run anyway** to start the app.

## Building & Running
Build the Release solution (`WinArcherPet.sln`, containing both the app and `WinArcher.DocGen`) from the repository root:

```powershell
dotnet build -c Release
```

Run the app:

```powershell
.\WinArcherPet\bin\Release\net10.0-windows\WinArcherPet.exe
```

Run the headless self-test suite (checks DPI awareness, multi-monitor ballistic accuracy, spring wobble physics, shake detection, WAV synthesis, character/reload/walk updates, monitor patrol bounds and bored waypoint selection, menu construction, and settings round-trip):

```powershell
.\WinArcherPet\bin\Release\net10.0-windows\WinArcherPet.exe --verify
```

### Publishing a Single `.exe`
To distribute just one file instead of the `.exe` + `.dll` + `.runtimeconfig.json` build output, publish the `WinArcherPet` project to `WinArcherPet\bin\Release\net10.0-windows\win-x64\publish\WinArcherPet.exe`:

- **Tiny single `.exe` (~250 KB, requires .NET 10 Windows Desktop Runtime on the target PC)**:
  ```powershell
  dotnet publish WinArcherPet -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None
  ```
- **Standalone single `.exe` (~150 MB, bundles .NET 10 so nothing needs to be installed)**:
  ```powershell
  dotnet publish WinArcherPet -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
  ```

### Regenerating README Screenshots & GIFs
All GIFs and screenshots in `docs/media/` are generated deterministically by the sibling `WinArcher.DocGen` project:

```powershell
dotnet run -c Release --project WinArcher.DocGen
```

See [WinArcher.DocGen/README.md](WinArcher.DocGen/README.md) for the scene table, single-scene flags, and instructions for updating media when adding new features.

## Controls & Settings

<p align="center">
  <img src="docs/media/context-menu.png" width="600" alt="Shared WPF context menu with Arrows and Lifetime submenus expanded" />
</p>

Right-click either the archer or the turquoise arrow icon in the system tray to open the shared menu:
- **Pause / Resume** (also triggered by double-clicking the tray icon)
- **Shoot on Click** (on/off)
- **Random Shooting** (on/off)
- **Walk When Bored** (on/off, on by default)
- **Sound** (on/off, off by default)
- **Shot Frequency**: `Calm` (10 to 22 s), `Normal` (4 to 12 s), `Frequent` (1.5 to 5 s)
- **Size**: `Small` (75 DIP), `Medium` (96 DIP, default), `Large` (128 DIP)
- **Character**: selectable list populated from `CharacterRegistry`
- **Arrows**:
  - **Stick to Windows** (on/off, on by default)
  - **Lifetime**: `10s`, `30s` (default), `60s`, `Forever`
  - **Max Stuck**: `10`, `20` (default), `30`
  - **Clear Arrows**
- **Reset Position**
- **About...** (version, author, license, repository link, runtime/OS info)
- **Exit**

<p align="center">
  <img src="docs/media/size-presets.png" width="600" alt="Comparison of Small (75 DIP), Medium (96 DIP), and Large (128 DIP) archer sizes" />
</p>

Drag the archer with the left mouse button to place him anywhere across your monitors. Preferences and position are saved automatically to `%LOCALAPPDATA%\WinArcherPet\settings.json`.

## Technical Notes & Architecture
See [AGENTS.md](AGENTS.md) for the architecture overview, file map, build invariants, and instructions for adding new characters.
