using WafHelper.Core.Games;

namespace WafHelper.Core.Save;

public sealed record SaveFileInfo(string Path, string Name, DateTime LastWrite, long Size)
{
    public string Display => $"{Name}  ({LastWrite:dd.MM. HH:mm})";
}

/// <summary>Knows where the game keeps its save games.</summary>
public static class SaveGameLocator
{
    /// <summary>Save folder of the newest installed release (falls back to the default release's folder).</summary>
    public static string DefaultSaveFolder =>
        (GameEditions.WithSaveFolder().FirstOrDefault() ?? GameEditions.Default).DefaultSaveFolder;

    public static IReadOnlyList<SaveFileInfo> List(string? folder = null)
    {
        var dir = new DirectoryInfo(folder ?? DefaultSaveFolder);
        if (!dir.Exists) return [];
        return dir.EnumerateFiles("*.bin")
            .Where(f => f.Length > 1_000_000)
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new SaveFileInfo(f.FullName, System.IO.Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime, f.Length))
            .ToList();
    }
}
