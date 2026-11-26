using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// The lineup set in the game as a <see cref="LineupProposal"/>, so the same tactics, player-type and task advice can
/// be built for it as for a recommendation. Players are placed at the game's own pitch coordinates (live lineup or a
/// team record of the save). With the game's strength tables (<see cref="PlayerEvaluator.GameTables"/>) a starter is
/// rated at his current spot, and a note names everyone losing ≥ 0.1 by standing off the ideal spot of his position.
/// </summary>
public static class InGameLineup
{
    /// <returns>Null when fewer than 11 starters, their coordinates or their records are known.</returns>
    public static LineupProposal? Build(IReadOnlyList<Player> squad, IReadOnlyList<uint> starters,
        IReadOnlyList<(int Across, int Depth)> spots, IEnumerable<uint> bench, PlayerEvaluator evaluator)
    {
        if (starters.Count < 11 || spots.Count < 11) return null;
        var byId = squad.ToDictionary(p => p.Id);
        var starting = new List<SlotAssignment>(11);
        var notes = new List<string>();
        for (var i = 0; i < 11; i++)
        {
            if (!byId.TryGetValue(starters[i], out var player)) return null;
            var (across, depth) = spots[i];
            var position = PitchZones.PositionAt(across, depth);
            // game: depth 0 = own goal; pitch view: Y 0 = opponent's goal
            var slot = new FormationSlot(position, Math.Clamp(across / 1000.0, 0.08, 0.92), Math.Clamp(1 - depth / 1000.0, 0.07, 0.93));
            var rating = evaluator.Rate(player, position);
            // the game's value at the player's exact spot: lower when he stands away from the position's ideal spot.
            // A current value above the position's table value means our zone guess differs from the game's: skip.
            if (evaluator.GameTables?.TryGetValue(player.Id, out var table) == true)
            {
                var loss = table[position] - table.Current;
                if (loss > 0.005)
                {
                    rating = rating.AtSpot(loss);
                    if (loss >= 0.1) notes.Add(Loc.F("Note_Spot", player.LastName, position.Text(), table.Current, table[position]));
                }
            }
            starting.Add(new SlotAssignment(slot, player, rating, PlayerTypeEstimator.Estimate(player)));
        }

        var benchPicks = bench
            .Where(id => byId.ContainsKey(id) && !starters.Take(11).Contains(id))
            .Select(id => byId[id])
            .Select(p => new BenchPick(p, p.MainPosition, evaluator.Rate(p, p.MainPosition), Loc.T("Bench_InGame"), PlayerTypeEstimator.Estimate(p)))
            .ToList();
        var counts = Enum.GetValues<PlayerType>().ToDictionary(t => t, t => starting.Count(a => a.Type == t));
        var formation = new Formation(PitchZones.FormationName(spots.Take(11).Skip(1)), starting.Select(a => a.Slot).ToList());
        return new LineupProposal(formation, starting, benchPicks, starting.Sum(a => a.Rating.Value), counts, notes);
    }
}
