using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Club roster, market values and all contracts from the fixture save.</summary>
public class ClubRosterTests(ITestOutputHelper output)
{
    [Fact]
    public void Roster_holds_the_own_teams()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        Assert.False(s.Roster.IsEmpty);
        output.WriteLine($"roster {s.Roster.ByPlayer.Count} players");
        foreach (var team in Enum.GetValues<SquadTeam>())
        {
            var ids = s.Roster.Members(s.OwnClub, team).ToList();
            output.WriteLine($"{team}: " + string.Join(", ", ids.Select(id => $"{s.Players[id].ShortName} ({s.Players[id].Age(today)})")));
        }
        // the first team in the roster is the squad
        Assert.Equal(s.Squad.Select(p => p.Id).Order(), s.Roster.Members(s.OwnClub, SquadTeam.First).Order());
        Assert.InRange(s.Roster.ByPlayer.Count, 80_000, 86_000);
        Assert.Contains(430506u, s.Roster.Members(s.OwnClub, SquadTeam.Second)); // Krasser
    }

    [Fact]
    public void Market_values_and_contracts_for_everyone()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        output.WriteLine($"market values {s.MarketValues.Count}, contracts {s.AllContracts.Count}, current {s.AllContracts.Count(c => c.Value.Contract.End >= today)}");
        foreach (var p in s.Squad) output.WriteLine($"{p.ShortName,-22} {s.MarketValues.GetValueOrDefault(p.Id)}");
        Assert.InRange(s.MarketValues.Count, 70_000, 86_000);
        Assert.Equal((2027, 1_300_000d), s.MarketValues[42660]); // Tölle: 1.3 Mio, as in the game's squad list
        Assert.True(s.AllContracts.Count > 40_000);
        Assert.Equal(170_000d, s.AllContracts[39350].Contract.Salary); // Božić
        Assert.Equal(22u, s.AllContracts[39350].Club);
    }
}

/// <summary>Country and league of the teams (team record +12, +368).</summary>
public class TeamDirectoryTests(ITestOutputHelper output)
{
    [Fact]
    public void Oldenburg_plays_in_the_third_german_league()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var teams = TeamDirectory.Read(SaveGameReader.Decompress(File.ReadAllBytes(Fixtures.Oldenburg)), s.OwnTeam);
        output.WriteLine($"{teams.Count} teams in {sw.ElapsedMilliseconds} ms (incl. decompression)");
        Assert.Equal(new TeamInfo(43, 0x2B000002), s.TeamOf(22));
        Assert.Equal(new TeamInfo(43, 0x2B000002), s.TeamOf(4, SquadTeam.Second)); // Preussen Dortmund 2
        // every opponent in the schedule's league matches plays in the same league
        var league = s.Fixtures.Where(f => f.Opponent(s.OwnTeam) >> 24 <= 1)
            .Select(f => s.Teams.GetValueOrDefault(f.Opponent(s.OwnTeam))?.League).ToList();
        Assert.True(league.Count(l => l == 0x2B000002) >= 19, $"{league.Count(l => l == 0x2B000002)}");
        Assert.InRange(s.Teams.Values.Count(t => t.League >> 24 == 43 && t.League != 0), 120, 200);
    }
}
