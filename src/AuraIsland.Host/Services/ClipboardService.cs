using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;

namespace AuraIsland.Host.Services;

public sealed class ClipboardService : IDisposable
{
    private const int MaxItems = 30;
    private const string FormatExcludeMonitor = "ExcludeClipboardContentFromMonitorProcessing";
    private const string FormatCanIncludeHistory = "CanIncludeInClipboardHistory";
    private const string FormatViewerIgnore = "Clipboard Viewer Ignore";

    private readonly List<ClipboardItemDto> _items = new();
    private readonly Dictionary<string, string> _imageFilePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private readonly string _imageCacheDir;
    private IntPtr _hwnd;
    private bool _listening;
    private volatile bool _enabled = true;
    private volatile bool _paused;
    private uint _lastSelfSequenceNumber;
    private bool _hasSelfSequenceNumber;

    public event Action<List<ClipboardItemDto>>? ClipboardChanged;

    public ClipboardService(ConfigService? configService = null)
    {
        string baseDir = configService?.LocalCacheDir
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cloudlet");
        _imageCacheDir = Path.Combine(baseDir, "ClipboardCache");
        try
        {
            Directory.CreateDirectory(_imageCacheDir);
            // Clean up any leftover temp images from an abnormal prior exit
            foreach (var file in Directory.GetFiles(_imageCacheDir))
            {
                TryDeleteFile(file);
            }
        }
        catch { }
    }

    public void Configure(bool enabled, bool paused)
    {
        _enabled = enabled;
        _paused = paused;
    }

    public void AttachWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || _listening) return;
        _hwnd = hwnd;
        _listening = Win32Interop.AddClipboardFormatListener(hwnd);
    }

    public bool HandleWindowMessage(int msg)
    {
        if (msg != Win32Interop.WM_CLIPBOARDUPDATE) return false;
        if (!_enabled || _paused) return true;

        uint seq = Win32Interop.GetClipboardSequenceNumber();
        if (_hasSelfSequenceNumber && seq == _lastSelfSequenceNumber)
        {
            _hasSelfSequenceNumber = false;
            return true;
        }

        _ = CaptureWithRetryAsync();
        return true;
    }

    private async Task CaptureWithRetryAsync()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            bool ok = false;
            try
            {
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    ok = TryCaptureCurrentClipboard();
                });
            }
            catch { }

            if (ok) return;
            await Task.Delay(35);
        }
    }

    public List<ClipboardItemDto> GetItems()
    {
        lock (_lock) { return _items.ToList(); }
    }

    private static bool IsExcludedFromMonitoring()
    {
        try
        {
            var dataObj = System.Windows.Clipboard.GetDataObject();
            if (dataObj == null) return false;

            if (dataObj.GetDataPresent(FormatExcludeMonitor, autoConvert: false) ||
                dataObj.GetDataPresent(FormatViewerIgnore, autoConvert: false))
            {
                return true;
            }

            if (dataObj.GetDataPresent(FormatCanIncludeHistory, autoConvert: false))
            {
                var raw = dataObj.GetData(FormatCanIncludeHistory, autoConvert: false);
                if (raw is MemoryStream ms)
                {
                    if (ms.Length > 0 && ms.ToArray()[0] == 0) return true;
                }
                else if (raw is byte[] bytes)
                {
                    if (bytes.Length > 0 && bytes[0] == 0) return true;
                }
                else if (raw is int iVal && iVal == 0)
                {
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private bool TryCaptureCurrentClipboard()
    {
        try
        {
            if (IsExcludedFromMonitoring()) return true;

            if (System.Windows.Clipboard.ContainsText())
            {
                string text = System.Windows.Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(text)) return true;
                if (text.Length > 4000) text = text[..4000];

                List<string> evictedFiles;
                lock (_lock)
                {
                    var existing = _items.FirstOrDefault(x => x.Kind == "text" && x.Text == text);
                    if (existing != null)
                    {
                        _items.Remove(existing);
                        existing.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        InsertSorted(existing);
                    }
                    else
                    {
                        InsertSorted(new ClipboardItemDto
                        {
                            Kind = "text",
                            Text = text
                        });
                    }
                    evictedFiles = TrimLocked();
                }

                DeleteFiles(evictedFiles);
                ClipboardChanged?.Invoke(GetItems());
                return true;
            }
            else if (System.Windows.Clipboard.ContainsImage())
            {
                var img = System.Windows.Clipboard.GetImage();
                if (img == null) return true;
                string? b64 = EncodeBitmapSourceThumbnail(img, 240);
                if (string.IsNullOrEmpty(b64)) return true;

                var item = new ClipboardItemDto
                {
                    Kind = "image",
                    ImageBase64 = b64
                };

                string? cachedFullPath = SaveFullImageToCache(img, item.Id);

                List<string> evictedFiles;
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(cachedFullPath))
                    {
                        _imageFilePaths[item.Id] = cachedFullPath;
                    }
                    InsertSorted(item);
                    evictedFiles = TrimLocked();
                }

                DeleteFiles(evictedFiles);
                ClipboardChanged?.Invoke(GetItems());
                return true;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void CopyItemToClipboard(string id)
    {
        ClipboardItemDto? item;
        string? cachedPath = null;
        lock (_lock)
        {
            item = _items.FirstOrDefault(x => x.Id == id);
            if (item != null)
            {
                _imageFilePaths.TryGetValue(item.Id, out cachedPath);
            }
        }
        if (item == null) return;

        BitmapImage? imageToSet = null;
        if (item.Kind == "image")
        {
            imageToSet = LoadFullOrThumbnailImage(cachedPath, item.ImageBase64);
            if (imageToSet == null) return;
        }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (item.Kind == "text" && item.Text != null)
                {
                    System.Windows.Clipboard.SetText(item.Text);
                }
                else if (imageToSet != null)
                {
                    System.Windows.Clipboard.SetImage(imageToSet);
                }
                _lastSelfSequenceNumber = Win32Interop.GetClipboardSequenceNumber();
                _hasSelfSequenceNumber = true;
                return;
            }
            catch (COMException) when (attempt < 2)
            {
                Thread.Sleep(30);
            }
            catch
            {
                return;
            }
        }
    }

    private static BitmapImage? LoadFullOrThumbnailImage(string? cachedPath, string? fallbackDataUrl)
    {
        try
        {
            if (!string.IsNullOrEmpty(cachedPath) && File.Exists(cachedPath))
            {
                var bytes = File.ReadAllBytes(cachedPath);
                return DecodeBitmapImage(bytes);
            }

            if (!string.IsNullOrEmpty(fallbackDataUrl))
            {
                int idx = fallbackDataUrl.IndexOf(',');
                if (idx >= 0)
                {
                    var bytes = Convert.FromBase64String(fallbackDataUrl[(idx + 1)..]);
                    return DecodeBitmapImage(bytes);
                }
            }
        }
        catch { }
        return null;
    }

    private static BitmapImage DecodeBitmapImage(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private string? SaveFullImageToCache(BitmapSource source, string itemId)
    {
        try
        {
            Directory.CreateDirectory(_imageCacheDir);
            string fullPath = Path.Combine(_imageCacheDir, $"clip_{itemId}.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var fs = File.Create(fullPath);
            encoder.Save(fs);
            return fullPath;
        }
        catch
        {
            return null;
        }
    }

    public void TogglePin(string id)
    {
        lock (_lock)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            if (item == null) return;
            item.Pinned = !item.Pinned;
            _items.Sort((a, b) =>
            {
                int pinCmp = b.Pinned.CompareTo(a.Pinned);
                return pinCmp != 0 ? pinCmp : b.Timestamp.CompareTo(a.Timestamp);
            });
        }
        ClipboardChanged?.Invoke(GetItems());
    }

    public void Delete(string id)
    {
        string? fileToDelete = null;
        lock (_lock)
        {
            _items.RemoveAll(x => x.Id == id);
            if (_imageFilePaths.Remove(id, out var path))
            {
                fileToDelete = path;
            }
        }
        if (fileToDelete != null) TryDeleteFile(fileToDelete);
        ClipboardChanged?.Invoke(GetItems());
    }

    public void Clear(bool keepPinned = true)
    {
        var filesToDelete = new List<string>();
        lock (_lock)
        {
            if (keepPinned)
            {
                foreach (var item in _items.Where(x => !x.Pinned))
                {
                    if (_imageFilePaths.Remove(item.Id, out var path))
                        filesToDelete.Add(path);
                }
                _items.RemoveAll(x => !x.Pinned);
            }
            else
            {
                filesToDelete.AddRange(_imageFilePaths.Values);
                _imageFilePaths.Clear();
                _items.Clear();
            }
        }
        DeleteFiles(filesToDelete);
        ClipboardChanged?.Invoke(GetItems());
    }

    private void InsertSorted(ClipboardItemDto item)
    {
        int insertIdx = _items.FindIndex(x => !x.Pinned);
        if (insertIdx < 0) _items.Add(item);
        else _items.Insert(insertIdx, item);
    }

    private List<string> TrimLocked()
    {
        var filesToDelete = new List<string>();
        while (_items.Count > MaxItems)
        {
            int lastUnpinned = _items.FindLastIndex(x => !x.Pinned);
            if (lastUnpinned >= 0)
            {
                var evicted = _items[lastUnpinned];
                _items.RemoveAt(lastUnpinned);
                if (_imageFilePaths.Remove(evicted.Id, out var path))
                {
                    filesToDelete.Add(path);
                }
            }
            else break;
        }
        return filesToDelete;
    }

    private static void DeleteFiles(IEnumerable<string> paths)
    {
        foreach (var p in paths) TryDeleteFile(p);
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static string? EncodeBitmapSourceThumbnail(BitmapSource source, int maxWidth)
    {
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var rawMs = new MemoryStream();
            encoder.Save(rawMs);
            rawMs.Position = 0;

            using var bmp = new Bitmap(rawMs);
            int w = bmp.Width;
            int h = bmp.Height;
            if (w > maxWidth)
            {
                h = Math.Max(1, (int)(h * (maxWidth / (double)w)));
                w = maxWidth;
            }
            using var resized = new Bitmap(bmp, new System.Drawing.Size(w, h));
            using var outMs = new MemoryStream();
            resized.Save(outMs, ImageFormat.Png);
            return "data:image/png;base64," + Convert.ToBase64String(outMs.ToArray());
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_listening && _hwnd != IntPtr.Zero)
        {
            Win32Interop.RemoveClipboardFormatListener(_hwnd);
            _listening = false;
        }

        List<string> files;
        lock (_lock)
        {
            files = _imageFilePaths.Values.ToList();
            _imageFilePaths.Clear();
        }
        DeleteFiles(files);
    }
}
