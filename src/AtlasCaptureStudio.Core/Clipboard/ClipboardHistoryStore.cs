using System.Text.Json;

namespace AtlasCaptureStudio.Core.Clipboard;

public enum ClipKind
{
    Text,
    Image,
}

public sealed class ClipEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public ClipKind Kind { get; init; }

    public string? Text { get; init; }

    public string? ImageFile { get; init; }

    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;

    public bool Pinned { get; set; }

    public string Preview => Kind == ClipKind.Text
        ? TrimPreview(Text)
        : "Image";

    private static string TrimPreview(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var single = text.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        return single.Length <= 180 ? single : single[..180] + "…";
    }
}

public sealed class ClipboardHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _root;
    private readonly int _capacity;
    private readonly List<ClipEntry> _entries = [];

    public ClipboardHistoryStore(string root, int capacity = 200)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new ArgumentException("A local folder is required.", nameof(root));
        }

        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        _root = root;
        _capacity = capacity;
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(ImageDirectory);
        Load();
    }

    public bool IsPaused { get; set; }

    public string Root => _root;

    public IReadOnlyList<ClipEntry> Entries => _entries;

    private string IndexPath => Path.Combine(_root, "history.json");

    private string ImageDirectory => Path.Combine(_root, "images");

    public ClipEntry? AddText(string? text)
    {
        if (IsPaused || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        var newest = _entries.FirstOrDefault();
        if (newest is { Kind: ClipKind.Text, Pinned: false } && string.Equals(newest.Text, trimmed, StringComparison.Ordinal))
        {
            return newest;
        }

        var entry = new ClipEntry { Kind = ClipKind.Text, Text = trimmed };
        Insert(entry);
        return entry;
    }

    public ClipEntry? AddImage(byte[]? png)
    {
        if (IsPaused || png is null || png.Length < 8)
        {
            return null;
        }

        var entry = new ClipEntry { Kind = ClipKind.Image, ImageFile = entryFile(Guid.NewGuid()) };
        File.WriteAllBytes(Path.Combine(ImageDirectory, entry.ImageFile), png);
        entry = new ClipEntry
        {
            Id = Path.GetFileNameWithoutExtension(entry.ImageFile) is var name && Guid.TryParse(name, out var id) ? id : Guid.NewGuid(),
            Kind = ClipKind.Image,
            ImageFile = entry.ImageFile,
        };
        Insert(entry);
        return entry;

        static string entryFile(Guid id) => id.ToString("N") + ".png";
    }

    public IReadOnlyList<ClipEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _entries.ToList();
        }

        return _entries.Where(entry =>
                (entry.Text?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (entry.Kind == ClipKind.Image && "image".Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public void Pin(Guid id, bool pinned)
    {
        var entry = Find(id);
        entry.Pinned = pinned;
        Save();
    }

    public void Remove(Guid id)
    {
        var entry = Find(id);
        _entries.Remove(entry);
        DeleteImage(entry);
        Save();
    }

    public void ClearAll()
    {
        foreach (var entry in _entries.ToList())
        {
            DeleteImage(entry);
        }

        _entries.Clear();
        Save();
    }

    public byte[]? ReadImage(Guid id)
    {
        var entry = Find(id);
        if (entry.Kind != ClipKind.Image || string.IsNullOrWhiteSpace(entry.ImageFile))
        {
            return null;
        }

        var path = Path.Combine(ImageDirectory, entry.ImageFile);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public string? TextOf(Guid id) => Find(id).Text;

    private ClipEntry Find(Guid id) =>
        _entries.FirstOrDefault(entry => entry.Id == id)
        ?? throw new KeyNotFoundException("That clipboard item is no longer in history.");

    private void Insert(ClipEntry entry)
    {
        _entries.Insert(0, entry);
        Trim();
        Save();
    }

    private void Trim()
    {
        while (_entries.Count > _capacity)
        {
            var victim = _entries.LastOrDefault(entry => !entry.Pinned);
            if (victim is null)
            {
                return;
            }

            _entries.Remove(victim);
            DeleteImage(victim);
        }
    }

    private void DeleteImage(ClipEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ImageFile))
        {
            return;
        }

        var path = Path.Combine(ImageDirectory, Path.GetFileName(entry.ImageFile));
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private void Load()
    {
        if (!File.Exists(IndexPath))
        {
            return;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<List<ClipEntry>>(File.ReadAllText(IndexPath), JsonOptions);
            if (loaded is not null)
            {
                _entries.AddRange(loaded.Where(entry => entry.Id != Guid.Empty));
            }
        }
        catch (JsonException)
        {
            _entries.Clear();
        }
    }

    private void Save()
    {
        var temp = IndexPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_entries, JsonOptions));
        File.Move(temp, IndexPath, overwrite: true);
    }
}
