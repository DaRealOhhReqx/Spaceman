using System.IO;
using System.Text.Json;

namespace Spaceman.Wpf.Services;

public sealed class AppSettings
{
    private static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spaceman", "settings.json");

    public string Language { get; set; } = "de";
    public string? LastPath { get; set; }

    /// <summary>Remembers the "read owners" checkbox. Passwords are never saved.</summary>
    public bool ReadOwners { get; set; }

    /// <summary>Remembers the "fast scan (MFT)" checkbox.</summary>
    public bool UseMft { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
        }
        catch (Exception)
        {
            // Broken settings must never prevent the app from starting.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Settings are a convenience; ignore write problems.
        }
    }
}
