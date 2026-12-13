using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenKey.Windows.Core.Policy;

public sealed class PolicyStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;

    public PolicyStore(string? path = null)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScreenKey Windows");
        Directory.CreateDirectory(dir);
        _path = path ?? Path.Combine(dir, "policy.json");
    }

    public string FilePath => _path;

    public LockPolicy Load()
    {
        if (!File.Exists(_path))
            return new LockPolicy();
        var json = File.ReadAllText(_path);
        return JsonSerializer.Deserialize<LockPolicy>(json, JsonOptions) ?? new LockPolicy();
    }

    public void Save(LockPolicy policy)
    {
        var json = JsonSerializer.Serialize(policy, JsonOptions);
        File.WriteAllText(_path, json);
    }
}
