using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;
using Microsoft.Web.WebView2.Core;

namespace AuraIsland.Host;

public partial class IslandWindow : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly App _app;
    private readonly DispatcherTimer _hitTestTimer;
    private readonly DispatcherTimer _contextTimer;

    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private bool _webViewReady;
    private bool _eventsSubscribed;
    private bool _interactiveFocus;
    private bool _isDraggingWindow;
    private Win32Interop.POINT _dragStartCursorPx;
    private Win32Interop.RECT _dragStartWinRect;
    private Screen? _dragTargetScreen;
    private Rect _pillBoundsDip = new(202, 8, 196, 36);
    private double _pillRadiusDip = 18;
    private (int l, int t, int r, int b, int rad) _lastRegionPx = (-1, -1, -1, -1, -1);
    private (int x, int y, int w, int h) _lastWinPosPx = (-99999, -99999, 0, 0);
    private string _currentScreenDevice = string.Empty;
    private string _registeredHotkey = string.Empty;
    private string? _pendingHotkeyWarning;
    private bool _isLightSystemTheme = Win32Interop.IsSystemLightTheme();
    private IntPtr _lastForegroundHwnd;
    private bool _uiExpanded;
    private string _uiActiveTab = "media";
    private bool _uiHidden;
    private bool _uiSlimMode;
    private volatile bool _uiSpectrumVisible = true;
    private WindowContextDto _lastContext = new();

    public IslandWindow(App app)
    {
        _app = app;
        InitializeComponent();

        WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        Deactivated += OnWindowDeactivated;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        PreviewDragOver += OnWindowDragOver;
        Drop += OnWindowDrop;

        // Only runs during active window drag (120fps); stopped whenever idle
        _hitTestTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _hitTestTimer.Tick += OnHitTestTick;

        _contextTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _contextTimer.Tick += OnContextTick;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_TOOLWINDOW, true);
        Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_NOACTIVATE, true);

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        if (_hwndSource?.CompositionTarget != null)
        {
            _hwndSource.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
        }
        Win32Interop.EnableTransparentFramelessDwm(_hwnd);
        _hwndSource?.AddHook(WndProc);

        var initialHotkey = _app.ConfigService.Current.Hotkey;
        _registeredHotkey = initialHotkey;
        if (!_app.TrayService.RegisterHotkey(_hwnd, initialHotkey))
        {
            _pendingHotkeyWarning = initialHotkey;
        }
        _app.ClipboardService.AttachWindow(_hwnd);

        _lastContext = new WindowContextDto { IsLightSystemTheme = _isLightSystemTheme };
        PositionOnTargetMonitor(force: true);
        UpdateWindowRegion(force: true);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await WebView.EnsureCoreWebView2Async(_app.SharedWebViewEnv);
            var core = WebView.CoreWebView2;

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;

            var wwwroot = _app.GetWwwRootPath();
            if (File.Exists(Path.Combine(wwwroot, "index.html")))
            {
                core.SetVirtualHostNameToFolderMapping(
                    "app.cloudlet.local",
                    wwwroot,
                    CoreWebView2HostResourceAccessKind.Allow);
            }
            else if (App.GetValidatedDevUrl() == null)
            {
                System.Windows.MessageBox.Show(
                    "未找到界面资源目录 (wwwroot/index.html)，请确保完整解压压缩包后再运行 Cloudlet.exe。",
                    "Cloudlet",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                _app.ExitApplication();
                return;
            }

            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationCompleted += OnNavigationCompleted;

            SubscribeServiceEvents();
            core.Navigate(_app.ResolveUiUrl("#/"));

            _contextTimer.Start();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"WebView2 初始化失败: {ex.Message}", "Cloudlet", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!_app.IsAllowedUiOrigin(e.Uri))
        {
            e.Cancel = true;
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess) return;
        _webViewReady = true;
        PushFullSnapshot();
        if (!string.IsNullOrEmpty(_pendingHotkeyWarning))
        {
            var failedHotkey = _pendingHotkeyWarning;
            _pendingHotkeyWarning = null;
            EmitHotkeyConflictWarning(failedHotkey);
        }
    }

    private void OnMediaChanged(MediaStateDto dto) => PostEvent("media:update", dto);
    private void OnMediaTimelineUpdated(MediaTimelineDto dto) => PostEvent("media:timeline", dto);
    private void OnSpectrumUpdated(double[] bands)
    {
        if (!_uiSpectrumVisible) return;
        PostEvent("media:spectrum", bands);
    }
    private void OnHudTriggered(HudEventDto dto) => PostEvent("hud:event", dto);
    private void OnHardwareStatsUpdated(HardwareStatsDto dto) => PostEvent("hardware:update", dto);
    private void OnShelfChanged(List<ShelfItemDto> items) => PostEvent("shelf:update", items);
    private void OnClipboardChanged(List<ClipboardItemDto> items) => PostEvent("clipboard:update", items);
    private void OnNotesChanged(List<NoteItemDto> items) => PostEvent("notes:update", items);

    private void SubscribeServiceEvents()
    {
        if (_eventsSubscribed) return;
        _eventsSubscribed = true;
        _app.MediaService.MediaChanged += OnMediaChanged;
        _app.MediaService.TimelineUpdated += OnMediaTimelineUpdated;
        _app.AudioSpectrumService.SpectrumUpdated += OnSpectrumUpdated;
        _app.SystemHudService.HudTriggered += OnHudTriggered;
        _app.HardwareService.StatsUpdated += OnHardwareStatsUpdated;
        _app.ShelfService.ShelfChanged += OnShelfChanged;
        _app.ClipboardService.ClipboardChanged += OnClipboardChanged;
        _app.NotesService.NotesChanged += OnNotesChanged;
    }

    private void UnsubscribeServiceEvents()
    {
        if (!_eventsSubscribed) return;
        _eventsSubscribed = false;
        _app.MediaService.MediaChanged -= OnMediaChanged;
        _app.MediaService.TimelineUpdated -= OnMediaTimelineUpdated;
        _app.AudioSpectrumService.SpectrumUpdated -= OnSpectrumUpdated;
        _app.SystemHudService.HudTriggered -= OnHudTriggered;
        _app.HardwareService.StatsUpdated -= OnHardwareStatsUpdated;
        _app.ShelfService.ShelfChanged -= OnShelfChanged;
        _app.ClipboardService.ClipboardChanged -= OnClipboardChanged;
        _app.NotesService.NotesChanged -= OnNotesChanged;
    }

    private void EmitHotkeyConflictWarning(string hotkey)
    {
        _app.SystemHudService.Emit(new HudEventDto
        {
            Kind = "info",
            Title = $"快捷键 {hotkey} 注册失败",
            Subtitle = "可能被其他程序占用，请在设置中更换",
            Accent = "#f59e0b",
            DurationMs = 3400
        });
    }

    private void UpdateSpectrumVisibility()
    {
        bool fsHidden = _lastContext.IsFullscreen && _app.ConfigService.Current.HideOnFullscreen;
        _uiSpectrumVisible = !fsHidden && !_uiHidden && !_uiSlimMode && (!_uiExpanded || _uiActiveTab == "media");
    }

    public void OnConfigChanged(AppConfig cfg)
    {
        Dispatcher.Invoke(() =>
        {
            if (!string.Equals(_registeredHotkey, cfg.Hotkey, StringComparison.OrdinalIgnoreCase))
            {
                _registeredHotkey = cfg.Hotkey;
                if (!_app.TrayService.RegisterHotkey(_hwnd, cfg.Hotkey))
                {
                    EmitHotkeyConflictWarning(cfg.Hotkey);
                }
            }
            UpdateSpectrumVisibility();
            PositionOnTargetMonitor(force: true);
            PostEvent("config:update", cfg);
        });
    }

    public void ToggleExpandFromHost()
    {
        PostEvent("host:toggleExpand", new { });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_app.TrayService.HandleWindowMessage(msg, wParam))
        {
            handled = true;
            return IntPtr.Zero;
        }

        if (_app.ClipboardService.HandleWindowMessage(msg))
        {
            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_interactiveFocus)
        {
            _interactiveFocus = false;
            Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_NOACTIVATE, true);
            PostEvent("host:blurCollapse", new { });
        }
    }

    private void OnHitTestTick(object? sender, EventArgs e)
    {
        if (_hwnd == IntPtr.Zero || !_isDraggingWindow)
        {
            _hitTestTimer.Stop();
            return;
        }

        HandleActiveWindowDragTick();
    }

    private void StartWindowDrag()
    {
        if (_hwnd == IntPtr.Zero || _app.ConfigService.Current.LockPosition) return;
        // Guard against phantom drags if mouse button was already released
        if ((Win32Interop.GetAsyncKeyState(Win32Interop.VK_LBUTTON) & 0x8000) == 0)
        {
            PostEvent("window:dragEnd", new { });
            return;
        }
        if (!Win32Interop.GetCursorPos(out _dragStartCursorPx)) return;
        if (!Win32Interop.GetWindowRect(_hwnd, out _dragStartWinRect)) return;

        _dragTargetScreen = _app.WindowMonitorService.ResolveTargetScreen(_app.ConfigService.Current);
        _isDraggingWindow = true;
        _hitTestTimer.Start();
    }

    private void HandleActiveWindowDragTick()
    {
        bool leftDown = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LBUTTON) & 0x8000) != 0;
        if (!Win32Interop.GetCursorPos(out var cur))
        {
            FinishWindowDrag();
            return;
        }

        var screen = _app.ConfigService.Current.MonitorMode == "follow"
            ? Screen.FromPoint(new System.Drawing.Point(cur.X, cur.Y))
            : (_dragTargetScreen ?? _app.WindowMonitorService.ResolveTargetScreen(_app.ConfigService.Current));

        var centerPt = new Win32Interop.POINT
        {
            X = screen.Bounds.Left + screen.Bounds.Width / 2,
            Y = screen.Bounds.Top + 10
        };
        IntPtr hMon = Win32Interop.MonitorFromPoint(centerPt, 2);
        var (sx, sy) = Win32Interop.GetMonitorScale(hMon);

        int dx = cur.X - _dragStartCursorPx.X;
        int dy = cur.Y - _dragStartCursorPx.Y;

        int winW = (int)Math.Round(Width * sx);
        int winH = (int)Math.Round(Height * sy);
        int targetX = _dragStartWinRect.Left + dx;
        int targetY = _dragStartWinRect.Top + dy;

        // Magnetic snap to horizontal center (±14px) and top edge (±12px)
        int centerWinX = screen.Bounds.Left + (screen.Bounds.Width - winW) / 2;
        if (Math.Abs(targetX - centerWinX) <= (int)Math.Round(14 * sx))
        {
            targetX = centerWinX;
        }
        if (Math.Abs(targetY - screen.Bounds.Top) <= (int)Math.Round(12 * sy))
        {
            targetY = screen.Bounds.Top;
        }

        // Clamp so the visible pill stays cleanly inside the monitor bounds
        int pillLeftPx = (int)Math.Round(_pillBoundsDip.X * sx);
        int pillRightPx = (int)Math.Round(_pillBoundsDip.Right * sx);
        int pillBottomPx = (int)Math.Round(_pillBoundsDip.Bottom * sy);

        int minWinX = screen.Bounds.Left + 6 - pillLeftPx;
        int maxWinX = screen.Bounds.Right - 6 - pillRightPx;
        int minWinY = screen.Bounds.Top;
        int maxWinY = screen.Bounds.Bottom - 8 - Math.Max(40, pillBottomPx);

        targetX = Math.Clamp(targetX, minWinX, Math.Max(minWinX, maxWinX));
        targetY = Math.Clamp(targetY, minWinY, Math.Max(minWinY, maxWinY));

        bool sizeChanged = winW != _lastWinPosPx.w || winH != _lastWinPosPx.h;
        uint flags = Win32Interop.SWP_NOACTIVATE | (sizeChanged ? 0u : Win32Interop.SWP_NOSIZE);
        Win32Interop.SetWindowPos(_hwnd, Win32Interop.HWND_TOPMOST, targetX, targetY, winW, winH, flags);
        _lastWinPosPx = (targetX, targetY, winW, winH);
        _currentScreenDevice = screen.DeviceName;

        if (!leftDown)
        {
            FinishWindowDrag(screen, targetX, targetY, winW, sx, sy);
        }
    }

    private void FinishWindowDrag(Screen? screen = null, int? finalX = null, int? finalY = null, int? winW = null, double sx = 1.0, double sy = 1.0)
    {
        _isDraggingWindow = false;
        _hitTestTimer.Stop();

        if (screen != null && finalX.HasValue && finalY.HasValue && winW.HasValue)
        {
            int centerWinX = screen.Bounds.Left + (screen.Bounds.Width - winW.Value) / 2;
            int offsetXDip = (int)Math.Round((finalX.Value - centerWinX) / sx);
            int offsetYDip = Math.Max(0, (int)Math.Round((finalY.Value - screen.Bounds.Top) / sy));

            var cur = _app.ConfigService.Current;
            if (cur.OffsetX != offsetXDip || cur.OffsetY != offsetYDip)
            {
                var copy = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(cur))!;
                copy.OffsetX = offsetXDip;
                copy.OffsetY = offsetYDip;
                _app.ConfigService.Update(copy);
            }
        }

        PostEvent("window:dragEnd", new { });
    }

    private void ApplyEmptyRegion()
    {
        var empty = (0, 0, 0, 0, 0);
        if (_lastRegionPx == empty) return;
        _lastRegionPx = empty;
        Win32Interop.ApplyRoundedWindowRegion(_hwnd, 0, 0, 0, 0, 0);
    }

    private void UpdateWindowRegion(bool force)
    {
        if (_hwnd == IntPtr.Zero) return;

        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX;
        double sy = dpi.DpiScaleY;

        // Tightly hug the exact pill bounds (only 2px margin) so everything outside is 100% OS-native click-through
        const double pad = 2.0;
        int left = Math.Max(0, (int)Math.Floor((_pillBoundsDip.X - pad) * sx));
        int top = Math.Max(0, (int)Math.Floor((_pillBoundsDip.Y - pad) * sy));
        int right = Math.Min((int)Math.Ceiling(Width * sx), (int)Math.Ceiling((_pillBoundsDip.Right + pad) * sx));
        int bottom = Math.Min((int)Math.Ceiling(Height * sy), (int)Math.Ceiling((_pillBoundsDip.Bottom + pad) * sy));
        int radiusPx = (int)Math.Round(Math.Min(_pillRadiusDip + pad, Math.Min(_pillBoundsDip.Width, _pillBoundsDip.Height) / 2.0 + pad) * sx);

        var next = (left, top, right, bottom, radiusPx);
        if (!force && next == _lastRegionPx) return;
        _lastRegionPx = next;
        Win32Interop.ApplyRoundedWindowRegion(_hwnd, left, top, right, bottom, radiusPx);
    }

    private void OnContextTick(object? sender, EventArgs e)
    {
        if (_hwnd == IntPtr.Zero) return;

        var cfg = _app.ConfigService.Current;
        var targetScreen = _app.WindowMonitorService.ResolveTargetScreen(cfg);
        PositionOnTargetMonitor(force: false, preResolved: targetScreen);

        var ctx = _app.WindowMonitorService.InspectContext(targetScreen, _hwnd, cfg, _isLightSystemTheme);

        bool changed =
            ctx.IsFullscreen != _lastContext.IsFullscreen ||
            ctx.IsMaximized != _lastContext.IsMaximized ||
            ctx.IsLightSystemTheme != _lastContext.IsLightSystemTheme;

        if (changed)
        {
            _lastContext = ctx;
            UpdateSpectrumVisibility();
            if (ctx.IsFullscreen && cfg.HideOnFullscreen)
            {
                ApplyEmptyRegion();
            }
            else
            {
                UpdateWindowRegion(force: true);
            }
            PostEvent("window:context", ctx);
        }

        // Only re-assert topmost when foreground window changed, context transitioned, or WS_EX_TOPMOST was lost
        if (!ctx.IsFullscreen)
        {
            IntPtr fg = Win32Interop.GetForegroundWindow();
            bool isTopMost = (Win32Interop.GetWindowLongPtr(_hwnd, Win32Interop.GWL_EXSTYLE).ToInt64() & Win32Interop.WS_EX_TOPMOST) != 0;
            if (changed || fg != _lastForegroundHwnd || !isTopMost)
            {
                _lastForegroundHwnd = fg;
                Win32Interop.SetWindowPos(_hwnd, Win32Interop.HWND_TOPMOST, 0, 0, 0, 0,
                    Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE);
            }
        }
    }

    private void PositionOnTargetMonitor(bool force, Screen? preResolved = null, bool checkBounds = false)
    {
        if (_isDraggingWindow) return;
        try
        {
            var cfg = _app.ConfigService.Current;
            var screen = preResolved ?? _app.WindowMonitorService.ResolveTargetScreen(cfg);
            bool screenChanged = !string.Equals(screen.DeviceName, _currentScreenDevice, StringComparison.OrdinalIgnoreCase);
            if (!force && !screenChanged && !checkBounds)
                return;

            _currentScreenDevice = screen.DeviceName;
            var centerPt = new Win32Interop.POINT
            {
                X = screen.Bounds.Left + screen.Bounds.Width / 2,
                Y = screen.Bounds.Top + 10
            };
            IntPtr hMon = Win32Interop.MonitorFromPoint(centerPt, 2);
            var (scaleX, scaleY) = Win32Interop.GetMonitorScale(hMon);

            int physW = (int)Math.Round(Width * scaleX);
            int physH = (int)Math.Round(Height * scaleY);
            int centerWinX = screen.Bounds.Left + (screen.Bounds.Width - physW) / 2;
            int physX = centerWinX + (int)Math.Round(cfg.OffsetX * scaleX);
            int physY = screen.Bounds.Top + (int)Math.Round(Math.Max(0, cfg.OffsetY) * scaleY);

            // Auto-keep the active pill/expanded panel 100% inside the monitor without slicing at edges
            int pillLeftPx = (int)Math.Round(_pillBoundsDip.X * scaleX);
            int pillRightPx = (int)Math.Round(_pillBoundsDip.Right * scaleX);
            int pillBottomPx = (int)Math.Round(_pillBoundsDip.Bottom * scaleY);

            int minWinX = screen.Bounds.Left + 6 - pillLeftPx;
            int maxWinX = screen.Bounds.Right - 6 - pillRightPx;
            int minWinY = screen.Bounds.Top;
            int maxWinY = screen.Bounds.Bottom - 8 - Math.Max(40, pillBottomPx);

            physX = Math.Clamp(physX, minWinX, Math.Max(minWinX, maxWinX));
            physY = Math.Clamp(physY, minWinY, Math.Max(minWinY, maxWinY));

            var nextPos = (physX, physY, physW, physH);
            if (_hwnd != IntPtr.Zero && (force || nextPos != _lastWinPosPx))
            {
                _lastWinPosPx = nextPos;
                Win32Interop.SetWindowPos(_hwnd, Win32Interop.HWND_TOPMOST, physX, physY, physW, physH, Win32Interop.SWP_NOACTIVATE);
                UpdateWindowRegion(force: screenChanged);
            }
        }
        catch { }
    }

    private void OnWindowDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (!_app.ConfigService.Current.EnableShelf)
        {
            e.Effects = System.Windows.DragDropEffects.None;
            e.Handled = true;
            return;
        }

        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ||
            e.Data.GetDataPresent(System.Windows.DataFormats.UnicodeText) ||
            e.Data.GetDataPresent(System.Windows.DataFormats.Bitmap))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            PostEvent("shelf:dragHover", new { hovering = true });
        }
        else
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnWindowDrop(object sender, System.Windows.DragEventArgs e)
    {
        PostEvent("shelf:dragHover", new { hovering = false });
        if (!_app.ConfigService.Current.EnableShelf) return;

        try
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    _app.ShelfService.AddFilePaths(files);
                    PostEvent("shelf:focusTab", new { });
                }
            }
            else if (e.Data.GetDataPresent(System.Windows.DataFormats.UnicodeText))
            {
                var text = e.Data.GetData(System.Windows.DataFormats.UnicodeText) as string;
                if (!string.IsNullOrWhiteSpace(text))
                {
                    _app.ShelfService.AddTextSnippet(text);
                    PostEvent("shelf:focusTab", new { });
                }
            }
        }
        catch { }
        e.Handled = true;
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!_app.IsAllowedUiOrigin(e.Source)) return;
        try
        {
            var env = JsonSerializer.Deserialize<IpcEnvelope>(e.WebMessageAsJson, JsonOptions);
            if (env == null || string.IsNullOrEmpty(env.Type)) return;
            HandleUiCommand(env, e.AdditionalObjects);
        }
        catch { }
    }

    private void HandleUiCommand(IpcEnvelope env, IReadOnlyList<object>? additionalObjects = null)
    {
        switch (env.Type)
        {
            case "ui:ready":
                PushFullSnapshot();
                break;

            case "ui:requestFocus":
                _interactiveFocus = true;
                Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_NOACTIVATE, false);
                Activate();
                WebView.Focus();
                break;

            case "ui:releaseFocus":
                if (_interactiveFocus)
                {
                    _interactiveFocus = false;
                    Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_NOACTIVATE, true);
                }
                break;

            case "window:startDrag":
                StartWindowDrag();
                break;

            case "window:resetPosition":
                {
                    var cur = _app.ConfigService.Current;
                    var copy = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(cur))!;
                    copy.OffsetX = 0;
                    copy.OffsetY = 0;
                    _app.ConfigService.Update(copy);
                    _app.SystemHudService.Emit(new HudEventDto
                    {
                        Kind = "info",
                        Title = "已重置到顶部居中",
                        Accent = "#38bdf8",
                        DurationMs = 1500
                    });
                }
                break;

            case "ui:bounds":
                if (env.Payload.HasValue)
                {
                    var b = env.Payload.Value.Deserialize<UiBoundsPayload>(JsonOptions);
                    if (b != null && b.Width > 10 && b.Height > 4)
                    {
                        _pillBoundsDip = new Rect(b.X, b.Y, b.Width, b.Height);
                        _pillRadiusDip = b.Radius > 0 ? b.Radius : Math.Min(b.Width, b.Height) / 2.0;
                        if (!_isDraggingWindow && (_app.ConfigService.Current.OffsetX != 0 || _app.ConfigService.Current.OffsetY != 0))
                        {
                            PositionOnTargetMonitor(force: false, checkBounds: true);
                        }
                        if (_lastContext.IsFullscreen && _app.ConfigService.Current.HideOnFullscreen)
                        {
                            ApplyEmptyRegion();
                        }
                        else
                        {
                            UpdateWindowRegion(force: false);
                        }
                        if (_interactiveFocus != b.InteractiveFocus)
                        {
                            _interactiveFocus = b.InteractiveFocus;
                            Win32Interop.SetWindowExStyleFlag(_hwnd, Win32Interop.WS_EX_NOACTIVATE, !_interactiveFocus);
                            if (_interactiveFocus)
                            {
                                Activate();
                                WebView.Focus();
                            }
                        }
                    }
                }
                break;

            case "media:toggle":
                _ = _app.MediaService.TogglePlayPauseAsync();
                break;
            case "media:next":
                _ = _app.MediaService.NextAsync();
                break;
            case "media:prev":
                _ = _app.MediaService.PreviousAsync();
                break;
            case "media:seek":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("seconds", out var secEl))
                {
                    _ = _app.MediaService.SeekAsync(secEl.GetDouble());
                }
                break;
            case "media:selectSession":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var sessId))
                {
                    _ = _app.MediaService.SelectSessionAsync(sessId.GetString() ?? "");
                }
                break;

            case "volume:delta":
                if (_app.ConfigService.Current.ScrollVolume && env.Payload.HasValue && env.Payload.Value.TryGetProperty("delta", out var dEl))
                {
                    _app.SystemHudService.AdjustVolume((float)dEl.GetDouble());
                }
                break;
            case "volume:toggleMute":
                _app.SystemHudService.ToggleMute();
                break;

            case "config:cycleTheme":
                {
                    var cur = _app.ConfigService.Current;
                    var copy = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(cur))!;
                    copy.Theme = cur.Theme switch
                    {
                        "pearl" => "aurora",
                        "aurora" => "glass",
                        "glass" => "adaptive",
                        "adaptive" => "oled",
                        _ => "pearl"
                    };
                    _app.ConfigService.Update(copy);
                    string themeLabel = copy.Theme switch
                    {
                        "pearl" => "晨光云白",
                        "aurora" => "极光柔雾",
                        "glass" => "Fluent 冰晶玻璃",
                        "adaptive" => "系统自适应",
                        _ => "OLED 深邃纯黑"
                    };
                    _app.SystemHudService.Emit(new HudEventDto
                    {
                        Kind = "info",
                        Title = $"已切换主题：{themeLabel}",
                        Accent = "#38bdf8",
                        DurationMs = 1600
                    });
                }
                break;

            case "ui:activity":
                if (env.Payload.HasValue)
                {
                    _uiExpanded = env.Payload.Value.TryGetProperty("expanded", out var expEl) && expEl.GetBoolean();
                    _uiActiveTab = env.Payload.Value.TryGetProperty("activeTab", out var tabEl) ? (tabEl.GetString() ?? "") : "";
                    _uiHidden = env.Payload.Value.TryGetProperty("hidden", out var hidEl) && hidEl.GetBoolean();
                    _uiSlimMode = env.Payload.Value.TryGetProperty("slimMode", out var slimEl) && slimEl.GetBoolean();
                    UpdateSpectrumVisibility();

                    bool needsIdle = _app.ConfigService.Current.IdleMetric != "none";
                    _app.HardwareService.SetSamplingCadence(_uiExpanded && _uiActiveTab == "monitor", needsIdle);
                    if (_uiExpanded && _uiActiveTab == "media" && _app.MediaService.Current.IsPlaying)
                    {
                        _app.AudioSpectrumService.NotifyAudioExpected(true);
                    }
                }
                break;

            case "shelf:dropFiles":
                if (additionalObjects != null && additionalObjects.Count > 0)
                {
                    var paths = new List<string>();
                    foreach (var obj in additionalObjects)
                    {
                        if (obj is CoreWebView2File file && !string.IsNullOrWhiteSpace(file.Path))
                        {
                            paths.Add(file.Path);
                        }
                    }
                    if (paths.Count > 0)
                    {
                        _app.ShelfService.AddFilePaths(paths);
                    }
                }
                break;
            case "shelf:dragOut":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var dragId))
                {
                    var id = dragId.GetString();
                    if (!string.IsNullOrEmpty(id))
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            _app.ShelfService.StartNativeDragOut(this, id);
                            PostEvent("shelf:dragOutEnd", new { });
                        });
                    }
                }
                break;
            case "shelf:dragOutMultiple":
                {
                    List<string>? ids = null;
                    if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("ids", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
                    {
                        ids = idsEl.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => !string.IsNullOrEmpty(x)).ToList();
                    }
                    Dispatcher.BeginInvoke(() =>
                    {
                        _app.ShelfService.StartNativeDragOutMultiple(this, ids);
                        PostEvent("shelf:dragOutEnd", new { });
                    });
                }
                break;
            case "shelf:pasteClipboard":
                Dispatcher.BeginInvoke(() =>
                {
                    var msg = _app.ShelfService.PasteFromClipboard();
                    _app.SystemHudService.Emit(new HudEventDto
                    {
                        Kind = "info",
                        Title = msg ?? "剪贴板为空或暂不支持该格式",
                        Accent = msg != null ? "#34d399" : "#94a3b8",
                        DurationMs = 1800
                    });
                });
                break;
            case "shelf:open":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var openId))
                    _app.ShelfService.OpenItem(openId.GetString() ?? "");
                break;
            case "shelf:reveal":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var revId))
                    _app.ShelfService.RevealInExplorer(revId.GetString() ?? "");
                break;
            case "shelf:remove":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var remId))
                    _app.ShelfService.Remove(remId.GetString() ?? "");
                break;
            case "shelf:clear":
                _app.ShelfService.ClearAll();
                break;
            case "shelf:addText":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("text", out var txtEl))
                    _app.ShelfService.AddTextSnippet(txtEl.GetString() ?? "");
                break;
            case "shelf:addImageDataUrl":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("dataUrl", out var imgEl))
                {
                    string? name = env.Payload.Value.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    _app.ShelfService.AddImageDataUrl(imgEl.GetString() ?? "", name);
                }
                break;
            case "shelf:pickFiles":
                Dispatcher.BeginInvoke(() =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "选择要暂存到灵动岛的文件" };
                    if (dlg.ShowDialog() == true)
                    {
                        _app.ShelfService.AddFilePaths(dlg.FileNames);
                    }
                });
                break;

            case "clipboard:copy":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var cid))
                    _app.ClipboardService.CopyItemToClipboard(cid.GetString() ?? "");
                break;
            case "clipboard:pin":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var pid))
                    _app.ClipboardService.TogglePin(pid.GetString() ?? "");
                break;
            case "clipboard:delete":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var did))
                    _app.ClipboardService.Delete(did.GetString() ?? "");
                break;
            case "clipboard:clear":
                _app.ClipboardService.Clear(keepPinned: true);
                break;
            case "clipboard:togglePause":
                var cfgCopy = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(_app.ConfigService.Current))!;
                cfgCopy.ClipboardPaused = !cfgCopy.ClipboardPaused;
                _app.ConfigService.Update(cfgCopy);
                break;

            case "notes:add":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("text", out var nTxt))
                    _app.NotesService.Add(nTxt.GetString() ?? "");
                break;
            case "notes:toggle":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var ntId))
                    _app.NotesService.Toggle(ntId.GetString() ?? "");
                break;
            case "notes:delete":
                if (env.Payload.HasValue && env.Payload.Value.TryGetProperty("id", out var ndId))
                    _app.NotesService.Delete(ndId.GetString() ?? "");
                break;
            case "notes:clearCompleted":
                _app.NotesService.ClearCompleted();
                break;

            case "hud:notify":
                if (env.Payload.HasValue)
                {
                    var h = env.Payload.Value.Deserialize<HudEventDto>(JsonOptions);
                    if (h != null) _app.SystemHudService.Emit(h);
                }
                break;

            case "app:openSettings":
                Dispatcher.BeginInvoke(() => _app.OpenSettingsWindow());
                break;
        }
    }

    private void PushFullSnapshot()
    {
        var snap = new FullStateSnapshot
        {
            Config = _app.ConfigService.Current,
            Monitors = _app.WindowMonitorService.GetMonitors(),
            Media = _app.MediaService.Current,
            Hardware = _app.HardwareService.Current,
            Shelf = _app.ShelfService.GetItems(),
            Clipboard = _app.ClipboardService.GetItems(),
            Notes = _app.NotesService.GetAll(),
            WindowContext = _lastContext
        };
        PostEvent("state:snapshot", snap);
    }

    public void PostEvent(string type, object payload)
    {
        if (!_webViewReady) return;
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (!_webViewReady || WebView.CoreWebView2 == null) return;
                var json = JsonSerializer.Serialize(new { type, payload }, JsonOptions);
                WebView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        });
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        PositionOnTargetMonitor(force: true);
        UpdateWindowRegion(force: true);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            PositionOnTargetMonitor(force: true);
            UpdateWindowRegion(force: true);
        });
    }

    private void OnUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
        Dispatcher.BeginInvoke(() =>
        {
            bool nextLight = Win32Interop.IsSystemLightTheme();
            if (nextLight == _isLightSystemTheme) return;
            _isLightSystemTheme = nextLight;
            _lastContext = new WindowContextDto
            {
                IsFullscreen = _lastContext.IsFullscreen,
                IsMaximized = _lastContext.IsMaximized,
                IsLightSystemTheme = nextLight,
                DragNearTop = _lastContext.DragNearTop
            };
            PostEvent("window:context", _lastContext);
        });
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _webViewReady = false;
        _uiSpectrumVisible = false;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        UnsubscribeServiceEvents();
        _hitTestTimer.Stop();
        _contextTimer.Stop();
        _hwndSource?.RemoveHook(WndProc);

        try
        {
            var core = WebView.CoreWebView2;
            if (core != null)
            {
                core.NewWindowRequested -= OnNewWindowRequested;
                core.NavigationStarting -= OnNavigationStarting;
                core.WebMessageReceived -= OnWebMessageReceived;
                core.NavigationCompleted -= OnNavigationCompleted;
            }
        }
        catch { }

        try { WebView.Dispose(); } catch { }
    }
}
