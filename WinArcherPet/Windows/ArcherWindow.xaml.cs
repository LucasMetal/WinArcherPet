using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using WinArcherPet.Characters;
using WinArcherPet.Interop;

namespace WinArcherPet.Windows;

public partial class ArcherWindow : Window
{
    private ICharacterVisual? _character;
    private PetContextMenu? _petMenu;

    public bool IsDragging { get; private set; }
    public bool IsContextMenuOpen => _petMenu?.IsOpen == true;
    public event Action? MenuOpened;
    public event Action? MenuClosed;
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
        _petMenu = new PetContextMenu(callbacks, characters, "archer");
        _petMenu.Opened += () => MenuOpened?.Invoke();
        _petMenu.Closed += () => MenuClosed?.Invoke();
    }

    public void SyncMenuState(MenuStateSnapshot state)
    {
        _petMenu?.SyncState(state);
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

    public bool TryGetRectPx(out NativeMethods.RECT rect) => NativeMethods.TryGetWindowRect(this, out rect);

    public void MoveHorizontalPx(int leftPx, int topPx) => NativeMethods.MoveWindowTopmostPx(this, leftPx, topPx);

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
        if (_petMenu is not null)
        {
            e.Handled = true;
            IntPtr archerHwnd = new WindowInteropHelper(this).Handle;
            if (archerHwnd != IntPtr.Zero)
            {
                bool ok = NativeMethods.SetForegroundWindow(archerHwnd);
                if (MenuDebugLog.Enabled)
                {
                    MenuDebugLog.Write($"ArcherWindow SetForegroundWindow(0x{archerHwnd.ToInt64():X})={ok} {MenuDebugLog.DescribeFocusState()}");
                }
            }
            _petMenu.OpenForTarget(this);
        }
    }
}
