using Avalonia.Media;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>Colours and glyphs shared by the views (mirrors the game's symbols where possible).</summary>
public static class Palette
{
    public static readonly IBrush Anfuehrer = Brush("#E5484D");
    public static readonly IBrush Kuenstler = Brush("#F5C542");
    public static readonly IBrush Analytiker = Brush("#3E7BFA");
    public static readonly IBrush Teamspieler = Brush("#30A46C");

    public static readonly IBrush Good = Brush("#30A46C");
    public static readonly IBrush Ok = Brush("#F5C542");
    public static readonly IBrush Bad = Brush("#E5484D");
    public static readonly IBrush Neutral = Brush("#8B949E");

    public static readonly IBrush Bronze = Brush("#CD7F32");
    public static readonly IBrush Silver = Brush("#C0C7D0");
    public static readonly IBrush Gold = Brush("#FFD23F");
    public static readonly IBrush Rainbow = new LinearGradientBrush
    {
        StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
        EndPoint = new Avalonia.RelativePoint(1, 0, Avalonia.RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FF5F6D"), 0), new GradientStop(Color.Parse("#FFC371"), 0.5), new GradientStop(Color.Parse("#47C1FF"), 1) },
    };

    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static IBrush ForType(PlayerType t) => t switch
    {
        PlayerType.Anfuehrer => Anfuehrer,
        PlayerType.Kuenstler => Kuenstler,
        PlayerType.Analytiker => Analytiker,
        _ => Teamspieler,
    };

    /// <summary>Same shapes as the "Char." column in the game.</summary>
    public static string GlyphForType(PlayerType t) => t switch
    {
        PlayerType.Anfuehrer => "▲",
        PlayerType.Kuenstler => "●",
        PlayerType.Analytiker => "■",
        _ => "▮",
    };

    public static IBrush ForFitness(int fitness) => fitness >= 80 ? Good : fitness >= 65 ? Ok : Bad;

    public static IBrush ForForm(int form) => form >= 9 ? Good : form >= 7 ? Ok : Bad;

    public static IBrush ForSkill(int v) => v > 0 ? Good : v < 0 ? Bad : Neutral;

    /// <summary>Smiley for the pitch and bench chips: only for unhappy players, empty otherwise.</summary>
    public static string MoodGlyph(Player p) => p.Satisfaction <= Satisfaction.Unzufrieden ? GlyphForSatisfaction(p.Satisfaction) : "";

    public static string MoodTip(Player p) => Loc.F("Sat_Tip", p.Satisfaction.Text(), p.Satisfaction.StrengthEffect());

    /// <summary>Smileys like the game's "Zuf." column.</summary>
    public static string GlyphForSatisfaction(Satisfaction s) => s switch
    {
        Satisfaction.Gluecklich => "😃",
        Satisfaction.SehrZufrieden => "🙂",
        Satisfaction.Zufrieden => "😐",
        Satisfaction.Unzufrieden => "😟",
        _ => "😠",
    };

    public static IBrush ForSatisfaction(Satisfaction s) => s switch
    {
        Satisfaction.Gluecklich or Satisfaction.SehrZufrieden => Good,
        Satisfaction.Zufrieden => Ok,
        _ => Bad,
    };

    /// <summary>Stars as the game shows them: 1–5 bronze, 6–10 silver, 11–15 gold, 16–20 colourful.</summary>
    public static (string Stars, IBrush Brush) Stars(int level)
    {
        if (level <= 0) return ("", Neutral);
        var group = (level - 1) / 5;
        var count = (level - 1) % 5 + 1;
        var brush = group switch { 0 => Bronze, 1 => Silver, 2 => Gold, _ => Rainbow };
        return (new string('★', count), brush);
    }
}
