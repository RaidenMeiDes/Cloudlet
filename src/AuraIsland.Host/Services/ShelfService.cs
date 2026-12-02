using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;

namespace AuraIsland.Host.Services;

public sealed class ShelfService
{
    private const int MaxShelfItems = 40;
    private const int MaxDataUrlDecodedBytes = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".ico"
    };

    private static readonly Dictionary<string, string> AllowedImageMimeToExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = ".png",
        ["image/jpeg"] = ".jpg",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif"
    };

    private readonly string _shelfMetaPath;
    private readonly string _cacheDir;
    private readonly object _lock = new();
    private readonly List<ShelfItemDto> _items = new();

    public event Action<List<ShelfItemDto>>? ShelfChanged;

    public ShelfService(ConfigService configService)
        : this(configService.AppDataDir, Path.Combine(configService.LocalCacheDir, "ShelfCache"))
    {
    }

    internal ShelfService(string appDataDir, string cacheDir)
    {
        _shelfMetaPath = Path.Combine(appDataDir, "shelf.json");
        _cacheDir = cacheDir;
        Directory.CreateDirectory(appDataDir);
        Directory.CreateDirectory(_cacheDir);
        Load();
    }

    public List<ShelfItemDto> GetItems()
    {
        lock (_lock)
        {
            foreach (var item in _items)
            {
                item.Exists = File.Exists(item.Path) || Directory.Exists(item.Path);
            }
            return _items.ToList();
        }
    }

    public void AddFilePaths(IEnumerable<string> paths)
    {
        // Resolve filesystem metadata and Shell thumbnails OUTSIDE _lock
        var prepared = new List<(string fullPath, bool isDir, long size, string kind, string name, string? thumb)>();
        var seenInBatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string fullPath;
            try { fullPath = Path.GetFullPath(raw); }
            catch { continue; }
            if (!seenInBatch.Add(fullPath)) continue;

            bool isDir = Directory.Exists(fullPath);
            bool isFile = File.Exists(fullPath);
            if (!isDir && !isFile) continue;

            bool alreadyTracked;
            lock (_lock)
            {
                alreadyTracked = _items.Any(x => string.Equals(x.Path, fullPath, StringComparison.OrdinalIgnoreCase));
            }

            if (alreadyTracked)
            {
                prepared.Add((fullPath, isDir, 0, string.Empty, string.Empty, null));
                continue;
            }

            long size = 0;
            string kind = isDir ? "folder" : "file";
            if (isFile)
            {
                var fi = new FileInfo(fullPath);
                size = fi.Length;
                if (ImageExts.Contains(fi.Extension)) kind = "image";
            }

            string name = isDir ? new DirectoryInfo(fullPath).Name : Path.GetFileName(fullPath);
            string? thumb = Win32Interop.GetShellThumbnailBase64(fullPath, 96);
            prepared.Add((fullPath, isDir, size, kind, name, thumb));
        }

        if (prepared.Count == 0) return;

        bool changed = false;
        List<ShelfItemDto> evicted;
        lock (_lock)
        {
            foreach (var entry in prepared)
            {
                var existing = _items.FirstOrDefault(x => string.Equals(x.Path, entry.fullPath, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    _items.Remove(existing);
                    existing.AddedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    existing.Exists = true;
                    _items.Insert(0, existing);
                    changed = true;
                    continue;
                }

                var item = new ShelfItemDto
                {
                    Name = entry.name,
                    Path = entry.fullPath,
                    Kind = entry.kind,
                    IsCachedTemp = false,
                    Exists = true,
                    SizeBytes = entry.size,
                    ThumbnailBase64 = entry.thumb
                };

                _items.Insert(0, item);
                changed = true;
            }

            evicted = TrimExcessItemsLocked();
        }

        DeleteEvictedTempFiles(evicted);
        if (changed)
        {
            SaveAndNotify();
        }
    }

    public void AddTextSnippet(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        string suffix = Guid.NewGuid().ToString("N")[..6];
        string fileName = $"snippet_{DateTime.Now:yyyyMMdd_HHmmss}_{suffix}.txt";
        string fullPath = Path.Combine(_cacheDir, fileName);
        File.WriteAllText(fullPath, text);

        var preview = text.Trim().Replace("\r\n", " ").Replace("\n", " ");
        if (preview.Length > 80) preview = preview[..80] + "...";

        var item = new ShelfItemDto
        {
            Name = fileName,
            Path = fullPath,
            Kind = "text",
            IsCachedTemp = true,
            Exists = true,
            SizeBytes = new FileInfo(fullPath).Length,
            TextPreview = preview
        };

        List<ShelfItemDto> evicted;
        lock (_lock)
        {
            _items.Insert(0, item);
            evicted = TrimExcessItemsLocked();
        }
        DeleteEvictedTempFiles(evicted);
        SaveAndNotify();
    }

    internal static bool TryParseImageDataUrl(string dataUrl, string? suggestedName, out byte[] bytes, out string safeFileName)
    {
        bytes = Array.Empty<byte>();
        safeFileName = string.Empty;

        if (string.IsNullOrWhiteSpace(dataUrl)) return false;
        int commaIdx = dataUrl.IndexOf(',');
        if (commaIdx <= 0) return false;

        string header = dataUrl[..commaIdx].Trim();
        if (!header.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            !header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string mime = header[5..^7].Trim();
        if (!AllowedImageMimeToExt.TryGetValue(mime, out string? safeExt))
        {
            return false;
        }

        string base64Part = dataUrl[(commaIdx + 1)..].Trim();
        // Fast pre-check before allocating decoded buffer (base64 expands by ~4/3)
        if (base64Part.Length == 0 || base64Part.Length > (MaxDataUrlDecodedBytes / 3 + 2) * 4)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(base64Part);
        }
        catch
        {
            return false;
        }

        if (bytes.Length == 0 || bytes.Length > MaxDataUrlDecodedBytes)
        {
            bytes = Array.Empty<byte>();
            return false;
        }

        string baseName = string.Empty;
        if (!string.IsNullOrWhiteSpace(suggestedName))
        {
            // Strip any directory segments and untrusted extensions (e.g. .exe, .bat)
            string leaf = Path.GetFileName(suggestedName.Replace('\\', '/'));
            baseName = Path.GetFileNameWithoutExtension(leaf);
            foreach (var bad in Path.GetInvalidFileNameChars())
            {
                baseName = baseName.Replace(bad, '_');
            }
            baseName = baseName.Trim().Trim('.');
            if (baseName.Length > 64) baseName = baseName[..64];
        }

        string suffix = Guid.NewGuid().ToString("N")[..6];
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}";
        }

        safeFileName = $"{baseName}_{suffix}{safeExt}";
        return true;
    }

    public void AddImageDataUrl(string dataUrl, string? suggestedName = null)
    {
        try
        {
            if (!TryParseImageDataUrl(dataUrl, suggestedName, out var bytes, out var fileName))
                return;

            string fullPath = Path.Combine(_cacheDir, fileName);
            File.WriteAllBytes(fullPath, bytes);

            string? thumb = Win32Interop.GetShellThumbnailBase64(fullPath, 96);
            if (string.IsNullOrEmpty(thumb) && dataUrl.Length <= 256_000)
            {
                thumb = dataUrl;
            }

            var item = new ShelfItemDto
            {
                Name = fileName,
                Path = fullPath,
                Kind = "image",
                IsCachedTemp = true,
                Exists = true,
                SizeBytes = bytes.Length,
                ThumbnailBase64 = thumb
            };

            List<ShelfItemDto> evicted;
            lock (_lock)
            {
                _items.Insert(0, item);
                evicted = TrimExcessItemsLocked();
            }
            DeleteEvictedTempFiles(evicted);
            SaveAndNotify();
        }
        catch { }
    }

    public void StartNativeDragOut(DependencyObject dragSource, string itemId)
    {
        StartNativeDragOutMultiple(dragSource, [itemId]);
    }

    public void StartNativeDragOutMultiple(DependencyObject dragSource, IEnumerable<string>? itemIds)
    {
        List<string> paths;
        lock (_lock)
        {
            var idSet = itemIds?.Where(s => !string.IsNullOrWhiteSpace(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var source = (idSet != null && idSet.Count > 0)
                ? _items.Where(x => idSet.Contains(x.Id))
                : _items;

            paths = source
                .Select(x => x.Path)
                .Where(p => File.Exists(p) || Directory.Exists(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        if (paths.Count == 0) return;

        try
        {
            var data = new System.Windows.DataObject();
            var files = new StringCollection();
            foreach (var p in paths) files.Add(p);
            data.SetFileDropList(files);
            DragDrop.DoDragDrop(dragSource, data, System.Windows.DragDropEffects.Copy | System.Windows.DragDropEffects.Move);
        }
        catch { }
    }

    public string? PasteFromClipboard()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsFileDropList())
            {
                var list = System.Windows.Clipboard.GetFileDropList();
                var files = new List<string>();
                foreach (string? f in list)
                {
                    if (!string.IsNullOrWhiteSpace(f)) files.Add(f);
                }
                if (files.Count > 0)
                {
                    AddFilePaths(files);
                    return $"已收入 {files.Count} 个剪贴板文件";
                }
            }

            if (System.Windows.Clipboard.ContainsImage())
            {
                var img = System.Windows.Clipboard.GetImage();
                if (img != null)
                {
                    string suffix = Guid.NewGuid().ToString("N")[..6];
                    string fileName = $"clip_{DateTime.Now:yyyyMMdd_HHmmss}_{suffix}.png";
                    string fullPath = Path.Combine(_cacheDir, fileName);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(img));
                    using (var fs = File.Create(fullPath))
                    {
                        encoder.Save(fs);
                    }

                    var item = new ShelfItemDto
                    {
                        Name = fileName,
                        Path = fullPath,
                        Kind = "image",
                        IsCachedTemp = true,
                        Exists = true,
                        SizeBytes = new FileInfo(fullPath).Length,
                        ThumbnailBase64 = Win32Interop.GetShellThumbnailBase64(fullPath, 96)
                    };
                    List<ShelfItemDto> evicted;
                    lock (_lock)
                    {
                        _items.Insert(0, item);
                        evicted = TrimExcessItemsLocked();
                    }
                    DeleteEvictedTempFiles(evicted);
                    SaveAndNotify();
                    return "已将剪贴板截图收入暂存架";
                }
            }

            if (System.Windows.Clipboard.ContainsText())
            {
                var text = System.Windows.Clipboard.GetText();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    AddTextSnippet(text);
                    return "已将剪贴板文本存为临时片段";
                }
            }
        }
        catch { }

        return null;
    }

    public void RevealInExplorer(string itemId)
    {
        ShelfItemDto? item;
        lock (_lock) { item = _items.FirstOrDefault(x => x.Id == itemId); }
        if (item == null) return;

        try
        {
            if (File.Exists(item.Path) || Directory.Exists(item.Path))
            {
                Process.Start("explorer.exe", $"/select,\"{item.Path}\"");
            }
        }
        catch { }
    }

    public void OpenItem(string itemId)
    {
        ShelfItemDto? item;
        lock (_lock) { item = _items.FirstOrDefault(x => x.Id == itemId); }
        if (item == null) return;

        try
        {
            if (File.Exists(item.Path) || Directory.Exists(item.Path))
            {
                Process.Start(new ProcessStartInfo { FileName = item.Path, UseShellExecute = true });
            }
        }
        catch { }
    }

    public void Remove(string itemId)
    {
        ShelfItemDto? removed = null;
        lock (_lock)
        {
            removed = _items.FirstOrDefault(x => x.Id == itemId);
            if (removed != null) _items.Remove(removed);
        }

        if (removed != null)
        {
            if (removed.IsCachedTemp) TryDeleteTempFile(removed.Path);
            SaveAndNotify();
        }
    }

    public void ClearAll()
    {
        List<ShelfItemDto> toClean;
        lock (_lock)
        {
            toClean = _items.Where(x => x.IsCachedTemp).ToList();
            _items.Clear();
        }

        foreach (var item in toClean) TryDeleteTempFile(item.Path);
        SaveAndNotify();
    }

    public void CleanupTempItemsOnExit()
    {
        List<ShelfItemDto> temps;
        lock (_lock)
        {
            temps = _items.Where(x => x.IsCachedTemp).ToList();
            _items.RemoveAll(x => x.IsCachedTemp);
        }
        foreach (var t in temps) TryDeleteTempFile(t.Path);
        Save();
    }

    private List<ShelfItemDto> TrimExcessItemsLocked()
    {
        if (_items.Count <= MaxShelfItems) return [];
        var evicted = _items.GetRange(MaxShelfItems, _items.Count - MaxShelfItems);
        _items.RemoveRange(MaxShelfItems, _items.Count - MaxShelfItems);
        return evicted;
    }

    private static void DeleteEvictedTempFiles(List<ShelfItemDto> evicted)
    {
        foreach (var item in evicted)
        {
            if (item.IsCachedTemp) TryDeleteTempFile(item.Path);
        }
    }

    private static void TryDeleteTempFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private void Load()
    {
        try
        {
            var loaded = AtomicFileStore.ReadJsonWithFallback<List<ShelfItemDto>>(_shelfMetaPath, JsonOptions);
            if (loaded == null) return;

            // Compute existence & thumbnails OUTSIDE _lock
            foreach (var item in loaded)
            {
                item.Exists = File.Exists(item.Path) || Directory.Exists(item.Path);
                if (item.Exists && string.IsNullOrEmpty(item.ThumbnailBase64) && item.Kind != "text")
                {
                    item.ThumbnailBase64 = Win32Interop.GetShellThumbnailBase64(item.Path, 96);
                }
            }

            List<ShelfItemDto> evicted;
            lock (_lock)
            {
                _items.Clear();
                _items.AddRange(loaded);
                evicted = TrimExcessItemsLocked();
            }
            DeleteEvictedTempFiles(evicted);
        }
        catch { }
    }

    private void Save()
    {
        try
        {
            List<ShelfItemDto> snapshot;
            lock (_lock) { snapshot = _items.ToList(); }
            AtomicFileStore.WriteTextAtomic(_shelfMetaPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        }
        catch { }
    }

    private void SaveAndNotify()
    {
        Save();
        ShelfChanged?.Invoke(GetItems());
    }
}
