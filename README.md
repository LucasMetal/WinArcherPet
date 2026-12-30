# Windows Archer Desktop Pet

A lightweight decorative desktop toy for Windows: a little cartoon archer who sits on your screen, looks around when bored, aims at your mouse pointer, and shoots arrows across your desktop at random intervals or whenever you click.

Mainly an experiment for testing Google Antigravity. Not a single line of code was given... :P

## Features
- **Cartoon desktop archer**: sits above other windows (always on top), blinks, breathes, taps his foot, looks left/right, and occasionally yawns when idle.
- **Random & click-triggered shots**: shoots automatically at random intervals aimed at your cursor, and responds immediately to left-clicks anywhere on Windows (ignoring drags/clicks directly on the archer).
- **Sticking arrows & screen cracks**: arrows arc smoothly onto the target point, hide their arrowhead on impact, leave a small rupture/crack with an impact spark burst, wobble briefly, stay visible for ~6 seconds, and fade out (capped at 18 stuck arrows).
- **Quiver reload animation**: after each shot, the archer reaches back to his quiver, pulls a fresh arrow fletching-first out of the pouch, and swings it onto the bowstring.
- **Multi-monitor & mixed-DPI ready**: uses Per-Monitor DPI v2 and physical screen coordinates so shots stay accurate across multiple screens with different resolutions and scaling (including vertical taskbars).
- **Optional sound effects**: silent by default, with a menu toggle for synthesized bow-release and arrow-stick sounds.
- **Extensible character system**: designed so additional characters and projectiles can be added cleanly via `ICharacterVisual` and `CharacterRegistry`.

## Requirements
- Windows 10 or Windows 11
- .NET 9 Windows Desktop Runtime (to run the built `.exe`)
- .NET 9 SDK (only if building from source; zero external NuGet packages required)

## Building & Running
Build the Release executable from the project root:

```powershell
dotnet build -c Release
```

Run the app:

```powershell
.\bin\Release\net9.0-windows\WinArcherPet.exe
```

Run the headless self-test suite (checks DPI awareness, multi-monitor ballistic accuracy, wobble physics, WAV synthesis, character/reload updates, and settings round-trip):

```powershell
.\bin\Release\net9.0-windows\WinArcherPet.exe --verify
```

### Publishing a Single `.exe`
To distribute just one file instead of the `.exe` + `.dll` + `.runtimeconfig.json` build output, publish to `bin\Release\net9.0-windows\win-x64\publish\WinArcherPet.exe`:

- **Tiny single `.exe` (~250 KB, requires .NET 9 Windows Desktop Runtime on the target PC)**:
  ```powershell
  dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None
  ```
- **Standalone single `.exe` (~150 MB, bundles .NET 9 so nothing needs to be installed)**:
  ```powershell
  dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
  ```

## Controls & Settings
Right-click either the archer or the turquoise arrow icon in the system tray to access:
- **Pause / Resume** (also triggered by double-clicking the tray icon)
- **Shoot on Click** (on/off)
- **Random Shooting** (on/off)
- **Sound** (on/off, off by default)
- **Shot Frequency**: `Calm` (10 to 22 s), `Normal` (4 to 12 s), `Frequent` (1.5 to 5 s)
- **Size**: `Small` (75 DIP), `Medium` (96 DIP), `Large` (128 DIP)
- **Character**: selectable list populated from `CharacterRegistry`
- **Clear Arrows** / **Reset Position** / **Exit**

Drag the archer with the left mouse button to place him anywhere across your monitors. Preferences and position are saved automatically to `%LOCALAPPDATA%\WinArcherPet\settings.json`.

## Technical Notes & Architecture
See [AGENTS.md](AGENTS.md) for the architecture overview, file map, build invariants, and instructions for adding new characters.
