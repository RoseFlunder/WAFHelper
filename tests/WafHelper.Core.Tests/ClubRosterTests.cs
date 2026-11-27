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
