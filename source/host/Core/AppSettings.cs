using System.IO;
using System.Text.Json;

namespace NandoPro.Core;

/// <summary>
/// Application settings. The Qt build kept them in QSettings; here they live in a
/// small JSON file below %APPDATA%\NANDO so that they survive updates of the tool.
/// </summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string PortName { get; set; } = "COM1";

    public bool SkipBadBlocks { get; set; } = true;

    public bool IncludeSpareArea { get; set; }

    public bool EnableHwEcc { get; set; }

    public bool EnableAlert { get; set; } = true;

    public string WorkFilePath { get; set; } = string.Empty;

    private static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NANDO");

    private static string ConfigFile => Path.Combine(ConfigDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigFile))
            {
                var json = File.ReadAllText(ConfigFile);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings is not null)
                {
                    return settings;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A broken settings file must never prevent the tool from starting.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(ConfigFile, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Saving is best effort.
        }
    }
}
