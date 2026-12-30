using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinArcherPet.Characters;
using WinArcherPet.Interop;

namespace WinArcherPet.Windows;

public sealed class MenuCallbacks
{
    public required Action TogglePause { get; init; }
    public required Action ToggleShootOnClick { get; init; }
    public required Action ToggleRandomShooting { get; init; }
    public required Action ToggleSound { get; init; }
    public required Action<string> SetFrequency { get; init; }
    public required Action<string> SetSizePreset { get; init; }
    public required Action<string> SetCharacter { get; init; }
    public required Action ToggleStickToWindows { get; init; }
    public required Action<int> SetArrowLifetimeSeconds { get; init; }
    public required Action<int> SetMaxStuckArrows { get; init; }
    public required Action ClearArrows { get; init; }
    public required Action ResetPosition { get; init; }
    public required Action ExitApp { get; init; }
}

public sealed record MenuStateSnapshot(
    bool IsPaused,
    bool ShootOnClick,
    bool RandomShooting,
    bool SoundEnabled,
    string Frequency,
    string SizePreset,
    string CharacterId,
    bool StickToWindows,
    int ArrowLifetimeSeconds,
    int MaxStuckArrows);

public partial class ArcherWindow : Window
{
    private ICharacterVisual? _character;
    private MenuCallbacks? _menuCallbacks;
    private ContextMenu? _contextMenu;

    private MenuItem? _pauseItem;
    private MenuItem? _shootOnClickItem;
    private MenuItem? _randomShootingItem;
    private MenuItem? _soundItem;
    private MenuItem? _stickToWindowsItem;
    private readonly Dictionary<string, MenuItem> _frequencyItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MenuItem> _sizeItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MenuItem> _characterItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, MenuItem> _lifetimeItems = new();
    private readonly Dictionary<int, MenuItem> _maxStuckItems = new();

    public bool IsDragging { get; private set; }
    public bool IsContextMenuOpen => _contextMenu?.IsOpen == true;
    public event Action<double, double>? PositionChanged;

    public ICharacterVisual? CurrentCharacter => _character;

    public ArcherWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseRightButtonUp += OnMouseRightButtonUp;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        NativeMethods.HideFromAltTab(this);
    }

    public void AttachMenu(MenuCallbacks callbacks, IReadOnlyList<CharacterDescriptor> characters)
    {
        _menuCallbacks = callbacks;
        _contextMenu = BuildContextMenu(callbacks, characters);
        ContextMenu = _contextMenu;
    }

    public void SyncMenuState(MenuStateSnapshot state)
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

    public void SetCharacter(ICharacterVisual character, double targetHeightDips)
    {
        _character = character;
        CharacterHost.Child = character.RootVisual;
        ApplySize(targetHeightDips);
    }

    public void ApplySize(double targetHeightDips)
    {
        if (_character is null)
        {
            return;
        }

        bool hadRect = NativeMethods.TryGetWindowRect(this, out var oldRect);
        double aspect = _character.LogicalWidth / Math.Max(1.0, _character.LogicalHeight);
        Height = targetHeightDips;
        Width = targetHeightDips * aspect;

        if (hadRect)
        {
            // Keep the character's feet grounded in the same corner/spot after resize.
            UpdateLayout();
            if (NativeMethods.TryGetWindowRect(this, out var newRect))
            {
                int newLeft = oldRect.Right - newRect.Width;
                int newTop = oldRect.Bottom - newRect.Height;
                NativeMethods.MoveWindowTopmostPx(this, newLeft, newTop);
            }
            ClampToVirtualScreen();
        }
    }

    public void PositionDefault()
    {
        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 16.0;
        Top = workArea.Bottom - Height - 10.0;
        ClampToVirtualScreen();
    }

    public void SetPositionPx(int leftPx, int topPx)
    {
        NativeMethods.MoveWindowTopmostPx(this, leftPx, topPx);
        ClampToVirtualScreen();
    }

    public bool TryGetPositionPx(out int leftPx, out int topPx)
    {
        if (NativeMethods.TryGetWindowRect(this, out var rect))
        {
            leftPx = rect.Left;
            topPx = rect.Top;
            return true;
        }

        leftPx = 0;
        topPx = 0;
        return false;
    }

    public void ClampToVirtualScreen()
    {
        if (!NativeMethods.TryGetWindowRect(this, out var rect))
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            Left = Math.Clamp(Left, vLeft, Math.Max(vLeft, vRight - Width));
            Top = Math.Clamp(Top, vTop, Math.Max(vTop, vBottom - Height));
            return;
        }

        var vRect = NativeMethods.GetVirtualScreenRectPx();
        int maxLeft = Math.Max(vRect.Left, vRect.Right - rect.Width);
        int maxTop = Math.Max(vRect.Top, vRect.Bottom - rect.Height);

        int clampedLeft = Math.Clamp(rect.Left, vRect.Left, maxLeft);
        int clampedTop = Math.Clamp(rect.Top, vRect.Top, maxTop);

        if (clampedLeft != rect.Left || clampedTop != rect.Top)
        {
            NativeMethods.MoveWindowTopmostPx(this, clampedLeft, clampedTop);
        }
    }

    public bool ContainsScreenPoint(int px, int py)
    {
        if (!NativeMethods.TryGetWindowRect(this, out var rect))
        {
            return false;
        }

        return px >= rect.Left && px <= rect.Right && py >= rect.Top && py <= rect.Bottom;
    }

    public bool TryGetScreenPointForLocal(Point logicalLocal, out Point screenPixels)
    {
        if (_character is null || !NativeMethods.TryGetWindowRect(this, out var rect))
        {
            screenPixels = default;
            return false;
        }

        double px = rect.Left + (logicalLocal.X / _character.LogicalWidth) * rect.Width;
        double py = rect.Top + (logicalLocal.Y / _character.LogicalHeight) * rect.Height;
        screenPixels = new Point(px, py);
        return true;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        bool hadOld = NativeMethods.TryGetWindowRect(this, out var oldRect);
        IsDragging = true;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // Can happen if mouse button was already released before DragMove started.
        }
        finally
        {
            IsDragging = false;
            ClampToVirtualScreen();
        }

        if (NativeMethods.TryGetWindowRect(this, out var newRect) &&
            (!hadOld || newRect.Left != oldRect.Left || newRect.Top != oldRect.Top))
        {
            PositionChanged?.Invoke(newRect.Left, newRect.Top);
        }
    }

    private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_contextMenu is not null && _menuCallbacks is not null)
        {
            _contextMenu.PlacementTarget = this;
            _contextMenu.IsOpen = true;
            e.Handled = true;
        }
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

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => callbacks.ExitApp();
        menu.Items.Add(exitItem);

        return menu;
    }
}
