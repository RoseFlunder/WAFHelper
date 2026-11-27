using WafHelper.Core.Localization;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

/// <summary>A league: country, number within the country (0 = top), tier and average club strength.</summary>
public sealed record League(uint Key, int Country, int Number, int Tier, double Strength, int Clubs);

/// <summary>
/// The leagues of the save with a tier per country. League numbers are not tiers: Germany's five Regionalligen are
/// numbers 3–7 (all ≈ 6.0 against 7.2 for the 3. Liga). A league starts a new tier when its clubs are clearly weaker
/// (by more than <see cref="TierGap"/>) than the strongest league of the tier above.
/// </summary>
public sealed class LeagueTable
{
    public const double TierGap = 0.4;

    private readonly Dictionary<uint, League> _leagues;

    private LeagueTable(Dictionary<uint, League> leagues) => _leagues = leagues;

    public IReadOnlyCollection<League> All => _leagues.Values;

    public League? Of(uint key) => _leagues.GetValueOrDefault(key);

    /// <param name="clubStrength">Average level of each club's best players (see <see cref="SquadPlanner"/>).</param>
    public static LeagueTable Build(SaveGame save, IReadOnlyDictionary<int, (double Strength, double CoreLevel)> clubStrength)
    {
        var members = new Dictionary<uint, List<double>>();
        foreach (var (team, info) in save.Teams)
        {
            if (info.League == 0 || team >> 24 != 0 || !clubStrength.TryGetValue((int)(team & 0xFFFFFF), out var s)) continue;
            if (!members.TryGetValue(info.League, out var list)) members[info.League] = list = [];
            list.Add(s.Strength);
        }
        var result = new Dictionary<uint, League>();
        foreach (var country in members.Keys.GroupBy(k => (int)(k >> 24)))
        {
            var tier = 0;
            var tierStrength = double.MaxValue;
            foreach (var key in country.OrderBy(k => k & 0xFFFFFF))
            {
                var strength = members[key].Average();
                if (tier == 0 || strength < tierStrength - TierGap) { tier++; tierStrength = strength; }
                result[key] = new League(key, country.Key, (int)(key & 0xFFFFFF), tier, strength, members[key].Count);
            }
        }
        return new LeagueTable(result);
    }

    /// <summary>"Deutschland · 4. Liga (Ø 6,0)".</summary>
    public string? Describe(uint key) =>
        Of(key) is { } l ? Loc.F("League_Line", GameTerms.Country(l.Country), l.Tier, l.Strength) : null;
}
