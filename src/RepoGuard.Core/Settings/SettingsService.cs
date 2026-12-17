using System.Text.Json;

namespace RepoGuard.Core.Settings;

public interface ISettingsService
{
    AppSettings Current { get; }
    void Save();
}

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public SettingsService(string? rootFolder = null)
    {
        var root = rootFolder ?? AppPaths.Root;
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "settings.json");
        Current = Load();
    }

    public AppSettings Current { get; }

    public void Save()
    {
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
        File.Move(tmp, _path, overwrite: true);
    }

    private AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }
}
