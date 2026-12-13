using WafHelper.Core.Live;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

public sealed class FitnessLogTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"fitness-log-{Guid.NewGuid():N}.csv");
    private const uint Club = 77;
    private static readonly DateOnly Saturday = new(2028, 4, 29);

    public void Dispose()
    {
        if (File.Exists(_file)) File.Delete(_file);
    }

    private static Player P(uint id, int[] parts, int condition = 95) => new()
    {
        Id = id, FirstName = "A", LastName = "L" + id, MainPosition = Position.ZM, Condition = condition,
        Freshness = 100 - parts.Sum(), FatigueParts = parts, FatigueFlags = 96, Form = 8,
    };

    private static readonly int[] Rested = [0, 0, 0, 0, 0, 0, 0];
    private static readonly int[] Played = [0, 0, 0, 0, 0, 30, 0];

    [Fact]
    public void Logs_everyone_once_then_only_changes()
    {
        var log = new FitnessLog(_file);
        var squad = new[] { P(1, Rested), P(2, Rested) };
        Assert.Equal(2, log.Record(Saturday, Club, squad, [1], []));
        Assert.Equal(0, log.Record(Saturday, Club, squad, [1], []));      // same state: nothing new

        squad[0] = P(1, Played);                                            // after the match
        Assert.Equal(1, log.Record(Saturday, Club, squad, [1], [new Fixture(Saturday, Club, 5, 0, 0, 0)]));

        var lines = File.ReadAllLines(_file);
        Assert.Equal(FitnessLog.Header, lines[0]);
        Assert.Equal(4, lines.Length);
        var last = lines[3].Split(';');
        Assert.Equal("2028-04-29", last[0]);
        Assert.Equal("Sa", last[1]);
        Assert.Equal("XI", last[7]);
        Assert.Equal("1", last[8]);                                          // match day
        Assert.Equal("70", last[10]);                                        // Frische
        Assert.Equal("30", last[16]);                                        // byte 47
    }

    [Fact]
    public void A_restart_continues_without_duplicates()
    {
        var squad = new[] { P(1, Played), P(2, Rested) };
        new FitnessLog(_file).Record(Saturday, Club, squad, [], []);

        var reopened = new FitnessLog(_file);
        reopened.Open();
        Assert.Equal(2, reopened.Rows);
        Assert.Equal(Saturday, reopened.FirstDate);
        Assert.Equal(0, reopened.Record(Saturday.AddDays(1), Club, squad, [], []));
        Assert.Equal(1, reopened.Record(Saturday.AddDays(1), Club, [P(1, [0, 0, 0, 0, 0, 15, 0])], [], []));
        Assert.Equal(3, reopened.Rows);
    }

    [Fact]
    public void Freshness_is_the_sum_of_the_seven_parts_in_the_save()
    {
        if (Fixtures.OldenburgSave.Value is not { } save) return; // Spielstand nicht vorhanden
        Assert.All(save.Squad, p =>
        {
            Assert.Equal(7, p.FatigueParts.Count);
            Assert.Equal(100 - p.Freshness, p.FatigueParts.Sum());
        });
    }
}
