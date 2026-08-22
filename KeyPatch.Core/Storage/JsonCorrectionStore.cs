using System.Text.Json;

using KeyPatch.Core.Models;

namespace KeyPatch.Core.Storage;

public sealed class JsonCorrectionStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;

    public JsonCorrectionStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public bool Exists => File.Exists(_filePath);

    public List<CorrectionEntry>? Load()
    {
        string json = File.ReadAllText(_filePath);
        return JsonSerializer.Deserialize<List<CorrectionEntry>>(json);
    }

    public void Save(IEnumerable<CorrectionEntry> corrections)
    {
        ArgumentNullException.ThrowIfNull(corrections);

        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(
            corrections,
            SerializerOptions);

        File.WriteAllText(_filePath, json);
    }
}
