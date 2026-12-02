using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using AuraIsland.Host.Models;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace AuraIsland.Host.Services;

public sealed class MediaService : IDisposable
{
    private const int MaxCoverSizePx = 160;

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private readonly System.Threading.Timer _timelineTimer;
    private readonly SemaphoreSlim _refreshSemaphore = new(1, 1);
    private readonly object _lock = new();
    private volatile bool _disposed;
    private volatile bool _enabled = true;
    private string? _preferredSessionId;
    private string _lastTrackKey = string.Empty;
    private string? _cachedThumbBase64;
    private string _cachedAccent = "#60a5fa";

    public MediaStateDto Current { get; private set; } = new();
    public event Action<MediaStateDto>? MediaChanged;
    public event Action<MediaTimelineDto>? TimelineUpdated;
    public event Action<bool>? PlaybackActiveChanged;

    public MediaService()
    {
        _timelineTimer = new System.Threading.Timer(_ => _ = RefreshTimelineOnlyAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
        {
            _lastTrackKey = string.Empty;
            _cachedThumbBase64 = null;
            Current = new MediaStateDto();
            MediaChanged?.Invoke(Current);
            PlaybackActiveChanged?.Invoke(false);
        }
        else
        {
            _ = RefreshFullAsync();
        }
    }

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;
            AttachSession(_manager.GetCurrentSession());
            await RefreshFullAsync();
            _timelineTimer.Change(1000, 1000);
        }
        catch { }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        AttachSession(ResolveBestSession(sender));
        _ = RefreshFullAsync();
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        AttachSession(ResolveBestSession(sender));
        _ = RefreshFullAsync();
    }

    public async Task SelectSessionAsync(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || _manager == null) return;
        _preferredSessionId = sessionId;
        AttachSession(ResolveBestSession(_manager));
        await RefreshFullAsync();
    }

    private GlobalSystemMediaTransportControlsSession? ResolveBestSession(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        var sessions = manager.GetSessions();
        if (!string.IsNullOrEmpty(_preferredSessionId))
        {
            var preferred = sessions.FirstOrDefault(s =>
                string.Equals(s.SourceAppUserModelId, _preferredSessionId, StringComparison.OrdinalIgnoreCase));
            if (preferred != null) return preferred;
            _preferredSessionId = null;
        }

        var current = manager.GetCurrentSession();
        if (current != null) return current;

        return sessions.FirstOrDefault(s =>
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            ?? sessions.FirstOrDefault();
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        lock (_lock)
        {
            if (_currentSession != null)
            {
                try
                {
                    _currentSession.MediaPropertiesChanged -= OnSessionChanged;
                    _currentSession.PlaybackInfoChanged -= OnSessionChanged;
                    _currentSession.TimelinePropertiesChanged -= OnSessionChanged;
                }
                catch { }
            }

            _currentSession = session;

            if (_currentSession != null)
            {
                try
                {
                    _currentSession.MediaPropertiesChanged += OnSessionChanged;
                    _currentSession.PlaybackInfoChanged += OnSessionChanged;
                    _currentSession.TimelinePropertiesChanged += OnSessionChanged;
                }
                catch { }
            }
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshFullAsync();
    }

    public async Task RefreshFullAsync()
    {
        if (_disposed || !_enabled) return;

        bool acquired = false;
        try
        {
            await _refreshSemaphore.WaitAsync();
            acquired = true;
            if (_disposed || !_enabled) return;

            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock)
            {
                session = _currentSession ?? _manager?.GetCurrentSession();
            }

            if (session == null)
            {
                if (Current.HasMedia || Current.IsPlaying)
                {
                    _lastTrackKey = string.Empty;
                    _cachedThumbBase64 = null;
                    Current = new MediaStateDto();
                    MediaChanged?.Invoke(Current);
                }
                PlaybackActiveChanged?.Invoke(false);
                return;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            string title = props?.Title?.Trim() ?? string.Empty;
            string artist = props?.Artist?.Trim() ?? string.Empty;
            string album = props?.AlbumTitle?.Trim() ?? string.Empty;
            string sourceApp = PrettifyAppName(session.SourceAppUserModelId);

            bool hasMedia = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(artist);
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            string trackKey = $"{title}|{artist}|{album}|{sourceApp}";
            if (trackKey != _lastTrackKey)
            {
                _lastTrackKey = trackKey;
                _cachedThumbBase64 = null;
                _cachedAccent = "#60a5fa";

                if (props?.Thumbnail != null)
                {
                    var (b64, accent) = await ExtractThumbnailAndAccentAsync(props.Thumbnail);
                    _cachedThumbBase64 = b64;
                    if (!string.IsNullOrEmpty(accent)) _cachedAccent = accent;
                }
            }

            double duration = Math.Max(0, timeline?.EndTime.TotalSeconds ?? 0);
            double position = Math.Clamp(timeline?.Position.TotalSeconds ?? 0, 0, duration > 0 ? duration : double.MaxValue);

            var dto = new MediaStateDto
            {
                HasMedia = hasMedia,
                IsPlaying = isPlaying,
                ActiveSessionId = session.SourceAppUserModelId ?? string.Empty,
                Sessions = await BuildSessionListAsync(session.SourceAppUserModelId ?? string.Empty),
                Title = title,
                Artist = string.IsNullOrEmpty(artist) ? sourceApp : artist,
                Album = album,
                SourceApp = sourceApp,
                ThumbnailBase64 = _cachedThumbBase64,
                AccentColor = _cachedAccent,
                PositionSec = position,
                DurationSec = duration,
                CanSkipNext = playback?.Controls?.IsNextEnabled ?? true,
                CanSkipPrev = playback?.Controls?.IsPreviousEnabled ?? true
            };

            bool playStateChanged = dto.IsPlaying != Current.IsPlaying;
            Current = dto;
            MediaChanged?.Invoke(dto);
            if (playStateChanged || dto.IsPlaying)
            {
                PlaybackActiveChanged?.Invoke(dto.IsPlaying);
            }
        }
        catch { }
        finally
        {
            if (acquired)
            {
                try { _refreshSemaphore.Release(); } catch { }
            }
        }
    }

    private Task RefreshTimelineOnlyAsync()
    {
        if (_disposed || !_enabled) return Task.CompletedTask;

        var snapshot = Current;
        if (!snapshot.HasMedia || !snapshot.IsPlaying)
            return Task.CompletedTask;

        if (!_refreshSemaphore.Wait(0))
            return Task.CompletedTask;

        try
        {
            if (_disposed || !_enabled) return Task.CompletedTask;
            snapshot = Current;
            if (!snapshot.HasMedia || !snapshot.IsPlaying)
                return Task.CompletedTask;

            GlobalSystemMediaTransportControlsSession? session;
            lock (_lock) { session = _currentSession; }
            if (session == null)
            {
                Current = CloneWithTimeline(snapshot, snapshot.PositionSec, snapshot.DurationSec, false);
                TimelineUpdated?.Invoke(new MediaTimelineDto
                {
                    PositionSec = snapshot.PositionSec,
                    DurationSec = snapshot.DurationSec,
                    IsPlaying = false
                });
                PlaybackActiveChanged?.Invoke(false);
                return Task.CompletedTask;
            }

            var playback = session.GetPlaybackInfo();
            bool stillPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (!stillPlaying)
            {
                Current = CloneWithTimeline(snapshot, snapshot.PositionSec, snapshot.DurationSec, false);
                TimelineUpdated?.Invoke(new MediaTimelineDto
                {
                    PositionSec = snapshot.PositionSec,
                    DurationSec = snapshot.DurationSec,
                    IsPlaying = false
                });
                PlaybackActiveChanged?.Invoke(false);
                return Task.CompletedTask;
            }

            var timeline = session.GetTimelineProperties();
            if (timeline != null)
            {
                double duration = Math.Max(0, timeline.EndTime.TotalSeconds);
                double pos = timeline.Position.TotalSeconds;
                if (timeline.LastUpdatedTime != default)
                {
                    var elapsed = (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds;
                    if (elapsed is > 0 and < 3600) pos += elapsed;
                }
                double clampedPos = duration > 0 ? Math.Clamp(pos, 0, duration) : Math.Max(0, pos);
                Current = CloneWithTimeline(snapshot, clampedPos, duration, true);
                TimelineUpdated?.Invoke(new MediaTimelineDto
                {
                    PositionSec = clampedPos,
                    DurationSec = duration,
                    IsPlaying = true
                });
            }
        }
        catch { }
        finally
        {
            try { _refreshSemaphore.Release(); } catch { }
        }

        return Task.CompletedTask;
    }

    private static MediaStateDto CloneWithTimeline(MediaStateDto src, double positionSec, double durationSec, bool isPlaying) => new()
    {
        HasMedia = src.HasMedia,
        IsPlaying = isPlaying,
        ActiveSessionId = src.ActiveSessionId,
        Sessions = src.Sessions,
        Title = src.Title,
        Artist = src.Artist,
        Album = src.Album,
        SourceApp = src.SourceApp,
        ThumbnailBase64 = src.ThumbnailBase64,
        AccentColor = src.AccentColor,
        PositionSec = positionSec,
        DurationSec = durationSec,
        CanSkipNext = src.CanSkipNext,
        CanSkipPrev = src.CanSkipPrev
    };

    public async Task TogglePlayPauseAsync()
    {
        var s = GetSession();
        if (s != null)
        {
            try { await s.TryTogglePlayPauseAsync(); } catch { }
            await Task.Delay(120);
            await RefreshFullAsync();
        }
    }

    public async Task NextAsync()
    {
        var s = GetSession();
        if (s != null)
        {
            try { await s.TrySkipNextAsync(); } catch { }
            await Task.Delay(150);
            await RefreshFullAsync();
        }
    }

    public async Task PreviousAsync()
    {
        var s = GetSession();
        if (s != null)
        {
            try { await s.TrySkipPreviousAsync(); } catch { }
            await Task.Delay(150);
            await RefreshFullAsync();
        }
    }

    public async Task SeekAsync(double seconds)
    {
        var s = GetSession();
        if (s != null)
        {
            try { await s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(Math.Max(0, seconds)).Ticks); } catch { }
            await Task.Delay(100);
            await RefreshFullAsync();
        }
    }

    private GlobalSystemMediaTransportControlsSession? GetSession()
    {
        lock (_lock) { return _currentSession ?? (_manager != null ? ResolveBestSession(_manager) : null); }
    }

    private async Task<List<MediaSessionInfoDto>> BuildSessionListAsync(string activeId)
    {
        var list = new List<MediaSessionInfoDto>();
        if (_manager == null) return list;
        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in _manager.GetSessions())
            {
                var id = s.SourceAppUserModelId ?? string.Empty;
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                string title = string.Empty;
                try
                {
                    var p = await s.TryGetMediaPropertiesAsync();
                    title = p?.Title?.Trim() ?? string.Empty;
                }
                catch { }

                bool playing = s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                list.Add(new MediaSessionInfoDto
                {
                    Id = id,
                    AppName = PrettifyAppName(id),
                    Title = title,
                    IsPlaying = playing,
                    IsActive = string.Equals(id, activeId, StringComparison.OrdinalIgnoreCase)
                });
            }
        }
        catch { }
        return list;
    }

    private static async Task<(string? base64, string accent)> ExtractThumbnailAndAccentAsync(IRandomAccessStreamReference thumbRef)
    {
        try
        {
            using var stream = await thumbRef.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > 5_000_000) return (null, "#60a5fa");

            byte[] bytes = new byte[stream.Size];
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);

            return ResizeThumbnailAndComputeAccent(bytes);
        }
        catch
        {
            return (null, "#60a5fa");
        }
    }

    private static (string? base64, string accent) ResizeThumbnailAndComputeAccent(byte[] imageBytes)
    {
        try
        {
            using var ms = new MemoryStream(imageBytes);
            using var bmp = new Bitmap(ms);
            string accent = ComputeVibrantAccent(bmp);

            int targetW = bmp.Width;
            int targetH = bmp.Height;
            if (targetW > MaxCoverSizePx || targetH > MaxCoverSizePx)
            {
                double ratio = Math.Min((double)MaxCoverSizePx / targetW, (double)MaxCoverSizePx / targetH);
                targetW = Math.Max(1, (int)Math.Round(targetW * ratio));
                targetH = Math.Max(1, (int)Math.Round(targetH * ratio));
            }

            using var resized = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(resized))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Black);
                g.DrawImage(bmp, 0, 0, targetW, targetH);
            }

            using var outMs = new MemoryStream();
            var jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (jpegCodec != null)
            {
                using var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(Encoder.Quality, 82L);
                resized.Save(outMs, jpegCodec, ep);
            }
            else
            {
                resized.Save(outMs, ImageFormat.Jpeg);
            }

            string base64 = "data:image/jpeg;base64," + Convert.ToBase64String(outMs.ToArray());
            return (base64, accent);
        }
        catch
        {
            return (null, "#60a5fa");
        }
    }

    private static string ComputeVibrantAccent(Bitmap bmp)
    {
        try
        {
            using var small = new Bitmap(bmp, new Size(24, 24));

            double bestScore = -1;
            Color best = Color.FromArgb(96, 165, 250);

            for (int y = 0; y < small.Height; y++)
            {
                for (int x = 0; x < small.Width; x++)
                {
                    var c = small.GetPixel(x, y);
                    float sat = c.GetSaturation();
                    float bri = c.GetBrightness();
                    if (bri < 0.18f || bri > 0.88f) continue;

                    double score = sat * 2.2 + (1.0 - Math.Abs(bri - 0.55));
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = c;
                    }
                }
            }

            // Ensure accent pops nicely on dark OLED backgrounds
            int r = Math.Clamp((int)(best.R * 1.15 + 15), 70, 255);
            int g = Math.Clamp((int)(best.G * 1.15 + 15), 70, 255);
            int b = Math.Clamp((int)(best.B * 1.15 + 15), 70, 255);
            return $"#{r:X2}{g:X2}{b:X2}";
        }
        catch
        {
            return "#60a5fa";
        }
    }

    private static string PrettifyAppName(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "媒体播放";
        var lower = appId.ToLowerInvariant();
        if (lower.Contains("cloudmusic")) return "网易云音乐";
        if (lower.Contains("qqmusic")) return "QQ音乐";
        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("kugou")) return "酷狗音乐";
        if (lower.Contains("msedge")) return "Edge";
        if (lower.Contains("chrome")) return "Chrome";
        if (lower.Contains("firefox")) return "Firefox";
        if (lower.Contains("potplayer")) return "PotPlayer";
        if (lower.Contains("foobar")) return "foobar2000";
        if (lower.Contains("applemusic") || lower.Contains("itunes")) return "Apple Music";
        if (lower.Contains("bilibili")) return "哔哩哔哩";

        var clean = appId.Split('!').FirstOrDefault() ?? appId;
        clean = Path.GetFileNameWithoutExtension(clean);
        return string.IsNullOrWhiteSpace(clean) ? "媒体播放" : clean;
    }

    public void Dispose()
    {
        _disposed = true;
        _timelineTimer.Dispose();
        AttachSession(null);
        if (_manager != null)
        {
            try
            {
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
                _manager.SessionsChanged -= OnSessionsChanged;
            }
            catch { }
        }
        try { _refreshSemaphore.Dispose(); } catch { }
    }
}
