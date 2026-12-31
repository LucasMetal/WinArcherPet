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
            Text = "Windows Archer Pet",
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
        _notifyIcon.Text = state.IsPaused ? "Windows Archer Pet (Paused)" : "Windows Archer Pet";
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

            // Red & cream-white swept fletching vanes (behind shaft, matching in-app arrow)
            using var outlinePen = new Pen(Color.FromArgb(59, 36, 22), 1.5f)
            {
                LineJoin = LineJoin.Round
            };
            PointF[] topFletch =
            [
                new(13.4f, 16.6f),
                new(7.3f, 16.9f),
                new(5.2f, 20.2f),
                new(9.2f, 20.8f)
            ];
            PointF[] bottomFletch =
            [
                new(15.4f, 18.6f),
                new(15.1f, 24.7f),
                new(11.8f, 26.8f),
                new(11.2f, 22.8f)
            ];
            using var fletchBrush = new SolidBrush(Color.FromArgb(196, 69, 54));
            using var creamBrush = new SolidBrush(Color.FromArgb(244, 236, 216));
            g.FillPolygon(fletchBrush, topFletch);
            g.DrawPolygon(outlinePen, topFletch);
            g.FillPolygon(creamBrush, bottomFletch);
            g.DrawPolygon(outlinePen, bottomFletch);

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
            g.DrawLine(shaftOutline, 8.8f, 23.2f, 20.6f, 11.4f);
            g.DrawLine(shaftWood, 8.8f, 23.2f, 20.6f, 11.4f);

            // Arrowhead
            PointF[] head =
            [
                new(23.6f, 8.4f),
                new(14.8f, 11.2f),
                new(20.8f, 17.2f)
            ];
            g.FillPolygon(creamBrush, head);
            g.DrawPolygon(outlinePen, head);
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
