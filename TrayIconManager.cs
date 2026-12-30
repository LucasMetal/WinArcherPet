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
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _shootOnClickItem;
    private readonly ToolStripMenuItem _randomShootingItem;
    private readonly ToolStripMenuItem _soundItem;
    private readonly ToolStripMenuItem _stickToWindowsItem;
    private readonly Dictionary<string, ToolStripMenuItem> _frequencyItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ToolStripMenuItem> _sizeItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ToolStripMenuItem> _characterItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, ToolStripMenuItem> _lifetimeItems = new();
    private readonly Dictionary<int, ToolStripMenuItem> _maxStuckItems = new();
    private bool _disposed;

    public bool IsMenuOpen { get; private set; }

    public TrayIconManager(MenuCallbacks callbacks, IReadOnlyList<CharacterDescriptor> characters)
    {
        _icon = CreateArrowTrayIcon();

        var menu = new ContextMenuStrip();
        menu.Opened += (_, _) => IsMenuOpen = true;
        menu.Closed += (_, _) => IsMenuOpen = false;

        _pauseItem = new ToolStripMenuItem("Pause");
        _pauseItem.Click += (_, _) => callbacks.TogglePause();
        menu.Items.Add(_pauseItem);

        menu.Items.Add(new ToolStripSeparator());

        _shootOnClickItem = new ToolStripMenuItem("Shoot on Click");
        _shootOnClickItem.Click += (_, _) => callbacks.ToggleShootOnClick();
        menu.Items.Add(_shootOnClickItem);

        _randomShootingItem = new ToolStripMenuItem("Random Shooting");
        _randomShootingItem.Click += (_, _) => callbacks.ToggleRandomShooting();
        menu.Items.Add(_randomShootingItem);

        _soundItem = new ToolStripMenuItem("Sound");
        _soundItem.Click += (_, _) => callbacks.ToggleSound();
        menu.Items.Add(_soundItem);

        var freqMenu = new ToolStripMenuItem("Shot Frequency");
        foreach (string freq in new[] { "Calm", "Normal", "Frequent" })
        {
            string captured = freq;
            var item = new ToolStripMenuItem(freq);
            item.Click += (_, _) => callbacks.SetFrequency(captured);
            freqMenu.DropDownItems.Add(item);
            _frequencyItems[freq] = item;
        }
        menu.Items.Add(freqMenu);

        var sizeMenu = new ToolStripMenuItem("Size");
        foreach (string size in new[] { "Small", "Medium", "Large" })
        {
            string captured = size;
            var item = new ToolStripMenuItem(size);
            item.Click += (_, _) => callbacks.SetSizePreset(captured);
            sizeMenu.DropDownItems.Add(item);
            _sizeItems[size] = item;
        }
        menu.Items.Add(sizeMenu);

        var charMenu = new ToolStripMenuItem("Character");
        foreach (var ch in characters)
        {
            string capturedId = ch.Id;
            var item = new ToolStripMenuItem(ch.DisplayName);
            item.Click += (_, _) => callbacks.SetCharacter(capturedId);
            charMenu.DropDownItems.Add(item);
            _characterItems[ch.Id] = item;
        }
        menu.Items.Add(charMenu);

        var arrowsMenu = new ToolStripMenuItem("Arrows");

        _stickToWindowsItem = new ToolStripMenuItem("Stick to Windows");
        _stickToWindowsItem.Click += (_, _) => callbacks.ToggleStickToWindows();
        arrowsMenu.DropDownItems.Add(_stickToWindowsItem);

        var lifetimeMenu = new ToolStripMenuItem("Lifetime");
        foreach (var (label, seconds) in new[] { ("10s", 10), ("30s", 30), ("60s", 60), ("Forever", 0) })
        {
            int captured = seconds;
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => callbacks.SetArrowLifetimeSeconds(captured);
            lifetimeMenu.DropDownItems.Add(item);
            _lifetimeItems[seconds] = item;
        }
        arrowsMenu.DropDownItems.Add(lifetimeMenu);

        var maxStuckMenu = new ToolStripMenuItem("Max Stuck");
        foreach (int maxCount in new[] { 10, 20, 30 })
        {
            int captured = maxCount;
            var item = new ToolStripMenuItem(maxCount.ToString());
            item.Click += (_, _) => callbacks.SetMaxStuckArrows(captured);
            maxStuckMenu.DropDownItems.Add(item);
            _maxStuckItems[maxCount] = item;
        }
        arrowsMenu.DropDownItems.Add(maxStuckMenu);

        arrowsMenu.DropDownItems.Add(new ToolStripSeparator());

        var clearItem = new ToolStripMenuItem("Clear Arrows");
        clearItem.Click += (_, _) => callbacks.ClearArrows();
        arrowsMenu.DropDownItems.Add(clearItem);

        menu.Items.Add(arrowsMenu);

        menu.Items.Add(new ToolStripSeparator());

        var resetItem = new ToolStripMenuItem("Reset Position");
        resetItem.Click += (_, _) => callbacks.ResetPosition();
        menu.Items.Add(resetItem);

        menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => callbacks.ExitApp();
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "WinArcherPet",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => callbacks.TogglePause();
    }

    public void SyncMenuState(MenuStateSnapshot state)
    {
        if (_disposed)
        {
            return;
        }

        _pauseItem.Text = state.IsPaused ? "Resume" : "Pause";
        _shootOnClickItem.Checked = state.ShootOnClick;
        _randomShootingItem.Checked = state.RandomShooting;
        _soundItem.Checked = state.SoundEnabled;

        foreach (var (key, item) in _frequencyItems)
        {
            item.Checked = string.Equals(key, state.Frequency, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var (key, item) in _sizeItems)
        {
            item.Checked = string.Equals(key, state.SizePreset, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var (key, item) in _characterItems)
        {
            item.Checked = string.Equals(key, state.CharacterId, StringComparison.OrdinalIgnoreCase);
        }

        _stickToWindowsItem.Checked = state.StickToWindows;

        foreach (var (seconds, item) in _lifetimeItems)
        {
            item.Checked = seconds == state.ArrowLifetimeSeconds;
        }

        foreach (var (maxCount, item) in _maxStuckItems)
        {
            item.Checked = maxCount == state.MaxStuckArrows;
        }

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
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
