namespace WafHelper.Core.Model;

/// <summary>
/// The game's own strength of a player on every position, as kept by the running game for the lineup screen
/// (live memory, see research/SAVEFORMAT.md "Strength cache"). Values at the ideal spot of each position;
/// without form, fitness and satisfaction.
/// </summary>
/// <param name="Current">Strength at the player's current spot on the lineup pitch (what the game shows).</param>
/// <param name="ByPosition">14 values in the order of <see cref="Order"/>.</param>
public sealed record PositionStrengthTable(double Current, IReadOnlyList<double> ByPosition)
{
    /// <summary>Order of the 14 values in the game's table.</summary>
    public static readonly Position[] Order =
    [
        Position.TW, Position.LAV, Position.RAV, Position.IV, Position.LI, Position.DM, Position.LM,
        Position.RM, Position.ZM, Position.OM, Position.LA, Position.RA, Position.HS, Position.ST,
    ];

    public double this[Position p] => Array.IndexOf(Order, p) is var i and >= 0 ? ByPosition[i] : 0;
}
