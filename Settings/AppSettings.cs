using System.IO;
using System.Text.Json;

namespace WinArcherPet.Settings;

public sealed class AppSettings
{
    public string CharacterId { get; set; } = "indian_archer";
    public bool ShootOnClick { get; set; } = true;
    public bool RandomShooting { get; set; } = true;
    public bool SoundEnabled { get; set; } = false;
    public string Frequency { get; set; } = "Normal";
    public string SizePreset { get; set; } = "Medium";
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinArcherPet");

    public static string SettingsPath =>
        Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults if file is missing or unreadable.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            string json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore persistence failures so desktop pet keeps working.
        }
    }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(CharacterId))
        {
            CharacterId = "indian_archer";
        }

        if (Frequency is not ("Calm" or "Normal" or "Frequent"))
        {
            Frequency = "Normal";
        }

        if (SizePreset is not ("Small" or "Medium" or "Large"))
        {
            SizePreset = "Medium";
        }
    }

    public double GetTargetHeightDips() => SizePreset switch
    {
        "Small" => 75.0,
        "Large" => 128.0,
        _ => 96.0
    };

    public (double MinSeconds, double MaxSeconds) GetRandomShotIntervalRange() => Frequency switch
    {
        "Calm" => (10.0, 22.0),
        "Frequent" => (1.5, 5.0),
        _ => (4.0, 12.0)
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static AppSettings FromJson(string json)
    {
        var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        parsed.Normalize();
        return parsed;
    }
}
