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
}
