using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

/// <summary>
/// Club names and the match schedule, checked against the in-game schedules (matchday 5, 18.09.2027)
/// of the 1., 2. and 3. Liga and the Regionalligen West and Nord.
/// </summary>
public class FixtureTests
{
    private static readonly Lazy<SaveGame?> Save =
        new(() => File.Exists(Fixtures.Oldenburg) ? SaveGameReader.Load(Fixtures.Oldenburg) : null);

    private const uint Second = 1u << 24;

    [Theory]
    [InlineData(22u, "Oldenburg")]
    [InlineData(4u | Second, "Preussen Dortmund 2")]
    [InlineData(2u | Second, "Bavaria München 2")]
    [InlineData(16u | Second, "Mainz 2")]
    [InlineData(43u, "Saarbrücken")]
    [InlineData(145u, "Osnabrück")]
    [InlineData(148u, "München Giesing")]    // 2. Liga, last club before the first unnamed ID
    [InlineData(302u, "Veronika Köln")]
    [InlineData(579u, "Elversberg")]         // 2. Liga, after the gap at 375
    [InlineData(580u, "Ulm")]
    [InlineData(591u, "R. Essen")]
    [InlineData(592u, "Rödinghausen")]
    [InlineData(594u, "Verl")]
    [InlineData(603u, "Illertissen")]
    [InlineData(691u, "Ahlen")]
    [InlineData(699u, "Ottensen")]
    [InlineData(776u, "Bocholt")]
    [InlineData(1126u, "Pipinsried")]        // Regionalliga Bayern, after the gaps at 982/1057/1058
    [InlineData(1352u, "Bremer TSG")]        // Regionalliga Nord, after all 8 gaps
    [InlineData(1357u, "Greifswald")]
    [InlineData(1766u, "Hohkeppel")]
    [InlineData(1767u, "T. Dortmund")]
    public void Team_names_match_the_game(uint team, string name)
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        Assert.Equal(name, Save.Value.Clubs.TeamName(team));
    }

    [Fact]
    public void Finds_own_club_and_next_opponent()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var s = Save.Value;
        Assert.Equal(22u, s.OwnTeam);
        Assert.Equal("Oldenburg", s.ClubName);

        var next = s.NextMatch(new DateOnly(2027, 9, 6));
        Assert.NotNull(next);
        Assert.Equal(new DateOnly(2027, 9, 18), next.Date);
        Assert.Equal("Preussen Dortmund 2", s.Clubs.TeamName(next.Opponent(s.OwnTeam)));
        Assert.False(next.IsHome(s.OwnTeam));
        Assert.Equal(5, next.Matchday);
    }

    [Fact]
    public void Season_schedule_has_home_and_away_rounds()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var s = Save.Value;
        string Opp(Fixture f) => s.Clubs.TeamName(f.Opponent(s.OwnTeam));
        var league = s.Fixtures.Where(f => f.Date >= new DateOnly(2027, 9, 18)).ToList();
        Assert.Contains(league, f => f.Date == new DateOnly(2027, 9, 25) && Opp(f) == "Saarbrücken" && f.IsHome(s.OwnTeam));
        Assert.Contains(league, f => f.Date == new DateOnly(2027, 10, 2) && Opp(f) == "Ulm" && !f.IsHome(s.OwnTeam));
        Assert.Contains(league, f => f.Date == new DateOnly(2028, 2, 19) && Opp(f) == "Preussen Dortmund 2" && f.IsHome(s.OwnTeam));
    }
}
