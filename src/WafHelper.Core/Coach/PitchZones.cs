using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// Maps a spot on the game's lineup pitch to a position. Coordinates as stored by the game:
/// across 0 = left touchline … 1000 = right, depth 0 = own goal line … 1000 = opponent's goal line.
/// Zone borders are approximations of the game's position areas.
/// </summary>
public static class PitchZones
{
    public static Position PositionAt(int across, int depth)
    {
        var wideLeft = across < 260;
        var wideRight = across > 740;

        if (depth < 100) return Position.TW;
        if (depth < 330)
        {
            if (wideLeft) return Position.LAV;
            if (wideRight) return Position.RAV;
            return depth < 170 ? Position.LI : Position.IV;
        }
        if (depth < 780)
        {
            if (wideLeft) return Position.LM;
            if (wideRight) return Position.RM;
            // the game shows central players at depth 700 as HS, at 691 still as OM (Ilić, strength cache 26.11.2026)
            if (depth >= 695) return Position.HS;
            return depth switch
            {
                < 460 => Position.DM,
                < 620 => Position.ZM,
                _ => Position.OM,
            };
        }
        if (across < 300) return Position.LA;
        if (across > 700) return Position.RA;
        return depth < 830 ? Position.HS : Position.ST;
    }

    /// <summary>
    /// Formation label by counting outfield players per zone band (defence, defensive midfield, midfield,
    /// attacking midfield, attack), e.g. "4-1-3-1-1". Empty bands are skipped.
    /// </summary>
    public static string FormationName(IEnumerable<(int Across, int Depth)> starters)
    {
        int[] borders = [330, 460, 620, 780];
        var bands = new int[borders.Length + 1];
        foreach (var (_, depth) in starters)
        {
            if (depth < 100) continue; // goalkeeper
            var band = 0;
            while (band < borders.Length && depth >= borders[band]) band++;
            bands[band]++;
        }
        var lines = bands.Where(c => c > 0).ToList();
        return lines.Count == 0 ? "?" : string.Join('-', lines);
    }
}
