using System.Globalization;
using System.Text;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Live;

/// <summary>
/// Research log for freshness recovery: appends a CSV row for every squad player whose fatigue, condition or form
/// differs from the last row logged for him, with the in-game date. Fed by the live mode, so it follows the game day
/// by day (and within a match day: before and after the match) without manual saves.
/// <para>
/// The saves only show the state once a week; this log is what the decay of the seven fatigue parts
/// (<see cref="Player.FatigueParts"/>), the effect of the training groups and "Aktive Erholung" are learned from.
/// </para>
/// </summary>
public sealed class FitnessLog(string path)
{
    public const string Header =
        "date;weekday;logged_at;club;id;name;pos;role;match_today;cond;fresh;f42;f43;f44;f45;f46;f47;f48;b49;form;injured_until";

    /// <summary>%APPDATA%\WafHelper\fitness-log.csv, next to the settings.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WafHelper", "fitness-log.csv");

    public string FilePath { get; } = path;

    /// <summary>Last logged state per player (club, ID) – seeded from the file so a restart doesn't log duplicates.</summary>
    private Dictionary<(uint Club, uint Id), string>? _last;

    /// <summary>Rows in the file (seeded from it, then counted).</summary>
    public int Rows { get; private set; }

    /// <summary>Game date of the first row (null while empty).</summary>
    public DateOnly? FirstDate { get; private set; }

    /// <summary>
    /// Logs the players whose state changed since their last row.
    /// </summary>
    /// <param name="lineupOrder">The game's lineup order: 11 starters, 9 on the bench, then the rest.</param>
    /// <param name="fixtures">The own matches, to mark match days.</param>
    /// <returns>Rows written.</returns>
    public int Record(DateOnly date, uint club, IEnumerable<Player> squad, IReadOnlyList<uint> lineupOrder,
        IEnumerable<Fixture> fixtures, DateTime? now = null)
    {
        _last ??= Load();
        var matchToday = fixtures.Any(f => f.Date == date && f.Involves(club));
        var rows = new StringBuilder();
        var written = 0;
        foreach (var p in squad)
        {
            if (p.FatigueParts.Count != 7) continue;
            var state = State(p);
            if (_last.TryGetValue((club, p.Id), out var last) && last == state) continue;
            _last[(club, p.Id)] = state;
            var slot = IndexOf(lineupOrder, p.Id);
            var role = slot < 0 ? "R" : slot < 11 ? "XI" : slot < 20 ? "B" : "R";
            rows.Append(string.Join(';',
                    date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    date.DayOfWeek.ToString()[..2],
                    (now ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    club, p.Id, Clean(p.LastName), p.MainPosition, role, matchToday ? 1 : 0,
                    state,
                    p.InjuredUntil is { } u && u >= date ? u.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : ""))
                .Append('\n');
            written++;
        }
        if (written == 0) return 0;

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var isNew = !File.Exists(FilePath) || new FileInfo(FilePath).Length == 0;
        File.AppendAllText(FilePath, (isNew ? Header + "\n" : "") + rows, Encoding.UTF8);
        Rows += written;
        FirstDate ??= date;
        return written;
    }

    /// <summary>cond;fresh;f42…f48;b49;form – what decides whether a new row is due.</summary>
    private static string State(Player p) =>
        string.Join(';', [p.Condition, p.Freshness, .. p.FatigueParts, p.FatigueFlags, p.Form]);

    private static int IndexOf(IReadOnlyList<uint> list, uint id)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == id) return i;
        return -1;
    }

    private static string Clean(string s) => s.Replace(';', ',');

    /// <summary>Reads the last state per player from an existing log (columns as in <see cref="Header"/>).</summary>
    private Dictionary<(uint, uint), string> Load()
    {
        var result = new Dictionary<(uint, uint), string>();
        if (!File.Exists(FilePath)) return result;
        foreach (var line in File.ReadLines(FilePath).Skip(1))
        {
            var c = line.Split(';');
            if (c.Length < 21 || !uint.TryParse(c[3], out var club) || !uint.TryParse(c[4], out var id)) continue;
            result[(club, id)] = string.Join(';', c[9..20]);
            Rows++;
            if (FirstDate is null && DateOnly.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                FirstDate = d;
        }
        return result;
    }

    /// <summary>Seeds <see cref="Rows"/> and <see cref="FirstDate"/> from the file without logging anything.</summary>
    public void Open() => _last ??= Load();
}
