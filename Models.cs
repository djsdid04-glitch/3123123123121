using System.IO;
using System.Text.Json;

namespace GlassDeskWidget;

public sealed class WidgetSettings
{
    public string CityName { get; set; } = "Истра";
    public double Latitude { get; set; } = 55.9142;
    public double Longitude { get; set; } = 36.8603;
    public bool EnableWeather { get; set; } = true;
    public bool EnableLyrics { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public bool PreferPlayingSession { get; set; } = true;
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public string PositionPreset { get; set; } = "right";
    public int WeatherRefreshMinutes { get; set; } = 20;
}

public static class SettingsStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassDeskWidget");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static WidgetSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    public static void Save(WidgetSettings settings)
    {
        Directory.CreateDirectory(Folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, FilePath, true);
    }
}
