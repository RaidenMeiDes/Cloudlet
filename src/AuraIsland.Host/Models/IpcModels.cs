using System.Text.Json;
using System.Text.Json.Serialization;

namespace AuraIsland.Host.Models;

public sealed class IpcEnvelope
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; set; }
}

public sealed class UiBoundsPayload
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("width")]
    public double Width { get; set; }

    [JsonPropertyName("height")]
    public double Height { get; set; }

    [JsonPropertyName("radius")]
    public double Radius { get; set; } = 24;

    [JsonPropertyName("interactiveFocus")]
    public bool InteractiveFocus { get; set; }
}

public sealed class MediaTimelineDto
{
    [JsonPropertyName("positionSec")]
    public double PositionSec { get; set; }

    [JsonPropertyName("durationSec")]
    public double DurationSec { get; set; }

    [JsonPropertyName("isPlaying")]
    public bool IsPlaying { get; set; }
}

public sealed class FullStateSnapshot
{
    [JsonPropertyName("config")]
    public AppConfig Config { get; set; } = new();

    [JsonPropertyName("monitors")]
    public List<MonitorInfoDto> Monitors { get; set; } = new();

    [JsonPropertyName("media")]
    public MediaStateDto Media { get; set; } = new();

    [JsonPropertyName("hardware")]
    public HardwareStatsDto Hardware { get; set; } = new();

    [JsonPropertyName("shelf")]
    public List<ShelfItemDto> Shelf { get; set; } = new();

    [JsonPropertyName("clipboard")]
    public List<ClipboardItemDto> Clipboard { get; set; } = new();

    [JsonPropertyName("notes")]
    public List<NoteItemDto> Notes { get; set; } = new();

    [JsonPropertyName("windowContext")]
    public WindowContextDto WindowContext { get; set; } = new();
}
