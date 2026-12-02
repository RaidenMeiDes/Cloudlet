using System.IO;
using System.IO.Pipes;
using System.Windows;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;
using AuraIsland.Host.Services;
using Microsoft.Web.WebView2.Core;

namespace AuraIsland.Host;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\Cloudlet_SingleInstance_Mutex";
    private const string WakePipeName = "Cloudlet_WakePipe_v1";
    private const string AppOrigin = "https://app.cloudlet.local/";
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private static readonly object LogLock = new();

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private bool _exiting;
    private CancellationTokenSource? _pipeCts;

    public ConfigService ConfigService { get; private set; } = null!;
    public WindowMonitorService WindowMonitorService { get; private set; } = null!;
    public MediaService MediaService { get; private set; } = null!;
    public AudioSpectrumService AudioSpectrumService { get; private set; } = null!;
    public SystemHudService SystemHudService { get; private set; } = null!;
    public HardwareService HardwareService { get; private set; } = null!;
    public ShelfService ShelfService { get; private set; } = null!;
    public ClipboardService ClipboardService { get; private set; } = null!;
    public NotesService NotesService { get; private set; } = null!;
    public TrayAndHotkeyService TrayService { get; private set; } = null!;

    public CoreWebView2Environment? SharedWebViewEnv { get; private set; }
    private IslandWindow? _islandWindow;
    private SettingsWindow? _settingsWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogException("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogException("AppDomainUnhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogException("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        bool waitForRestart = e.Args.Any(a => string.Equals(a, "--restart-wait", StringComparison.OrdinalIgnoreCase));
        if (!TryAcquireSingleInstanceMutex(waitForRestart))
        {
            SignalRunningInstance();
            Shutdown();
            return;
        }

        StartWakePipeServer();

        ConfigService = new ConfigService();
        WindowMonitorService = new WindowMonitorService();
        MediaService = new MediaService();
        AudioSpectrumService = new AudioSpectrumService();
        SystemHudService = new SystemHudService();
        HardwareService = new HardwareService();
        ShelfService = new ShelfService(ConfigService);
        ClipboardService = new ClipboardService(ConfigService);
        NotesService = new NotesService(ConfigService);
        TrayService = new TrayAndHotkeyService();

        ApplyConfigToServices(ConfigService.Current);
        ConfigService.ConfigChanged += cfg =>
        {
            ApplyConfigToServices(cfg);
            _islandWindow?.OnConfigChanged(cfg);
            _settingsWindow?.PushConfig(cfg);
        };

        var webViewUserData = Path.Combine(ConfigService.LocalCacheDir, "WebView2");
        Directory.CreateDirectory(webViewUserData);
        try
        {
            var wvOptions = new CoreWebView2EnvironmentOptions(
                "--disable-background-networking --disable-component-update --disable-domain-reliability --disable-features=Translate,msEdgeAccountConsistency");
            SharedWebViewEnv = await CoreWebView2Environment.CreateAsync(userDataFolder: webViewUserData, options: wvOptions);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            var res = System.Windows.MessageBox.Show(
                "未检测到 Microsoft Edge WebView2 运行时，Cloudlet（云檐）需要它来渲染界面。\n\n是否立即打开微软官方下载页面进行安装？",
                "Cloudlet · 缺少运行组件",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "https://developer.microsoft.com/microsoft-edge/webview2/",
                        UseShellExecute = true
                    });
                }
                catch { }
            }
            ExitApplication();
            return;
        }

        _islandWindow = new IslandWindow(this);
        _islandWindow.Show();

        MediaService.PlaybackActiveChanged += playing => AudioSpectrumService.NotifyAudioExpected(playing);

        TrayService.ToggleIslandRequested += () => Dispatcher.Invoke(() => _islandWindow?.ToggleExpandFromHost());
        TrayService.OpenSettingsRequested += () => Dispatcher.Invoke(OpenSettingsWindow);
        TrayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        await MediaService.StartAsync();
        AudioSpectrumService.Start();
        SystemHudService.Start();
        HardwareService.Start();
    }

    private bool TryAcquireSingleInstanceMutex(bool waitForRestart)
    {
        int maxAttempts = waitForRestart ? 30 : 1;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                var mutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
                if (createdNew)
                {
                    _singleInstanceMutex = mutex;
                    _ownsMutex = true;
                    return true;
                }

                if (waitForRestart)
                {
                    bool acquired = false;
                    try
                    {
                        acquired = mutex.WaitOne(100);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }

                    if (acquired)
                    {
                        _singleInstanceMutex = mutex;
                        _ownsMutex = true;
                        return true;
                    }
                }

                mutex.Dispose();
                if (!waitForRestart) return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch
            {
                if (!waitForRestart) return false;
                Thread.Sleep(100);
            }
        }

        return false;
    }

    private void ReleaseSingleInstanceMutex()
    {
        var mutex = _singleInstanceMutex;
        _singleInstanceMutex = null;
        bool owned = _ownsMutex;
        _ownsMutex = false;

        if (mutex == null) return;
        try
        {
            if (owned) mutex.ReleaseMutex();
        }
        catch { }
        try
        {
            mutex.Dispose();
        }
        catch { }
    }

    private static void SignalRunningInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", WakePipeName, PipeDirection.Out);
            client.Connect(400);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("WAKE");
        }
        catch { }
    }

    private void StartWakePipeServer()
    {
        _pipeCts = new CancellationTokenSource();
        var token = _pipeCts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(WakePipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server);
                    var cmd = await reader.ReadLineAsync(token);
                    if (cmd == "WAKE")
                    {
                        Dispatcher.Invoke(() =>
                        {
                            SystemHudService?.Emit(new HudEventDto
                            {
                                Kind = "info",
                                Title = "Cloudlet 已在运行",
                                Subtitle = $"按 {ConfigService.Current.Hotkey} 或悬停顶部展开",
                                Accent = "#38bdf8",
                                DurationMs = 2200
                            });
                            _islandWindow?.ToggleExpandFromHost();
                        });
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(300, token); }
            }
        }, token);
    }

    private void ApplyConfigToServices(AppConfig cfg)
    {
        MediaService.SetEnabled(cfg.EnableMedia);
        AudioSpectrumService.SetEnabled(cfg.EnableMedia && cfg.EnableSpectrum);
        SystemHudService.SetEnabled(cfg.EnableSystemHud);
        HardwareService.Configure(cfg.EnableHardware, cfg.EnableAdminSensors);
        ClipboardService.Configure(cfg.EnableClipboard, cfg.ClipboardPaused);
    }

    public void OpenSettingsWindow()
    {
        if (_settingsWindow != null && _settingsWindow.IsLoaded)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void RestartAsAdminForSensors()
    {
        // Release single-instance mutex BEFORE launching elevated process to avoid race
        ReleaseSingleInstanceMutex();
        if (ConfigService.RestartAsAdmin("--restart-wait"))
        {
            ExitApplication();
        }
        else
        {
            TryAcquireSingleInstanceMutex(waitForRestart: false);
        }
    }

    public static string? GetValidatedDevUrl()
    {
#if DEBUG
        var devUrl = Environment.GetEnvironmentVariable("CLOUDLET_DEV_URL");
        if (!string.IsNullOrWhiteSpace(devUrl) &&
            Uri.TryCreate(devUrl.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            uri.IsLoopback)
        {
            return uri.GetLeftPart(UriPartial.Authority);
        }
#endif
        return null;
    }

    public bool IsAllowedUiOrigin(string? uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString)) return false;
        if (uriString.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase))
            return true;

        var devOrigin = GetValidatedDevUrl();
        if (!string.IsNullOrEmpty(devOrigin) &&
            (string.Equals(uriString, devOrigin, StringComparison.OrdinalIgnoreCase) ||
             uriString.StartsWith(devOrigin + "/", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    public string ResolveUiUrl(string hashRoute = "")
    {
        var devOrigin = GetValidatedDevUrl();
        if (!string.IsNullOrEmpty(devOrigin))
        {
            return devOrigin + "/" + hashRoute;
        }
        return AppOrigin + "index.html" + hashRoute;
    }

    public string GetWwwRootPath()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidate = Path.Combine(baseDir, "wwwroot");
        if (Directory.Exists(candidate)) return candidate;

        // Dev fallback when running from bin/Debug/net8.0-...
        var projectWww = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "wwwroot"));
        if (Directory.Exists(projectWww)) return projectWww;

        return candidate;
    }

    public void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;

        try
        {
            if (ConfigService?.Current.ClearTempShelfOnExit == true)
                ShelfService?.CleanupTempItemsOnExit();
            if (ConfigService?.Current.ClearClipboardOnExit == true)
                ClipboardService?.Clear(keepPinned: false);
        }
        catch { }

        try { _pipeCts?.Cancel(); _pipeCts?.Dispose(); } catch { }

        // Unregister global hotkey & clipboard listener BEFORE destroying window handles
        try { TrayService?.Dispose(); } catch { }
        try { ClipboardService?.Dispose(); } catch { }

        try { _settingsWindow?.Close(); } catch { }
        try { _islandWindow?.Close(); } catch { }

        try { HardwareService?.Dispose(); } catch { }
        try { SystemHudService?.Dispose(); } catch { }
        try { AudioSpectrumService?.Dispose(); } catch { }
        try { MediaService?.Dispose(); } catch { }

        ReleaseSingleInstanceMutex();

        Shutdown();
    }

    private void LogException(string source, Exception ex)
    {
        try
        {
            lock (LogLock)
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cloudlet");
                Directory.CreateDirectory(dir);
                var logPath = Path.Combine(dir, "crash.log");
                if (File.Exists(logPath) && new FileInfo(logPath).Length >= MaxLogBytes)
                {
                    var bakPath = Path.Combine(dir, "crash.log.bak");
                    try { File.Move(logPath, bakPath, overwrite: true); } catch { }
                }
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}\r\n";
                File.AppendAllText(logPath, line);
            }
        }
        catch { }
    }
}
