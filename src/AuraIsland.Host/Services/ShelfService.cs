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
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".ico"
    };

    private readonly string _shelfMetaPath;
    private readonly string _cacheDir;
    private readonly object _lock = new();
    private readonly List<ShelfItemDto> _items = new();

    public event Action<List<ShelfItemDto>>? ShelfChanged;

    public ShelfService(ConfigService configService)
    {
        _shelfMetaPath = Path.Combine(configService.AppDataDir, "shelf.json");
        _cacheDir = Path.Combine(configService.LocalCacheDir, "ShelfCache");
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
        bool changed = false;
        lock (_lock)
        {
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string fullPath = Path.GetFullPath(raw);
                bool isDir = Directory.Exists(fullPath);
                bool isFile = File.Exists(fullPath);
                if (!isDir && !isFile) continue;

                // Avoid duplicate exact path; bump to top instead
                var existing = _items.FirstOrDefault(x => string.Equals(x.Path, fullPath, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    _items.Remove(existing);
                    existing.AddedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    existing.Exists = true;
                    _items.Insert(0, existing);
                    changed = true;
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

                var item = new ShelfItemDto
                {
                    Name = isDir ? new DirectoryInfo(fullPath).Name : Path.GetFileName(fullPath),
                    Path = fullPath,
                    Kind = kind,
                    IsCachedTemp = false,
                    Exists = true,
                    SizeBytes = size,
                    ThumbnailBase64 = Win32Interop.GetShellThumbnailBase64(fullPath, 96)
                };

                _items.Insert(0, item);
                changed = true;
            }

            if (_items.Count > 40)
            {
                _items.RemoveRange(40, _items.Count - 40);
            }
        }

        if (changed)
        {
            SaveAndNotify();
        }
    }

    public void AddTextSnippet(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        string fileName = $"snippet_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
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

        lock (_lock)
        {
            _items.Insert(0, item);
        }
        SaveAndNotify();
    }

    public void AddImageDataUrl(string dataUrl, string? suggestedName = null)
    {
        try
        {
            int commaIdx = dataUrl.IndexOf(',');
            if (commaIdx < 0) return;
            var bytes = Convert.FromBase64String(dataUrl[(commaIdx + 1)..]);
            string ext = dataUrl.Contains("image/jpeg") ? ".jpg" : ".png";
            string safeName = string.IsNullOrWhiteSpace(suggestedName)
                ? $"image_{DateTime.Now:yyyyMMdd_HHmmss}{ext}"
                : Path.GetFileName(suggestedName);
            foreach (var bad in Path.GetInvalidFileNameChars())
            {
                safeName = safeName.Replace(bad, '_');
            }
            string fileName = string.IsNullOrWhiteSpace(safeName) ? $"image_{DateTime.Now:yyyyMMdd_HHmmss}{ext}" : safeName;
            string fullPath = Path.Combine(_cacheDir, fileName);
            File.WriteAllBytes(fullPath, bytes);

            var item = new ShelfItemDto
            {
                Name = fileName,
                Path = fullPath,
                Kind = "image",
                IsCachedTemp = true,
                Exists = true,
                SizeBytes = bytes.Length,
                ThumbnailBase64 = Win32Interop.GetShellThumbnailBase64(fullPath, 96) ?? dataUrl
            };

            lock (_lock)
            {
                _items.Insert(0, item);
            }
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
                    string fileName = $"clip_{DateTime.Now:yyyyMMdd_HHmmss}.png";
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
                    lock (_lock) { _items.Insert(0, item); }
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

    private static void TryDeleteTempFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_shelfMetaPath)) return;
            var json = File.ReadAllText(_shelfMetaPath);
            var loaded = JsonSerializer.Deserialize<List<ShelfItemDto>>(json, JsonOptions);
            if (loaded == null) return;

            lock (_lock)
            {
                _items.Clear();
                foreach (var item in loaded)
                {
                    item.Exists = File.Exists(item.Path) || Directory.Exists(item.Path);
                    if (item.Exists && string.IsNullOrEmpty(item.ThumbnailBase64) && item.Kind != "text")
                    {
                        item.ThumbnailBase64 = Win32Interop.GetShellThumbnailBase64(item.Path, 96);
                    }
                    _items.Add(item);
                }
            }
        }
        catch { }
    }

    private void Save()
    {
        try
        {
            List<ShelfItemDto> snapshot;
            lock (_lock) { snapshot = _items.ToList(); }
            File.WriteAllText(_shelfMetaPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        }
        catch { }
    }

    private void SaveAndNotify()
    {
        Save();
        ShelfChanged?.Invoke(GetItems());
    }
}
