using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WinArcherPet.Characters;
using WinArcherPet.Interop;
using WinArcherPet.Windows;

namespace WinArcherPet;

public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly PetContextMenu _menu;
    private bool _disposed;

    public bool IsMenuOpen => _menu.IsOpen;
    public event Action? MenuOpened;
    public event Action? MenuClosed;

    public TrayIconManager(MenuCallbacks callbacks, IReadOnlyList<CharacterDescriptor> characters)
    {
        _icon = CreateArrowTrayIcon();

        _menu = new PetContextMenu(callbacks, characters, "tray");
        _menu.Opened += () => MenuOpened?.Invoke();
        _menu.Closed += () => MenuClosed?.Invoke();

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "WinArcherPet",
            Visible = true
        };

        _notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                _menu.OpenAtCursor();
            }
        };

        _notifyIcon.DoubleClick += (_, _) => callbacks.TogglePause();
    }

    public void SyncMenuState(MenuStateSnapshot state)
    {
        if (_disposed)
        {
            return;
        }

        _menu.SyncState(state);
        _notifyIcon.Text = state.IsPaused ? "WinArcherPet (Paused)" : "WinArcherPet";
    }

    private static Icon CreateArrowTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Turquoise circular badge background
            using var bgBrush = new SolidBrush(Color.FromArgb(42, 157, 143));
            using var borderPen = new Pen(Color.FromArgb(59, 36, 22), 2.2f);
            g.FillEllipse(bgBrush, 2, 2, 28, 28);
            g.DrawEllipse(borderPen, 2, 2, 28, 28);

            // Diagonal cartoon arrow pointing up-right
            using var shaftOutline = new Pen(Color.FromArgb(59, 36, 22), 4.6f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            using var shaftWood = new Pen(Color.FromArgb(216, 166, 108), 2.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawLine(shaftOutline, 8, 24, 22, 10);
            g.DrawLine(shaftWood, 8, 24, 22, 10);

            // Arrowhead
            PointF[] head =
            [
                new(25, 7),
                new(16, 10),
                new(22, 16)
            ];
            using var headBrush = new SolidBrush(Color.FromArgb(244, 236, 216));
            using var headPen = new Pen(Color.FromArgb(59, 36, 22), 1.5f);
            g.FillPolygon(headBrush, head);
            g.DrawPolygon(headPen, head);

            // Crimson fletching feathers
            PointF[] f1 = [new(7, 25), new(6, 19), new(11, 21)];
            PointF[] f2 = [new(7, 25), new(13, 26), new(11, 21)];
            using var fletchBrush = new SolidBrush(Color.FromArgb(196, 69, 54));
            g.FillPolygon(fletchBrush, f1);
            g.FillPolygon(fletchBrush, f2);
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _menu.Close();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
