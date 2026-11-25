namespace WafHelper.Core.Games;

/// <summary>
/// Everything that differs between releases of "We Are Football" (2024, later 2027, …): process and folder
/// names, version-specific memory addresses and facts about the shipped start database. Each release builds on
/// the previous one, so the data formats (<c>RecordLayout</c>, <c>TeamSheet</c>, <c>FixtureReader</c>) are shared;
/// when a newer release changes one of them, branch on <c>SaveGame.Edition</c> /
/// <c>SaveGame.FormatVersion</c> in that reader.
/// </summary>
/// <param name="Id">Short id, also used in settings ("waf2024").</param>
/// <param name="Name">Display name.</param>
/// <param name="ProcessName">Game process (without ".exe") for live reading.</param>
/// <param name="SteamFolder">Folder below <c>steamapps\common</c>.</param>
/// <param name="SaveFolderName">Folder below <c>Saved Games\We Are Football</c>.</param>
/// <param name="GameDateModuleOffset">
/// Address of the global "today" (u32 Julian day) relative to the main module; depends on the exact game build,
/// null when unknown (the date is then estimated). Find a new one with <c>GameDateProbe</c>.
/// </param>
/// <param name="ClubNames">Club IDs of the start database that have no entry in the save's name list.</param>
public sealed record GameEdition(
    string Id,
    string Name,
    string ProcessName,
    string SteamFolder,
    string SaveFolderName,
    ulong? GameDateModuleOffset,
    ClubNameGaps ClubNames)
{
    /// <summary><c>%USERPROFILE%\Saved Games\We Are Football\&lt;SaveFolderName&gt;</c>.</summary>
    public string DefaultSaveFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Saved Games", "We Are Football", SaveFolderName);

    public override string ToString() => Name;
}

/// <summary>
/// Club IDs without a name entry in the save's name list (filler clubs of the start database). They are only
/// applied when the list has exactly <see cref="NamedClubCount"/> club names, i.e. the same database.
/// </summary>
public sealed record ClubNameGaps(int NamedClubCount, IReadOnlyList<int> UnnamedClubIds)
{
    public static ClubNameGaps None { get; } = new(-1, []);
}

/// <summary>The supported releases, newest first.</summary>
public static class GameEditions
{
    public static GameEdition Waf2024 { get; } = new(
        Id: "waf2024",
        Name: "We Are Football 2024",
        ProcessName: "waf2024",
        SteamFolder: "WeAreFootball2024",
        SaveFolderName: "saves_waf2024",
        GameDateModuleOffset: 0x16FB124,
        ClubNames: new ClubNameGaps(1759, [375, 982, 1057, 1058, 1137, 1161, 1169, 1273]));

    // Adding a release: create its GameEdition (process/folder names, ClubNameGaps = None until verified,
    // GameDateModuleOffset = null until found) and put it first in All.

    /// <summary>All supported releases, newest first.</summary>
    public static IReadOnlyList<GameEdition> All { get; } = [Waf2024];

    /// <summary>Used when nothing else identifies the release (e.g. a save copied out of its folder): the oldest one.</summary>
    public static GameEdition Default => All[^1];

    public static GameEdition? ById(string? id) =>
        All.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Release whose save folder contains <paramref name="path"/> (e.g. ".../saves_waf2024/x.bin").</summary>
    public static GameEdition? FromSavePath(string path)
    {
        var parts = Path.GetFullPath(path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return All.FirstOrDefault(e => parts.Contains(e.SaveFolderName, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Releases with an existing save folder, newest first (the first one is the natural default).</summary>
    public static IReadOnlyList<GameEdition> WithSaveFolder() =>
        All.Where(e => Directory.Exists(e.DefaultSaveFolder)).ToList();
}
