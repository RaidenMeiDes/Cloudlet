using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AuraIsland.Host.Native;

namespace AuraIsland.Host.Services;

public sealed class TrayAndHotkeyService : IDisposable
{
    private const int HotkeyId = 0xA1B2;
    private readonly NotifyIcon _notifyIcon;
    private IntPtr _hotkeyHwnd;
    private bool _hotkeyRegistered;

    public event Action? ToggleIslandRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExitRequested;

    public TrayAndHotkeyService()
    {
        _notifyIcon = new NotifyIcon
        {
            Icon = CreateIslandTrayIcon(),
            Text = "Cloudlet 云檐",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("展开 / 收起云檐", null, (_, _) => ToggleIslandRequested?.Invoke());
        menu.Items.Add("打开设置中心", null, (_, _) => OpenSettingsRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 Cloudlet", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
    }

    public bool RegisterHotkey(IntPtr hwnd, string hotkeyExpr)
    {
        UnregisterHotkey();
        _hotkeyHwnd = hwnd;

        if (hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(hotkeyExpr))
            return true;

        if (!TryParseHotkey(hotkeyExpr, out uint mods, out uint vk))
            return false;

        _hotkeyRegistered = Win32Interop.RegisterHotKey(hwnd, HotkeyId, mods | Win32Interop.MOD_NOREPEAT, vk);
        return _hotkeyRegistered;
    }

    public void UnregisterHotkey()
    {
        if (_hotkeyRegistered && _hotkeyHwnd != IntPtr.Zero)
        {
            Win32Interop.UnregisterHotKey(_hotkeyHwnd, HotkeyId);
            _hotkeyRegistered = false;
        }
    }

    public bool HandleWindowMessage(int msg, IntPtr wParam)
    {
        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            ToggleIslandRequested?.Invoke();
            return true;
        }
        return false;
    }

    internal static bool TryParseHotkey(string expr, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        var parts = expr.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var raw in parts)
        {
            var p = raw.ToUpperInvariant();
            switch (p)
            {
                case "ALT": modifiers |= Win32Interop.MOD_ALT; break;
                case "CTRL":
                case "CONTROL": modifiers |= Win32Interop.MOD_CONTROL; break;
                case "SHIFT": modifiers |= Win32Interop.MOD_SHIFT; break;
                case "WIN": modifiers |= Win32Interop.MOD_WIN; break;
                case "SPACE": vk = 0x20; break;
                case "TAB": vk = 0x09; break;
                default:
                    if (p.Length == 1 && char.IsLetterOrDigit(p[0]))
                    {
                        vk = p[0];
                    }
                    else if (p.StartsWith("F") && int.TryParse(p[1..], out int fNum) && fNum is >= 1 and <= 12)
                    {
                        vk = (uint)(0x70 + fNum - 1);
                    }
                    break;
            }
        }
        return vk != 0;
    }

    private static Icon CreateIslandTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new LinearGradientBrush(
                new Rectangle(2, 9, 28, 14),
                Color.FromArgb(255, 22, 24, 34),
                Color.FromArgb(255, 10, 12, 18),
                LinearGradientMode.Horizontal);
            using var path = RoundedRect(new Rectangle(2, 9, 28, 14), 7);
            g.FillPath(bgBrush, path);

            using var borderPen = new Pen(Color.FromArgb(220, 96, 165, 250), 1.6f);
            g.DrawPath(borderPen, path);

            using var dotBrush = new SolidBrush(Color.FromArgb(255, 96, 165, 250));
            g.FillEllipse(dotBrush, 7, 13, 6, 6);

            using var barBrush = new SolidBrush(Color.FromArgb(230, 192, 132, 252));
            g.FillRectangle(barBrush, 17, 13, 2, 6);
            g.FillRectangle(barBrush, 20, 12, 2, 8);
            g.FillRectangle(barBrush, 23, 14, 2, 4);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            Win32Interop.DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        UnregisterHotkey();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
