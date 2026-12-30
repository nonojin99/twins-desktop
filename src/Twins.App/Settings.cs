using System.IO;
using System.Text.Json;
using Twins.App.Shell;

namespace Twins.App;

/// <summary>다음에 켤 때도 이어지는 것: 집을 놓은 자리, 집을 치웠는지, 말하기를 껐는지.</summary>
internal sealed record Settings(double? HouseX = null, double? HouseY = null, bool House = true, bool Talk = true)
{
    private static string FilePath => Path.Combine(Log.LocalDataDir, "settings.json");

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.LocalDataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"settings: {ex.Message}");
        }
    }
}
