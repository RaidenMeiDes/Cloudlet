using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using AuraIsland.Host.Models;
using AuraIsland.Host.Services;
using Microsoft.Web.WebView2.Core;

namespace AuraIsland.Host;

public partial class SettingsWindow : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly App _app;
    private bool _ready;

    public SettingsWindow(App app)
    {
        _app = app;
        InitializeComponent();
        WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 244, 247, 252);
        Loaded += OnLoaded;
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

            var wwwroot = _app.GetWwwRootPath();
            if (Directory.Exists(wwwroot))
            {
                core.SetVirtualHostNameToFolderMapping(
                    "app.cloudlet.local",
                    wwwroot,
                    CoreWebView2HostResourceAccessKind.Allow);
            }

            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationCompleted += (_, _) =>
            {
                _ready = true;
                PushInitialData();
            };

            core.Navigate(_app.ResolveUiUrl("#/settings"));
        }
        catch { }
    }

    public void PushConfig(AppConfig cfg)
    {
        PostEvent("config:update", cfg);
    }

    private void PushInitialData()
    {
        PostEvent("settings:init", new
        {
            config = _app.ConfigService.Current,
            monitors = _app.WindowMonitorService.GetMonitors(),
            isElevated = ConfigService.IsElevated(),
            hardware = _app.HardwareService.Current
        });
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var env = JsonSerializer.Deserialize<IpcEnvelope>(e.WebMessageAsJson, JsonOptions);
            if (env == null) return;

            switch (env.Type)
            {
                case "settings:ready":
                    PushInitialData();
                    break;

                case "config:save":
                    if (env.Payload.HasValue)
                    {
                        var cfg = env.Payload.Value.Deserialize<AppConfig>(JsonOptions);
                        if (cfg != null) _app.ConfigService.Update(cfg);
                    }
                    break;

                case "config:reset":
                    _app.ConfigService.Update(new AppConfig());
                    break;

                case "monitors:refresh":
                    PostEvent("monitors:update", _app.WindowMonitorService.GetMonitors());
                    break;

                case "hud:test":
                    _app.SystemHudService.Emit(new HudEventDto
                    {
                        Kind = "bluetooth",
                        Title = "CloudPods Pro 已连接",
                        Subtitle = "示例 HUD 弹窗 · 电量 92%",
                        Value = 92,
                        Accent = "#38bdf8",
                        DurationMs = 2600
                    });
                    break;

                case "app:restartAdmin":
                    Dispatcher.BeginInvoke(() => _app.RestartAsAdminForSensors());
                    break;

                case "app:exit":
                    Dispatcher.BeginInvoke(() => _app.ExitApplication());
                    break;
            }
        }
        catch { }
    }

    private void PostEvent(string type, object payload)
    {
        if (!_ready) return;
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (WebView.CoreWebView2 == null) return;
                WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type, payload }, JsonOptions));
            }
            catch { }
        });
    }
}
