using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;

namespace AuraIsland.Host.Services;

public sealed class ClipboardService : IDisposable
{
    private const int MaxItems = 30;
    private readonly List<ClipboardItemDto> _items = new();
    private readonly object _lock = new();
    private IntPtr _hwnd;
    private bool _listening;
    private bool _enabled = true;
    private bool _paused;
    private bool _ignoreNext;

    public event Action<List<ClipboardItemDto>>? ClipboardChanged;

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

        if (_ignoreNext)
        {
            _ignoreNext = false;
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

    private bool TryCaptureCurrentClipboard()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText())
            {
                string text = System.Windows.Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(text)) return true;
                if (text.Length > 4000) text = text[..4000];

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
                    Trim();
                }

                ClipboardChanged?.Invoke(GetItems());
                return true;
            }
            else if (System.Windows.Clipboard.ContainsImage())
            {
                var img = System.Windows.Clipboard.GetImage();
                if (img == null) return true;
                string? b64 = EncodeBitmapSourceThumbnail(img, 240);
                if (string.IsNullOrEmpty(b64)) return true;

                lock (_lock)
                {
                    InsertSorted(new ClipboardItemDto
                    {
                        Kind = "image",
                        ImageBase64 = b64
                    });
                    Trim();
                }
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
        lock (_lock) { item = _items.FirstOrDefault(x => x.Id == id); }
        if (item == null) return;

        try
        {
            _ignoreNext = true;
            if (item.Kind == "text" && item.Text != null)
            {
                System.Windows.Clipboard.SetText(item.Text);
            }
            else if (item.Kind == "image" && !string.IsNullOrEmpty(item.ImageBase64))
            {
                int idx = item.ImageBase64.IndexOf(',');
                if (idx >= 0)
                {
                    byte[] bytes = Convert.FromBase64String(item.ImageBase64[(idx + 1)..]);
                    using var ms = new MemoryStream(bytes);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    System.Windows.Clipboard.SetImage(bmp);
                }
            }
        }
        catch
        {
            _ignoreNext = false;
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
        lock (_lock)
        {
            _items.RemoveAll(x => x.Id == id);
        }
        ClipboardChanged?.Invoke(GetItems());
    }

    public void Clear(bool keepPinned = true)
    {
        lock (_lock)
        {
            if (keepPinned) _items.RemoveAll(x => !x.Pinned);
            else _items.Clear();
        }
        ClipboardChanged?.Invoke(GetItems());
    }

    private void InsertSorted(ClipboardItemDto item)
    {
        int insertIdx = _items.FindIndex(x => !x.Pinned);
        if (insertIdx < 0) _items.Add(item);
        else _items.Insert(insertIdx, item);
    }

    private void Trim()
    {
        while (_items.Count > MaxItems)
        {
            int lastUnpinned = _items.FindLastIndex(x => !x.Pinned);
            if (lastUnpinned >= 0) _items.RemoveAt(lastUnpinned);
            else break;
        }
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
    }
}
