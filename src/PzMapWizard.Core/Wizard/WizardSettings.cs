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
