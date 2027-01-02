using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using WinArcherPet.Characters;
using WinArcherPet.Interop;

namespace WinArcherPet.Windows;

public sealed class MenuCallbacks
{
    public required Action TogglePause { get; init; }
    public required Action ToggleShootOnClick { get; init; }
    public required Action ToggleRandomShooting { get; init; }
    public required Action ToggleWalkWhenBored { get; init; }
    public required Action ToggleSound { get; init; }
    public required Action<string> SetFrequency { get; init; }
    public required Action<string> SetSizePreset { get; init; }
    public required Action<string> SetCharacter { get; init; }
    public required Action ToggleStickToWindows { get; init; }
    public required Action<int> SetArrowLifetimeSeconds { get; init; }
    public required Action<int> SetMaxStuckArrows { get; init; }
    public required Action ClearArrows { get; init; }
    public required Action ResetPosition { get; init; }
    public required Action ShowAbout { get; init; }
    public required Action ExitApp { get; init; }
}

public sealed record MenuStateSnapshot(
    bool IsPaused,
    bool ShootOnClick,
    bool RandomShooting,
    bool WalkWhenBored,
    bool SoundEnabled,
    string Frequency,
    string SizePreset,
    string CharacterId,
    bool StickToWindows,
    int ArrowLifetimeSeconds,
    int MaxStuckArrows);

public sealed class PetContextMenu
{
    private MenuItem? _pauseItem;
    private MenuItem? _shootOnClickItem;
    private MenuItem? _randomShootingItem;
    private MenuItem? _walkWhenBoredItem;
    private MenuItem? _soundItem;
    private MenuItem? _stickToWindowsItem;
    private readonly Dictionary<string, MenuItem> _frequencyItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MenuItem> _sizeItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MenuItem> _characterItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, MenuItem> _lifetimeItems = new();
    private readonly Dictionary<int, MenuItem> _maxStuckItems = new();

    private HwndSource? _debugHookSource;
    private readonly string _debugTag;

    public ContextMenu Menu { get; }
    public bool IsOpen => Menu.IsOpen;

    public event Action? Opened;
    public event Action? Closed;

    public PetContextMenu(MenuCallbacks callbacks, IReadOnlyList<CharacterDescriptor> characters, string debugTag = "menu")
    {
        _debugTag = debugTag;
        Menu = BuildContextMenu(callbacks, characters);
        Menu.Opened += (_, _) =>
        {
            if (MenuDebugLog.Enabled)
            {
                if (_debugHookSource is null && PresentationSource.FromVisual(Menu) is HwndSource src && src.Handle != IntPtr.Zero)
                {
                    _debugHookSource = src;
                    _debugHookSource.AddHook(DebugWndProc);
                }

                string hwndText = _debugHookSource is not null ? $"0x{_debugHookSource.Handle.ToInt64():X}" : "0x0";
                MenuDebugLog.Write($"Menu[{_debugTag}] Opened hwnd={hwndText} {MenuDebugLog.DescribeFocusState()}");
            }
            Opened?.Invoke();
        };
        Menu.Closed += (_, _) =>
        {
            if (MenuDebugLog.Enabled)
            {
                if (_debugHookSource is not null)
                {
                    _debugHookSource.RemoveHook(DebugWndProc);
                    _debugHookSource = null;
                }

                string[] stackLines = Environment.StackTrace.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                string stackPreview = string.Join("\n", stackLines.Take(12).Select(l => l.TrimEnd('\r')));
                MenuDebugLog.Write($"Menu[{_debugTag}] Closed {MenuDebugLog.DescribeFocusState()}\n{stackPreview}");
            }
            Closed?.Invoke();
        };
    }

    public void OpenAtCursor()
    {
        if (Menu.IsOpen)
        {
            Menu.IsOpen = false;
        }

        Menu.PlacementTarget = null;
        Menu.Placement = PlacementMode.MousePoint;
        Menu.HorizontalOffset = 0;
        Menu.VerticalOffset = 0;
        Menu.IsOpen = true;
        BringToForeground();
    }

    public void OpenForTarget(UIElement target)
    {
        if (Menu.IsOpen)
        {
            Menu.IsOpen = false;
        }

        Menu.PlacementTarget = target;
        Menu.Placement = PlacementMode.MousePoint;
        Menu.HorizontalOffset = 0;
        Menu.VerticalOffset = 0;
        Menu.IsOpen = true;
    }

    public void Close()
    {
        if (Menu.IsOpen)
        {
            Menu.IsOpen = false;
        }
    }

    public void SyncState(MenuStateSnapshot state)
    {
        if (_pauseItem is not null)
        {
            _pauseItem.Header = state.IsPaused ? "Resume" : "Pause";
        }

        if (_shootOnClickItem is not null)
        {
            _shootOnClickItem.IsChecked = state.ShootOnClick;
        }

        if (_randomShootingItem is not null)
        {
            _randomShootingItem.IsChecked = state.RandomShooting;
        }

        if (_walkWhenBoredItem is not null)
        {
            _walkWhenBoredItem.IsChecked = state.WalkWhenBored;
        }

        if (_soundItem is not null)
        {
            _soundItem.IsChecked = state.SoundEnabled;
        }

        foreach (var (key, item) in _frequencyItems)
        {
            item.IsChecked = string.Equals(key, state.Frequency, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var (key, item) in _sizeItems)
        {
            item.IsChecked = string.Equals(key, state.SizePreset, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var (key, item) in _characterItems)
        {
            item.IsChecked = string.Equals(key, state.CharacterId, StringComparison.OrdinalIgnoreCase);
        }

        if (_stickToWindowsItem is not null)
        {
            _stickToWindowsItem.IsChecked = state.StickToWindows;
        }

        foreach (var (seconds, item) in _lifetimeItems)
        {
            item.IsChecked = seconds == state.ArrowLifetimeSeconds;
        }

        foreach (var (maxCount, item) in _maxStuckItems)
        {
            item.IsChecked = maxCount == state.MaxStuckArrows;
        }
    }

    private void BringToForeground()
    {
        if (PresentationSource.FromVisual(Menu) is HwndSource hwndSource && hwndSource.Handle != IntPtr.Zero)
        {
            bool ok = NativeMethods.SetForegroundWindow(hwndSource.Handle);
            if (MenuDebugLog.Enabled)
            {
                MenuDebugLog.Write($"Menu[{_debugTag}] SetForegroundWindow(0x{hwndSource.Handle.ToInt64():X})={ok} {MenuDebugLog.DescribeFocusState()}");
            }
        }
    }

    private IntPtr DebugWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        string? name = msg switch
        {
            0x0002 => "WM_DESTROY",
            0x0006 => "WM_ACTIVATE",
            0x0008 => "WM_KILLFOCUS",
            0x0010 => "WM_CLOSE",
            0x001C => "WM_ACTIVATEAPP",
            0x001F => "WM_CANCELMODE",
            0x0086 => "WM_NCACTIVATE",
            0x0215 => "WM_CAPTURECHANGED",
            _ => null
        };

        if (name is not null)
        {
            MenuDebugLog.Write($"Menu[{_debugTag}] {name} hwnd=0x{hwnd.ToInt64():X} wParam=0x{wParam.ToInt64():X} lParam=0x{lParam.ToInt64():X} {MenuDebugLog.DescribeFocusState()}");
        }

        return IntPtr.Zero;
    }

    private ContextMenu BuildContextMenu(MenuCallbacks callbacks, IReadOnlyList<CharacterDescriptor> characters)
    {
        var menu = new ContextMenu();

        _pauseItem = new MenuItem { Header = "Pause" };
        _pauseItem.Click += (_, _) => callbacks.TogglePause();
        menu.Items.Add(_pauseItem);

        menu.Items.Add(new Separator());

        _shootOnClickItem = new MenuItem { Header = "Shoot on Click", IsCheckable = true };
        _shootOnClickItem.Click += (_, _) => callbacks.ToggleShootOnClick();
        menu.Items.Add(_shootOnClickItem);

        _randomShootingItem = new MenuItem { Header = "Random Shooting", IsCheckable = true };
        _randomShootingItem.Click += (_, _) => callbacks.ToggleRandomShooting();
        menu.Items.Add(_randomShootingItem);

        _walkWhenBoredItem = new MenuItem { Header = "Walk When Bored", IsCheckable = true };
        _walkWhenBoredItem.Click += (_, _) => callbacks.ToggleWalkWhenBored();
        menu.Items.Add(_walkWhenBoredItem);

        _soundItem = new MenuItem { Header = "Sound", IsCheckable = true };
        _soundItem.Click += (_, _) => callbacks.ToggleSound();
        menu.Items.Add(_soundItem);

        var freqMenu = new MenuItem { Header = "Shot Frequency" };
        _frequencyItems.Clear();
        foreach (string freq in new[] { "Calm", "Normal", "Frequent" })
        {
            string captured = freq;
            var item = new MenuItem { Header = freq, IsCheckable = true };
            item.Click += (_, _) => callbacks.SetFrequency(captured);
            freqMenu.Items.Add(item);
            _frequencyItems[freq] = item;
        }
        menu.Items.Add(freqMenu);

        var sizeMenu = new MenuItem { Header = "Size" };
        _sizeItems.Clear();
        foreach (string size in new[] { "Small", "Medium", "Large" })
        {
            string captured = size;
            var item = new MenuItem { Header = size, IsCheckable = true };
            item.Click += (_, _) => callbacks.SetSizePreset(captured);
            sizeMenu.Items.Add(item);
            _sizeItems[size] = item;
        }
        menu.Items.Add(sizeMenu);

        var charMenu = new MenuItem { Header = "Character" };
        _characterItems.Clear();
        foreach (var ch in characters)
        {
            string capturedId = ch.Id;
            var item = new MenuItem { Header = ch.DisplayName, IsCheckable = true };
            item.Click += (_, _) => callbacks.SetCharacter(capturedId);
            charMenu.Items.Add(item);
            _characterItems[ch.Id] = item;
        }
        menu.Items.Add(charMenu);

        var arrowsMenu = new MenuItem { Header = "Arrows" };

        _stickToWindowsItem = new MenuItem { Header = "Stick to Windows", IsCheckable = true };
        _stickToWindowsItem.Click += (_, _) => callbacks.ToggleStickToWindows();
        arrowsMenu.Items.Add(_stickToWindowsItem);

        var lifetimeMenu = new MenuItem { Header = "Lifetime" };
        _lifetimeItems.Clear();
        foreach (var (label, seconds) in new[] { ("10s", 10), ("30s", 30), ("60s", 60), ("Forever", 0) })
        {
            int captured = seconds;
            var item = new MenuItem { Header = label, IsCheckable = true };
            item.Click += (_, _) => callbacks.SetArrowLifetimeSeconds(captured);
            lifetimeMenu.Items.Add(item);
            _lifetimeItems[seconds] = item;
        }
        arrowsMenu.Items.Add(lifetimeMenu);

        var maxStuckMenu = new MenuItem { Header = "Max Stuck" };
        _maxStuckItems.Clear();
        foreach (int maxCount in new[] { 10, 20, 30 })
        {
            int captured = maxCount;
            var item = new MenuItem { Header = maxCount.ToString(), IsCheckable = true };
            item.Click += (_, _) => callbacks.SetMaxStuckArrows(captured);
            maxStuckMenu.Items.Add(item);
            _maxStuckItems[maxCount] = item;
        }
        arrowsMenu.Items.Add(maxStuckMenu);

        arrowsMenu.Items.Add(new Separator());

        var clearItem = new MenuItem { Header = "Clear Arrows" };
        clearItem.Click += (_, _) => callbacks.ClearArrows();
        arrowsMenu.Items.Add(clearItem);

        menu.Items.Add(arrowsMenu);

        menu.Items.Add(new Separator());

        var resetPosItem = new MenuItem { Header = "Reset Position" };
        resetPosItem.Click += (_, _) => callbacks.ResetPosition();
        menu.Items.Add(resetPosItem);

        menu.Items.Add(new Separator());

        var aboutItem = new MenuItem { Header = "About..." };
        aboutItem.Click += (_, _) => callbacks.ShowAbout();
        menu.Items.Add(aboutItem);

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => callbacks.ExitApp();
        menu.Items.Add(exitItem);

        return menu;
    }
}
