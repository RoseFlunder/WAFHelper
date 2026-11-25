using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.App.ViewModels;

/// <summary>A player of the opponent's expected lineup.</summary>
public sealed partial class OpponentPlayerViewModel(Player player, Position position, PositionRating rating, Action<Player> select)
{
    public string PositionText => position.Text();
    public string Name => player.Name;
    public string Detail => $"{player.MainPosition.Text()} · {Loc.T("Ui_ColLevel")} {player.Level} · {Loc.T("Ui_ColForm")} {player.Form} · {Loc.T("Ui_ColFit")} {player.Fitness}";
    public string ValueText => rating.Value.ToString("0.0", Loc.Culture);
    public IBrush ValueBrush => rating.Value >= 6.5 ? Palette.Bad : rating.Value >= 5.5 ? Palette.Ok : Palette.Good;
    public IBrush TypeBrush => Palette.ForType(PlayerTypeEstimator.Estimate(player));
    public string TypeGlyph => Palette.GlyphForType(PlayerTypeEstimator.Estimate(player));

    [RelayCommand]
    private void Select() => select(player);
}

/// <summary>Everything the "Gegner" tab shows about the next opponent.</summary>
public sealed class OpponentViewModel
{
    private const double NoteThreshold = 0.4;

    public bool HasOpponent { get; }
    public string Title { get; } = "";
    public string Subtitle { get; } = "";
    public string LineupHeader { get; } = "";
    public string PhilosophyText { get; } = "";
    public bool HasTactics { get; }
    public IReadOnlyList<OpponentPlayerViewModel> Lineup { get; } = [];
    public IReadOnlyList<BarViewModel> Comparison { get; } = [];
    public IReadOnlyList<BarViewModel> Tactics { get; } = [];
    public IReadOnlyList<string> Notes { get; } = [];

    public static OpponentViewModel Empty { get; } = new();

    private OpponentViewModel() { }

    public OpponentViewModel(SaveGame save, DateOnly today, PlayerEvaluator evaluator, LineupProposal? own, Action<Player> select)
    {
        if (save.NextMatch(today) is not { } match) return;
        var team = match.Opponent(save.OwnTeam);
        HasOpponent = true;
        Title = save.Clubs.TeamName(team);
        Subtitle = Loc.F("Opp_Sub", match.Date, Loc.T(match.IsHome(save.OwnTeam) ? "Opp_Home" : "Opp_Away"), match.Matchday);
        if (!save.TeamSheets.TryGetValue(team, out var sheet)) return;

        // expected lineup at the game's own pitch positions
        var lineup = new List<(Position Pos, Player Player, PositionRating Rating)>();
        for (var i = 0; i < sheet.Lineup.Count && i < sheet.LineupPositions.Count; i++)
        {
            if (!save.Players.TryGetValue(sheet.Lineup[i], out var p)) continue;
            var (across, depth) = sheet.LineupPositions[i];
            var pos = PitchZones.PositionAt(across, depth);
            lineup.Add((pos, p, evaluator.Rate(p, pos)));
        }
        Lineup = lineup.OrderBy(x => x.Pos).Select(x => new OpponentPlayerViewModel(x.Player, x.Pos, x.Rating, select)).ToList();
        var oppAvg = lineup.Count > 0 ? lineup.Average(x => x.Rating.Value) : 0;
        LineupHeader = Loc.F("Opp_Lineup", PitchZones.FormationName(sheet.LineupPositions.Skip(1)), oppAvg);

        var notes = new List<string>();
        if (own is not null && lineup.Count == 11)
            Comparison = Compare(own, lineup, oppAvg, notes);

        if (sheet.Tactics is { } t)
        {
            HasTactics = true;
            PhilosophyText = Loc.F("Opp_Philosophy", GameTerms.Philosophy(t.Philosophy), t.PhilosophyLevel);
            Tactics =
            [
                Bar("Tac_Pressing", t.Pressing), Bar("Tac_CounterPressing", t.CounterPressing), Bar("Tac_Counter", t.Counter),
                Bar("Tac_Crosses", t.Crosses), Bar("Tac_LowCrosses", t.LowCrosses),
                Bar("Tac_Centre", t.AttacksCentre), Bar("Tac_Wide", t.AttacksWide),
                Bar("Tac_Offside", t.OffsideTrap), Bar("Tac_LongShots", t.LongShots), Bar("Tac_Dribbling", t.Dribbling),
                Bar("Tac_FreeKicks", t.FreeKicks),
            ];
            if (t.Pressing >= 75 || t.CounterPressing >= 80) notes.Add(Loc.F("Opp_NotePress", t.Pressing, t.CounterPressing));
            if (t.Counter >= 70) notes.Add(Loc.F("Opp_NoteCounter", t.Counter));
            if (Math.Max(t.Crosses, t.LowCrosses) >= 75) notes.Add(Loc.F("Opp_NoteCrosses", Math.Max(t.Crosses, t.LowCrosses)));
            if (t.OffsideTrap >= 70) notes.Add(Loc.F("Opp_NoteOffside", t.OffsideTrap));
        }
        Notes = notes;
    }

    /// <summary>Own recommended XI against the opponent's expected XI: attack vs defence, midfield vs midfield, defence vs attack.</summary>
    private static List<BarViewModel> Compare(LineupProposal own, List<(Position Pos, Player Player, PositionRating Rating)> opp,
        double oppAvg, List<string> notes)
    {
        double Avg(IEnumerable<double> v) => v.DefaultIfEmpty(0).Average();
        double OwnLine(Line l) => Avg(own.StartingEleven.Where(a => a.Slot.Position.LineOf() == l).Select(a => a.Rating.Value));
        double OppLine(Line l) => Avg(opp.Where(x => x.Pos.LineOf() == l).Select(x => x.Rating.Value));

        var ownAvg = own.StartingEleven.Average(a => a.Rating.Value);
        if (ownAvg - oppAvg >= 0.3) notes.Add(Loc.F("Opp_NoteWeaker", ownAvg, oppAvg));
        else if (oppAvg - ownAvg >= 0.3) notes.Add(Loc.F("Opp_NoteStronger", oppAvg, ownAvg));

        var bars = new List<BarViewModel> { Duel(Loc.T("Opp_Cmp_Total"), ownAvg, oppAvg) };
        foreach (var (key, mine, theirs) in new[]
                 {
                     ("Opp_Cmp_Attack", Line.Angriff, Line.Abwehr),
                     ("Opp_Cmp_Midfield", Line.Mittelfeld, Line.Mittelfeld),
                     ("Opp_Cmp_Defence", Line.Abwehr, Line.Angriff),
                     ("Opp_Cmp_Keeper", Line.Tor, Line.Tor),
                 })
        {
            var a = OwnLine(mine);
            var b = OppLine(theirs);
            if (a == 0 || b == 0) continue;
            var label = Loc.T(key);
            bars.Add(Duel(label, a, b));
            if (key == "Opp_Cmp_Keeper") continue;
            if (a - b >= NoteThreshold) notes.Add(Loc.F("Opp_NoteAdvantage", label, a - b));
            else if (b - a >= NoteThreshold) notes.Add(Loc.F("Opp_NoteDisadvantage", label, a - b));
        }
        return bars;
    }

    /// <summary>Bar filled by the own share of both values; green when the own side is ahead.</summary>
    private static BarViewModel Duel(string label, double own, double opp)
    {
        var diff = own - opp;
        var share = own + opp > 0 ? own / (own + opp) * 100 : 50;
        // stretch around 50 % so small differences are visible
        var percent = Math.Clamp(50 + (share - 50) * 5, 3, 100);
        return new BarViewModel(label, percent,
            $"{own.ToString("0.0", Loc.Culture)} : {opp.ToString("0.0", Loc.Culture)}",
            diff >= 0.2 ? Palette.Good : diff <= -0.2 ? Palette.Bad : Palette.Ok,
            Loc.F("Opp_DuelTip", own, opp));
    }

    private static BarViewModel Bar(string key, int value) =>
        new(Loc.T(key), Math.Max(2, value), value.ToString(), value >= 75 ? Palette.Bad : value >= 50 ? Palette.Ok : Palette.Good);
}
