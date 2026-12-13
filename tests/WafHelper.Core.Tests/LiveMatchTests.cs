using System.Buffers.Binary;
using WafHelper.Core.Live;

namespace WafHelper.Core.Tests;

/// <summary>Match-engine record layout (research/LIVE_MATCH.md) on hand-made windows.</summary>
public class LiveMatchTests
{
    private static readonly uint[] Own = [101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111];
    private static readonly uint[] Opp = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211];
    private static readonly HashSet<uint> OwnIds = [.. Own, 112, 113];

    /// <summary>A window as read from the game; <paramref name="ownHome"/> puts the own eleven first.</summary>
    /// <param name="atA8D4">Value of A+0x8D4, the field next to the score that was wrongly read as away goals.</param>
    private static byte[] Window(bool ownHome, int minute = 45, uint homeGoals = 1, uint awayGoals = 0, uint atA8D4 = 0)
    {
        var w = new byte[LiveMatchLayout.WindowSize];
        void U(int rel, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(w.AsSpan(LiveMatchLayout.WindowBefore + rel), v);
        void F(int rel, float v) => BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(LiveMatchLayout.WindowBefore + rel), v);
        void B(int rel, byte v) => w[LiveMatchLayout.WindowBefore + rel] = v;
        F(0, 108.84f);
        F(4, 71.79f);
        var (home, away) = ownHome ? (Own, Opp) : (Opp, Own);
        for (var i = 0; i < 11; i++)
        {
            U(LiveMatchLayout.HomeElevenOffset + 4 * i, home[i]);
            U(LiveMatchLayout.AwayElevenOffset + 4 * i, away[i]);
        }
        U(LiveMatchLayout.HomeElevenOffset + 44, 500);
        U(LiveMatchLayout.AwayElevenOffset + 44, 500);
        B(LiveMatchLayout.MinuteOffset, (byte)minute);
        B(LiveMatchLayout.MinuteOffset + LiveMatchLayout.AwayBlock, (byte)minute);
        F(LiveMatchLayout.XgOffset, 1.83f);
        F(LiveMatchLayout.XgOffset + LiveMatchLayout.AwayBlock, 0.27f);
        B(LiveMatchLayout.ChancesOffset, 4);
        B(LiveMatchLayout.ChancesOffset + LiveMatchLayout.AwayBlock, 1);
        U(LiveMatchLayout.HomeGoalsOffset, homeGoals);
        U(LiveMatchLayout.AwayGoalsOffset, awayGoals);
        U(0x8D4, atA8D4);
        return w;
    }

    [Fact]
    public void Home_match_reads_own_values_from_the_first_block()
    {
        var m = LiveMatchLayout.Decode(Window(ownHome: true), 0x1000, OwnIds)!;
        Assert.True(m.IsHome);
        Assert.Equal(45, m.Minute);
        Assert.Equal((1, 0), (m.OwnGoals, m.OpponentGoals));
        Assert.Equal(1.83, m.OwnXg, 2);
        Assert.Equal(0.27, m.OpponentXg, 2);
        Assert.Equal((4, 1), (m.OwnChances, m.OpponentChances));
        Assert.False(m.IsFinished);
    }

    [Fact]
    public void Away_match_swaps_the_sides()
    {
        var m = LiveMatchLayout.Decode(Window(ownHome: false, homeGoals: 2, awayGoals: 1), 0x1000, OwnIds)!;
        Assert.False(m.IsHome);
        Assert.Equal((1, 2), (m.OwnGoals, m.OpponentGoals));
        Assert.Equal(0.27, m.OwnXg, 2);
        Assert.Equal((1, 4), (m.OwnChances, m.OpponentChances));
    }

    /// <summary>29.11.2026, home 3:0: A+0x8D4 jumped 0 → 2 after the final whistle, the away goals (A+0x8DC) stayed 0.</summary>
    [Fact]
    public void Home_win_is_not_spoiled_by_the_field_next_to_the_score()
    {
        var m = LiveMatchLayout.Decode(Window(ownHome: true, minute: 92, homeGoals: 3, awayGoals: 0, atA8D4: 2), 0x1000, OwnIds)!;
        Assert.Equal((3, 0), (m.OwnGoals, m.OpponentGoals));
    }

    /// <summary>29.11.2026, away: the own goals rose in A+0x8DC (25., 29., 93.) while A+0x8D4 stayed 0.</summary>
    [Fact]
    public void Away_goals_of_the_own_team_count()
    {
        var m = LiveMatchLayout.Decode(Window(ownHome: false, minute: 93, homeGoals: 1, awayGoals: 3, atA8D4: 0), 0x1000, OwnIds)!;
        Assert.Equal((3, 1), (m.OwnGoals, m.OpponentGoals));
    }

    [Fact]
    public void Other_records_are_rejected()
    {
        var foreign = Window(ownHome: true);
        Assert.Null(LiveMatchLayout.Decode(foreign, 0x1000, new HashSet<uint> { 999 })); // not our team
        var noMarker = Window(ownHome: true);
        noMarker[LiveMatchLayout.WindowBefore + LiveMatchLayout.HomeElevenOffset + 44] = 0;
        Assert.Null(LiveMatchLayout.Decode(noMarker, 0x1000, OwnIds));
        Assert.Null(LiveMatchLayout.Decode(Window(ownHome: true, minute: 0), 0x1000, OwnIds)); // no match running
        Assert.True(LiveMatchLayout.Decode(Window(ownHome: true, minute: 91), 0x1000, OwnIds)!.IsFinished);
    }

    /// <summary>
    /// Real windows dumped from the game (research): set WAF_MATCH_SNAPS to a folder with t0…t4_match.bin (1:0 against
    /// Mainz) and e77_match.bin (2:1 against Essen), each read from A − 0x1000. Skipped otherwise – the dumps are not
    /// part of the repository.
    /// </summary>
    [Fact]
    public void Decodes_dumped_match_records()
    {
        var dir = Environment.GetEnvironmentVariable("WAF_MATCH_SNAPS");
        if (dir is null || !File.Exists(Path.Combine(dir, "t0_match.bin"))) return;
        uint[] eleven = [39353, 43104, 39345, 42660, 39341, 37620, 39346, 39362, 39350, 38382, 41177];
        var own = eleven.ToHashSet();
        var expected = new (string File, int Minute, int Own, int Opp, double Xg, int Chances)[]
        {
            ("t0", 1, 0, 0, 0.24, 1), ("t1", 19, 0, 0, 0.80, 2), ("t2", 22, 1, 0, 1.30, 3), ("t3", 45, 1, 0, 1.83, 4),
            ("t4", 91, 1, 0, 2.86, 7), ("e77", 77, 2, 1, 3.38, 8),
        };
        for (var t = 0; t < expected.Length; t++)
        {
            var dump = File.ReadAllBytes(Path.Combine(dir, $"{expected[t].File}_match.bin"));
            var window = dump.AsSpan(0x1000 - LiveMatchLayout.WindowBefore, LiveMatchLayout.WindowSize).ToArray();
            var m = LiveMatchLayout.Decode(window, 0, own)!;
            Assert.True(m.IsHome);
            Assert.Equal(expected[t].Minute, m.Minute);
            Assert.Equal((expected[t].Own, expected[t].Opp), (m.OwnGoals, m.OpponentGoals));
            Assert.Equal(expected[t].Xg, m.OwnXg, 2);
            Assert.Equal(expected[t].Chances, m.OwnChances);
        }
    }
}
