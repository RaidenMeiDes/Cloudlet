using System.IO;
using System.Text;
using System.Text.Json;

namespace AuraIsland.Host.Services;

public static class AtomicFileStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteTextAtomic(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
        string bakPath = path + ".bak";
        try
        {
            File.WriteAllText(tmpPath, content, Utf8NoBom);
            if (File.Exists(path))
            {
                try { File.Copy(path, bakPath, overwrite: true); } catch { }
            }
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            throw;
        }
    }

    public static T? ReadJsonWithFallback<T>(string path, JsonSerializerOptions options) where T : class
    {
        if (TryReadJson<T>(path, options, out var primary))
        {
            return primary;
        }

        string bakPath = path + ".bak";
        if (TryReadJson<T>(bakPath, options, out var backup))
        {
            return backup;
        }

        return null;
    }

    private static bool TryReadJson<T>(string path, JsonSerializerOptions options, out T? result) where T : class
    {
        result = null;
        try
        {
            if (!File.Exists(path)) return false;
            var json = File.ReadAllText(path, Utf8NoBom);
            if (string.IsNullOrWhiteSpace(json)) return false;
            var parsed = JsonSerializer.Deserialize<T>(json, options);
            if (parsed == null) return false;
            result = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
