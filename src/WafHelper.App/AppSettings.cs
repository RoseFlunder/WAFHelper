using System.Text.Json;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;

namespace WafHelper.App;

/// <summary>User settings, stored in %APPDATA%\WafHelper\settings.json.</summary>
public sealed class AppSettings
{
    public string Language { get; set; } = Loc.DefaultLanguage;
    public bool AutoRefresh { get; set; } = true;
    public bool AlwaysOnTop { get; set; }
    /// <summary>Read form, fitness and lineup from the running game.</summary>
    public bool LiveMode { get; set; } = true;
    /// <summary>Optional override; default is the game's save folder under "Saved Games".</summary>
    public string? SaveFolder { get; set; }
    /// <summary>Optional override; default is detected from Steam.</summary>
    public string? GameFolder { get; set; }
    /// <summary>How readily the recommendation lets unhappy players start (Aus / Ausgewogen / Viel Rotation).</summary>
    public RotationMode Rotation { get; set; } = RotationMode.Balanced;
    /// <summary>Kaderplaner: transfer budget (€); null = default.</summary>
    public double? PlannerBudget { get; set; }
    /// <summary>Kaderplaner: highest salary per year for new players (€); null = the squad's highest salary.</summary>
    public double? PlannerMaxSalary { get; set; }
    /// <summary>Kaderplaner: the manager's languages (game language IDs, 1 Deutsch, 2 Englisch, 4 Französisch); null = Deutsch.</summary>
    public List<int>? CoachLanguages { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WafHelper", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (IOException)
        {
            // settings are a convenience; never crash because of them
        }
    }
}
