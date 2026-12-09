using System.Text.Json;

namespace PzMapWizard.Core.Wizard;

/// <summary>Folders the wizard remembers between runs.</summary>
public sealed class WizardSettings
{
    public string? GameFolder { get; set; }
    public string? ToolsFolder { get; set; }
    public string? TilesFolder { get; set; }
    public string? ProjectsFolder { get; set; }
    public string? ReverseMapperFolder { get; set; }

    /// <summary>Whether to ask GitHub for a newer version at start-up.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>A newer version the user chose not to hear about again, like "1.1.0".</summary>
    public string? SkippedVersion { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PzMapWizard", "settings.json");

    public static WizardSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<WizardSettings>(File.ReadAllText(path)) ?? new WizardSettings();
        }
        catch (JsonException)
        {
            // A damaged file just means starting fresh.
        }
        return new WizardSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
