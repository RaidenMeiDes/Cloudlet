using System.IO;
using System.Text.Json;
using AuraIsland.Host.Models;

namespace AuraIsland.Host.Services;

public sealed class NotesService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _notesPath;
    private readonly object _lock = new();
    private readonly List<NoteItemDto> _notes = new();

    public event Action<List<NoteItemDto>>? NotesChanged;

    public NotesService(ConfigService configService)
    {
        _notesPath = Path.Combine(configService.AppDataDir, "notes.json");
        Load();
    }

    public List<NoteItemDto> GetAll()
    {
        lock (_lock) { return _notes.ToList(); }
    }

    public void Add(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        lock (_lock)
        {
            _notes.Insert(0, new NoteItemDto { Text = text.Trim() });
        }
        SaveAndNotify();
    }

    public void Toggle(string id)
    {
        lock (_lock)
        {
            var note = _notes.FirstOrDefault(n => n.Id == id);
            if (note != null) note.Done = !note.Done;
        }
        SaveAndNotify();
    }

    public void Delete(string id)
    {
        lock (_lock)
        {
            _notes.RemoveAll(n => n.Id == id);
        }
        SaveAndNotify();
    }

    public void ClearCompleted()
    {
        lock (_lock)
        {
            _notes.RemoveAll(n => n.Done);
        }
        SaveAndNotify();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_notesPath)) return;
            var loaded = JsonSerializer.Deserialize<List<NoteItemDto>>(File.ReadAllText(_notesPath), JsonOptions);
            if (loaded != null)
            {
                lock (_lock)
                {
                    _notes.Clear();
                    _notes.AddRange(loaded);
                }
            }
        }
        catch { }
    }

    private void SaveAndNotify()
    {
        try
        {
            List<NoteItemDto> snap;
            lock (_lock) { snap = _notes.ToList(); }
            File.WriteAllText(_notesPath, JsonSerializer.Serialize(snap, JsonOptions));
            NotesChanged?.Invoke(snap);
        }
        catch { }
    }
}
