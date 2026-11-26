namespace WafHelper.Core.Tests;

/// <summary>
/// Frozen save games used by the integration tests. They live in tests/Fixtures and are not committed
/// (size, personal data). Tests that need a fixture return early when it is missing.
/// </summary>
internal static class Fixtures
{
    private static string Dir([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Fixtures"));

    /// <summary>Oldenburg, season 2027, saved 24.11.2026 20:53 — matches the in-game screenshots of that evening.</summary>
    public static string Oldenburg => Path.Combine(Dir(), "Oldenburg2_2026-11-24.bin");

    /// <summary>
    /// <see cref="Oldenburg"/>, decoded once per test run and shared by all tests (a load takes ~8 s in Debug).
    /// Null when the fixture is missing. Tests must not modify it (use copies such as <c>WithSatisfaction</c>).
    /// </summary>
    public static readonly Lazy<WafHelper.Core.Save.SaveGame?> OldenburgSave =
        new(() => File.Exists(Oldenburg) ? WafHelper.Core.Save.SaveGameReader.Load(Oldenburg) : null);

    /// <summary>
    /// The game's own per-position strength table (live memory, 26.11.2026) of Oldenburg and Preussen Dortmund 2:
    /// player id; value at the current spot; 14 values TW LAV RAV IV LI DM LM RM ZM OM LA RA HS ST. Committed (numbers only).
    /// </summary>
    public static string StrengthTables => Path.Combine(Dir(), "strength_tables_2026-11-26.csv");
}
