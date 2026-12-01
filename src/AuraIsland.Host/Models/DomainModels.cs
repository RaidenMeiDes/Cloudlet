using System.Text.Json.Serialization;

namespace AuraIsland.Host.Models;

public sealed class MonitorInfoDto
{
    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("isPrimary")]
    public bool IsPrimary { get; set; }

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }
}

public sealed class MediaSessionInfoDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("appName")]
    public string AppName { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("isPlaying")]
    public bool IsPlaying { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

public sealed class MediaStateDto
{
    [JsonPropertyName("hasMedia")]
    public bool HasMedia { get; set; }

    [JsonPropertyName("isPlaying")]
    public bool IsPlaying { get; set; }

    [JsonPropertyName("activeSessionId")]
    public string ActiveSessionId { get; set; } = string.Empty;

    [JsonPropertyName("sessions")]
    public List<MediaSessionInfoDto> Sessions { get; set; } = new();

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("artist")]
    public string Artist { get; set; } = string.Empty;

    [JsonPropertyName("album")]
    public string Album { get; set; } = string.Empty;

    [JsonPropertyName("sourceApp")]
    public string SourceApp { get; set; } = string.Empty;

    [JsonPropertyName("thumbnailBase64")]
    public string? ThumbnailBase64 { get; set; }

    [JsonPropertyName("accentColor")]
    public string AccentColor { get; set; } = "#60a5fa";

    [JsonPropertyName("positionSec")]
    public double PositionSec { get; set; }

    [JsonPropertyName("durationSec")]
    public double DurationSec { get; set; }

    [JsonPropertyName("canSkipNext")]
    public bool CanSkipNext { get; set; } = true;

    [JsonPropertyName("canSkipPrev")]
    public bool CanSkipPrev { get; set; } = true;
}

public sealed class HudEventDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "info"; // volume | brightness | bluetooth | caps | ime | power | timer | info

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("subtitle")]
    public string? Subtitle { get; set; }

    [JsonPropertyName("value")]
    public double? Value { get; set; } // 0..100 for sliders/battery

    [JsonPropertyName("muted")]
    public bool Muted { get; set; }

    [JsonPropertyName("accent")]
    public string? Accent { get; set; }

    [JsonPropertyName("durationMs")]
    public int DurationMs { get; set; } = 2000;
}

public sealed class HardwareStatsDto
{
    [JsonPropertyName("cpuUsage")]
    public double CpuUsage { get; set; }

    [JsonPropertyName("cpuTemp")]
    public double? CpuTemp { get; set; }

    [JsonPropertyName("ramUsedGb")]
    public double RamUsedGb { get; set; }

    [JsonPropertyName("ramTotalGb")]
    public double RamTotalGb { get; set; }

    [JsonPropertyName("ramUsage")]
    public double RamUsage { get; set; }

    [JsonPropertyName("gpuName")]
    public string GpuName { get; set; } = string.Empty;

    [JsonPropertyName("gpuUsage")]
    public double? GpuUsage { get; set; }

    [JsonPropertyName("gpuTemp")]
    public double? GpuTemp { get; set; }

    [JsonPropertyName("netDownBps")]
    public double NetDownBps { get; set; }

    [JsonPropertyName("netUpBps")]
    public double NetUpBps { get; set; }

    [JsonPropertyName("isAdminSensorActive")]
    public bool IsAdminSensorActive { get; set; }

    [JsonPropertyName("isElevated")]
    public bool IsElevated { get; set; }
}

public sealed class ShelfItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "file"; // file | folder | image | text

    [JsonPropertyName("isCachedTemp")]
    public bool IsCachedTemp { get; set; }

    [JsonPropertyName("exists")]
    public bool Exists { get; set; } = true;

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    [JsonPropertyName("thumbnailBase64")]
    public string? ThumbnailBase64 { get; set; }

    [JsonPropertyName("textPreview")]
    public string? TextPreview { get; set; }

    [JsonPropertyName("addedAt")]
    public long AddedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public sealed class ClipboardItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "text"; // text | image

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("imageBase64")]
    public string? ImageBase64 { get; set; }

    [JsonPropertyName("pinned")]
    public bool Pinned { get; set; }

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public sealed class NoteItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("done")]
    public bool Done { get; set; }

    [JsonPropertyName("createdAt")]
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public sealed class WindowContextDto
{
    [JsonPropertyName("isFullscreen")]
    public bool IsFullscreen { get; set; }

    [JsonPropertyName("isMaximized")]
    public bool IsMaximized { get; set; }

    [JsonPropertyName("isLightSystemTheme")]
    public bool IsLightSystemTheme { get; set; }

    [JsonPropertyName("dragNearTop")]
    public bool DragNearTop { get; set; }
}
