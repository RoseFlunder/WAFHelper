using System.Globalization;
using System.Resources;

[assembly: NeutralResourcesLanguage("de")]

namespace WafHelper.Core.Localization;

/// <summary>
/// App texts (Strings.resx = Deutsch, Strings.en.resx = English). Switch at runtime with <see cref="SetLanguage"/>.
/// Game wording (positions, skills, …) comes from <see cref="GameTerms"/>.
/// </summary>
public static class Loc
{
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = [("de", "Deutsch"), ("en", "English")];

    private static readonly ResourceManager Resources = new("WafHelper.Core.Localization.Strings", typeof(Loc).Assembly);

    static Loc() => GameTerms.Load("de");

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>"de" or "en".</summary>
    public static string Language => Culture.TwoLetterISOLanguageName;

    public static event Action? LanguageChanged;

    public static void SetLanguage(string code)
    {
        Culture = CultureInfo.GetCultureInfo(code == "en" ? "en-GB" : "de-DE");
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        GameTerms.Load(Language);
        LanguageChanged?.Invoke();
    }

    /// <summary>Default language: German if Windows is German, otherwise English.</summary>
    public static string DefaultLanguage => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";

    public static string T(string key) => Resources.GetString(key, Culture) ?? $"[{key}]";

    public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);
}
