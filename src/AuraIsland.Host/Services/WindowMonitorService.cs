using System.Windows.Forms;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;

namespace AuraIsland.Host.Services;

public sealed class WindowMonitorService
{
    private static readonly HashSet<string> DesktopShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Start11_Taskbar",
        "Start11_StartMenu",
        "Windows.UI.Core.CoreWindow"
    };

    public List<MonitorInfoDto> GetMonitors()
    {
        var list = new List<MonitorInfoDto>();
        int idx = 1;
        foreach (var screen in Screen.AllScreens)
        {
            list.Add(new MonitorInfoDto
            {
                DeviceName = screen.DeviceName,
                Label = screen.Primary
                    ? $"主显示器 {idx} ({screen.Bounds.Width}×{screen.Bounds.Height})"
                    : $"显示器 {idx} ({screen.Bounds.Width}×{screen.Bounds.Height})",
                IsPrimary = screen.Primary,
                Width = screen.Bounds.Width,
                Height = screen.Bounds.Height
            });
            idx++;
        }
        return list;
    }

    public Screen ResolveTargetScreen(AppConfig config)
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0)
            return Screen.PrimaryScreen!;

        if (config.MonitorMode == "specific" && !string.IsNullOrWhiteSpace(config.MonitorDeviceName))
        {
            var found = screens.FirstOrDefault(s =>
                string.Equals(s.DeviceName, config.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
        }

        if (config.MonitorMode == "follow" && Win32Interop.GetCursorPos(out var pt))
        {
            return Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
        }

        return Screen.PrimaryScreen ?? screens[0];
    }

    public WindowContextDto InspectContext(Screen targetScreen, IntPtr ownWindowHandle, AppConfig config, bool? isLightSystemTheme = null)
    {
        bool isFullscreen = false;
        bool isMaximized = false;

        try
        {
            // 1. Check global D3D fullscreen / presentation state
            if (config.HideOnFullscreen &&
                Win32Interop.SHQueryUserNotificationState(out var qState) == 0 &&
                (qState == Win32Interop.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                 qState == Win32Interop.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE))
            {
                isFullscreen = true;
            }

            // 2. Inspect foreground window on target screen
            IntPtr fg = Win32Interop.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != ownWindowHandle)
            {
                var cls = Win32Interop.GetWindowClassName(fg);
                if (!DesktopShellClasses.Contains(cls))
                {
                    var fgScreen = Screen.FromHandle(fg);
                    if (string.Equals(fgScreen.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (Win32Interop.GetWindowRect(fg, out var rect))
                        {
                            var b = targetScreen.Bounds;
                            bool coversEntireMonitor =
                                rect.Left <= b.Left + 2 &&
                                rect.Top <= b.Top + 2 &&
                                rect.Right >= b.Right - 2 &&
                                rect.Bottom >= b.Bottom - 2;

                            if (coversEntireMonitor && config.HideOnFullscreen)
                            {
                                isFullscreen = true;
                            }
                        }

                        if (!isFullscreen && config.AvoidMaximized)
                        {
                            var placement = new Win32Interop.WINDOWPLACEMENT
                            {
                                length = System.Runtime.InteropServices.Marshal.SizeOf<Win32Interop.WINDOWPLACEMENT>()
                            };
                            if (Win32Interop.GetWindowPlacement(fg, ref placement) &&
                                placement.showCmd == Win32Interop.SW_SHOWMAXIMIZED)
                            {
                                isMaximized = true;
                            }
                        }
                    }
                }
            }
        }
        catch { }

        return new WindowContextDto
        {
            IsFullscreen = isFullscreen,
            IsMaximized = isMaximized,
            IsLightSystemTheme = isLightSystemTheme ?? Win32Interop.IsSystemLightTheme(),
            DragNearTop = false
        };
    }
}
