using System.Text.Json.Serialization;

namespace AuraIsland.Host.Models;

public sealed class AppConfig
{
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "pearl"; // pearl | aurora | glass | oled | adaptive

    [JsonPropertyName("opacity")]
    public double Opacity { get; set; } = 0.94;

    [JsonPropertyName("cornerRadius")]
    public int CornerRadius { get; set; } = 24;

    [JsonPropertyName("scale")]
    public double Scale { get; set; } = 1.0;

    [JsonPropertyName("topOffset")]
    public int TopOffset { get; set; } = 8;

    [JsonPropertyName("offsetX")]
    public int OffsetX { get; set; } = 0;

    [JsonPropertyName("offsetY")]
    public int OffsetY { get; set; } = 0;

    [JsonPropertyName("lockPosition")]
    public bool LockPosition { get; set; } = false;

    [JsonPropertyName("idleMetric")]
    public string IdleMetric { get; set; } = "net"; // none | net | cpu | ram

    [JsonPropertyName("triggerMode")]
    public string TriggerMode { get; set; } = "hover"; // hover | click

    [JsonPropertyName("hoverDelayMs")]
    public int HoverDelayMs { get; set; } = 200;

    [JsonPropertyName("scrollVolume")]
    public bool ScrollVolume { get; set; } = true;

    [JsonPropertyName("hideOnFullscreen")]
    public bool HideOnFullscreen { get; set; } = true;

    [JsonPropertyName("avoidMaximized")]
    public bool AvoidMaximized { get; set; } = true;

    [JsonPropertyName("monitorMode")]
    public string MonitorMode { get; set; } = "primary"; // primary | follow | specific

    [JsonPropertyName("monitorDeviceName")]
    public string MonitorDeviceName { get; set; } = string.Empty;

    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = "Alt+Space";

    [JsonPropertyName("autostart")]
    public bool Autostart { get; set; } = false;

    [JsonPropertyName("enableMedia")]
    public bool EnableMedia { get; set; } = true;

    [JsonPropertyName("enableSpectrum")]
    public bool EnableSpectrum { get; set; } = true;

    [JsonPropertyName("enableSystemHud")]
    public bool EnableSystemHud { get; set; } = true;

    [JsonPropertyName("enableHardware")]
    public bool EnableHardware { get; set; } = true;

    [JsonPropertyName("enableAdminSensors")]
    public bool EnableAdminSensors { get; set; } = false;

    [JsonPropertyName("enableShelf")]
    public bool EnableShelf { get; set; } = true;

    [JsonPropertyName("clearTempShelfOnExit")]
    public bool ClearTempShelfOnExit { get; set; } = true;

    [JsonPropertyName("enableClipboard")]
    public bool EnableClipboard { get; set; } = true;

    [JsonPropertyName("enablePomodoro")]
    public bool EnablePomodoro { get; set; } = true;

    [JsonPropertyName("enableNotes")]
    public bool EnableNotes { get; set; } = true;

    [JsonPropertyName("clearClipboardOnExit")]
    public bool ClearClipboardOnExit { get; set; } = false;

    [JsonPropertyName("clipboardPaused")]
    public bool ClipboardPaused { get; set; } = false;

    [JsonPropertyName("language")]
    public string Language { get; set; } = "zh-CN";
}
