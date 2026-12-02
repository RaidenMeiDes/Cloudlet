using System.IO;
using System.Text.Json;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;
using AuraIsland.Host.Services;
using NAudio.Wave;

namespace AuraIsland.Host.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        Console.WriteLine("Running Cloudlet Host Unit Tests...");

        Run("TrayAndHotkeyService.TryParseHotkey parses standard combos", TestTryParseHotkeyValid);
        Run("TrayAndHotkeyService.TryParseHotkey rejects invalid combos", TestTryParseHotkeyInvalid);
        Run("AppConfig.Sanitize clamps out-of-range and invalid fields", TestAppConfigSanitize);
        Run("AtomicFileStore writes atomically and recovers from .bak on corruption", TestAtomicFileStore);
        Run("ShelfService.TryParseImageDataUrl enforces safe MIME and strips dangerous extensions", TestShelfImageDataUrlSanitization);
        Run("ShelfService evicts items beyond 40 and deletes temp cache files", TestShelfEvictionCleanup);
        Run("AudioSpectrumService resolves IEEE Float, PCM16, and Extensible formats", TestAudioFormatResolution);
        Run("AudioSpectrumService decodes interleaved Float32 and PCM16 into mono ring buffer", TestAudioDecoding);

        Console.WriteLine($"\nSummary: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"  [PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.Error.WriteLine($"  [FAIL] {name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestTryParseHotkeyValid()
    {
        Assert(TrayAndHotkeyService.TryParseHotkey("Alt+Space", out uint mods, out uint vk), "Alt+Space should parse");
        Assert(mods == Win32Interop.MOD_ALT && vk == 0x20, $"Unexpected Alt+Space result: mods={mods}, vk={vk}");

        Assert(TrayAndHotkeyService.TryParseHotkey(" win + alt + d ", out mods, out vk), "Win+Alt+D should parse");
        Assert(mods == (Win32Interop.MOD_WIN | Win32Interop.MOD_ALT) && vk == 'D', "Unexpected Win+Alt+D result");

        Assert(TrayAndHotkeyService.TryParseHotkey("Ctrl+Shift+F12", out mods, out vk), "Ctrl+Shift+F12 should parse");
        Assert(mods == (Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT) && vk == 0x7B, "Unexpected Ctrl+Shift+F12 result");
    }

    private static void TestTryParseHotkeyInvalid()
    {
        Assert(!TrayAndHotkeyService.TryParseHotkey("", out _, out _), "Empty string should fail");
        Assert(!TrayAndHotkeyService.TryParseHotkey("Alt+Ctrl", out _, out _), "Modifiers without key should fail");
        Assert(!TrayAndHotkeyService.TryParseHotkey("Alt+F99", out _, out _), "Invalid function key should fail");
    }

    private static void TestAppConfigSanitize()
    {
        var cfg = new AppConfig
        {
            Theme = "neon-invalid",
            Opacity = 5.0,
            CornerRadius = 999,
            Scale = double.NaN,
            TopOffset = -20,
            OffsetX = 99999,
            OffsetY = -10,
            IdleMetric = "invalid",
            TriggerMode = "voice",
            HoverDelayMs = 1,
            MonitorMode = "unknown",
            Hotkey = "   ",
            Language = ""
        };

        cfg.Sanitize();

        Assert(cfg.Theme == "pearl", $"Expected pearl theme, got {cfg.Theme}");
        Assert(Math.Abs(cfg.Opacity - 1.0) < 1e-6, $"Expected Opacity 1.0, got {cfg.Opacity}");
        Assert(cfg.CornerRadius == 34, $"Expected CornerRadius 34, got {cfg.CornerRadius}");
        Assert(Math.Abs(cfg.Scale - 1.0) < 1e-6, $"Expected Scale 1.0 on NaN, got {cfg.Scale}");
        Assert(cfg.TopOffset == 2, $"Expected TopOffset 2, got {cfg.TopOffset}");
        Assert(cfg.OffsetX == 4000, $"Expected OffsetX 4000, got {cfg.OffsetX}");
        Assert(cfg.OffsetY == 0, $"Expected OffsetY 0, got {cfg.OffsetY}");
        Assert(cfg.IdleMetric == "net", $"Expected IdleMetric net, got {cfg.IdleMetric}");
        Assert(cfg.TriggerMode == "hover", $"Expected TriggerMode hover, got {cfg.TriggerMode}");
        Assert(cfg.HoverDelayMs == 40, $"Expected HoverDelayMs 40, got {cfg.HoverDelayMs}");
        Assert(cfg.MonitorMode == "primary", $"Expected MonitorMode primary, got {cfg.MonitorMode}");
        Assert(cfg.Hotkey == "Alt+Space", $"Expected default Hotkey, got {cfg.Hotkey}");
        Assert(cfg.Language == "zh-CN", $"Expected default Language, got {cfg.Language}");
    }

    private static void TestAtomicFileStore()
    {
        string dir = Path.Combine(Path.GetTempPath(), "CloudletTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            string filePath = Path.Combine(dir, "config.json");
            var opts = new JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };

            var first = new AppConfig { Theme = "aurora", CornerRadius = 28 };
            AtomicFileStore.WriteTextAtomic(filePath, JsonSerializer.Serialize(first, opts));

            var second = new AppConfig { Theme = "glass", CornerRadius = 20 };
            AtomicFileStore.WriteTextAtomic(filePath, JsonSerializer.Serialize(second, opts));

            // No leftover .tmp files
            var tmpFiles = Directory.GetFiles(dir, "*.tmp");
            Assert(tmpFiles.Length == 0, $"Expected 0 .tmp files, found {tmpFiles.Length}");
            Assert(File.Exists(filePath + ".bak"), "Expected .bak file after second atomic write");

            var loaded = AtomicFileStore.ReadJsonWithFallback<AppConfig>(filePath, opts);
            Assert(loaded?.Theme == "glass", $"Expected glass, got {loaded?.Theme}");

            // Corrupt primary file and verify fallback recovers .bak (first write: aurora)
            File.WriteAllText(filePath, "{ corrupted json !!!");
            var recovered = AtomicFileStore.ReadJsonWithFallback<AppConfig>(filePath, opts);
            Assert(recovered?.Theme == "aurora", $"Expected fallback to aurora, got {recovered?.Theme}");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void TestShelfImageDataUrlSanitization()
    {
        string pngBase64 = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        // Dangerous extension in suggestedName MUST be replaced by MIME extension
        Assert(
            ShelfService.TryParseImageDataUrl($"data:image/png;base64,{pngBase64}", @"..\..\evil\payload.exe", out var bytes, out var safeName),
            "Valid PNG data URL should be accepted");
        Assert(bytes.Length == 8, $"Expected 8 decoded bytes, got {bytes.Length}");
        Assert(safeName.EndsWith(".png", StringComparison.OrdinalIgnoreCase), $"Expected .png extension, got {safeName}");
        Assert(!safeName.Contains(".exe", StringComparison.OrdinalIgnoreCase), $"Extension .exe must be stripped: {safeName}");
        Assert(!safeName.Contains('/') && !safeName.Contains('\\'), $"Path separators must be stripped: {safeName}");

        // JPEG maps to .jpg
        Assert(
            ShelfService.TryParseImageDataUrl($"data:image/jpeg;base64,{pngBase64}", "photo.bat", out _, out var jpgName),
            "Valid JPEG data URL should be accepted");
        Assert(jpgName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase), $"Expected .jpg extension, got {jpgName}");

        // Unique GUID suffix prevents collisions
        Assert(ShelfService.TryParseImageDataUrl($"data:image/png;base64,{pngBase64}", "same.png", out _, out var name1),
            "First PNG parse should succeed");
        Assert(ShelfService.TryParseImageDataUrl($"data:image/png;base64,{pngBase64}", "same.png", out _, out var name2),
            "Second PNG parse should succeed");
        Assert(!string.Equals(name1, name2, StringComparison.OrdinalIgnoreCase),
            $"Expected unique filenames, got {name1} and {name2}");

        // Non-image MIME rejected
        Assert(!ShelfService.TryParseImageDataUrl($"data:application/x-msdownload;base64,{pngBase64}", "a.exe", out _, out _),
            "Executable MIME must be rejected");
        Assert(!ShelfService.TryParseImageDataUrl($"data:text/html;base64,{pngBase64}", "a.html", out _, out _),
            "HTML MIME must be rejected");

        // Oversized (>10MB) rejected
        var oversizedB64 = Convert.ToBase64String(new byte[10 * 1024 * 1024 + 16]);
        Assert(!ShelfService.TryParseImageDataUrl($"data:image/png;base64,{oversizedB64}", "big.png", out _, out _),
            "Payload exceeding 10MB must be rejected");
    }

    private static void TestShelfEvictionCleanup()
    {
        string dir = Path.Combine(Path.GetTempPath(), "CloudletShelfTests_" + Guid.NewGuid().ToString("N"));
        string cacheDir = Path.Combine(dir, "ShelfCache");
        try
        {
            var shelf = new ShelfService(dir, cacheDir);
            for (int i = 0; i < 45; i++)
            {
                shelf.AddTextSnippet($"snippet #{i}");
            }

            var items = shelf.GetItems();
            Assert(items.Count == 40, $"Expected shelf capped at 40 items, got {items.Count}");

            var cachedFiles = Directory.GetFiles(cacheDir);
            Assert(cachedFiles.Length == 40, $"Expected 40 temp cache files after eviction, got {cachedFiles.Length}");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void TestAudioFormatResolution()
    {
        var floatFmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        Assert(AudioSpectrumService.ResolveSampleFormat(floatFmt) == AudioSpectrumService.SampleFormat.IeeeFloat32,
            "Standard 32-bit IEEE Float should resolve to IeeeFloat32");

        var pcm16Fmt = new WaveFormat(44100, 16, 2);
        Assert(AudioSpectrumService.ResolveSampleFormat(pcm16Fmt) == AudioSpectrumService.SampleFormat.Pcm16,
            "Standard 16-bit PCM should resolve to Pcm16");

        var extPcm16 = new WaveFormatExtensible(48000, 16, 6);
        Assert(AudioSpectrumService.ResolveSampleFormat(extPcm16) == AudioSpectrumService.SampleFormat.Pcm16,
            "Extensible 16-bit PCM should resolve to Pcm16");

        // WaveFormatExtensible with 32-bit float subformat (using standard constructor + bits=32 resolves via BitsPerSample/SubFormat)
        var extFloat32 = WaveFormat.CreateCustomFormat(WaveFormatEncoding.Extensible, 48000, 2, 48000 * 8, 8, 32);
        Assert(AudioSpectrumService.ResolveSampleFormat(extFloat32) == AudioSpectrumService.SampleFormat.IeeeFloat32,
            "Extensible 32-bit format should resolve to IeeeFloat32");
    }

    private static void TestAudioDecoding()
    {
        // 1. Stereo IEEE Float32: frame 0 = (0.5, -0.1) => mono 0.2; frame 1 = (1.0, 0.5) => mono 0.75
        var floatBuf = new byte[16];
        Buffer.BlockCopy(BitConverter.GetBytes(0.5f), 0, floatBuf, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(-0.1f), 0, floatBuf, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, floatBuf, 8, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(0.5f), 0, floatBuf, 12, 4);

        var ring = new float[4];
        int pos = 3; // verify wraparound
        int count = AudioSpectrumService.DecodeInterleavedToMono(
            floatBuf, floatBuf.Length, channels: 2, AudioSpectrumService.SampleFormat.IeeeFloat32, ring, ref pos);
        Assert(count == 2, $"Expected 2 decoded float frames, got {count}");
        Assert(pos == 1, $"Expected ringPos wrapped to 1, got {pos}");
        Assert(Math.Abs(ring[3] - 0.2f) < 1e-5f, $"Expected ring[3]=0.2, got {ring[3]}");
        Assert(Math.Abs(ring[0] - 0.75f) < 1e-5f, $"Expected ring[0]=0.75, got {ring[0]}");

        // 2. Stereo PCM16: frame 0 = (16384, 16384) => mono 0.5; frame 1 = (-32768, 0) => mono -0.5
        var pcmBuf = new byte[8];
        Buffer.BlockCopy(BitConverter.GetBytes((short)16384), 0, pcmBuf, 0, 2);
        Buffer.BlockCopy(BitConverter.GetBytes((short)16384), 0, pcmBuf, 2, 2);
        Buffer.BlockCopy(BitConverter.GetBytes((short)-32768), 0, pcmBuf, 4, 2);
        Buffer.BlockCopy(BitConverter.GetBytes((short)0), 0, pcmBuf, 6, 2);

        var pcmRing = new float[4];
        int pcmPos = 0;
        int pcmCount = AudioSpectrumService.DecodeInterleavedToMono(
            pcmBuf, pcmBuf.Length, channels: 2, AudioSpectrumService.SampleFormat.Pcm16, pcmRing, ref pcmPos);
        Assert(pcmCount == 2, $"Expected 2 decoded PCM16 frames, got {pcmCount}");
        Assert(Math.Abs(pcmRing[0] - 0.5f) < 1e-4f, $"Expected pcmRing[0]=0.5, got {pcmRing[0]}");
        Assert(Math.Abs(pcmRing[1] - (-0.5f)) < 1e-4f, $"Expected pcmRing[1]=-0.5, got {pcmRing[1]}");
    }
}
