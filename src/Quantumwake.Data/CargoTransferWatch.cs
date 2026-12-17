namespace Quantumwake.Data;

/// <summary>
/// Says a hangar cargo transfer's clock aloud (1.2.147): ten minutes left,
/// five minutes left, and done.
/// </summary>
/// <remarks>
/// <para>
/// Asked for so a pilot can leave the kiosk and do something else for the ten
/// minutes a 1,728 SCU load takes, and still be at the ship when it is free.
/// The clock is the <see cref="CargoTransferBook"/>'s, which the screens set;
/// this only notices it crossing a mark.
/// </para>
/// <para>
/// A mark already behind the clock when a transfer is first seen is history,
/// not news, and is not said: an app started with seven minutes left says
/// five and done, not "ten minutes left" seven minutes in. Each mark is said
/// once a transfer even when a later read puts the clock back above it, and a
/// mark crossed more than <see cref="Late"/> ago - the PC asleep, the app
/// stopped - is passed over in silence. Of several marks crossed at once only
/// the newest is said.
/// </para>
/// <para>
/// A transfer is followed by when it was first read, which a later read does
/// not change. Two ships read off one Fleet Manager frame share that moment,
/// so among those the one whose end is nearest is taken to be the same.
/// </para>
/// </remarks>
public sealed class CargoTransferWatch
{
    public const string Kind = "cargo";

    // Spelled out, not "10": each is a recorded clip, and the voice reads what it is given.
    public const string TenText = "Ten minutes left on cargo autoload";
    public const string FiveText = "Five minutes left on cargo autoload";
    public const string DoneText = "Cargo autoload complete";

    /// <summary>The marks in the order the clock reaches them.</summary>
    public static readonly IReadOnlyList<(TimeSpan Left, string Text)> Marks =
    [
        (TimeSpan.FromMinutes(10), TenText),
        (TimeSpan.FromMinutes(5), FiveText),
        (TimeSpan.Zero, DoneText),
    ];

    /// <summary>A mark crossed longer ago than this is passed over: the moment it was for has gone.</summary>
    public static readonly TimeSpan Late = TimeSpan.FromMinutes(1);

    private sealed record Followed(DateTimeOffset FirstReadAt, DateTimeOffset EndsAt, int Passed);

    private List<Followed> _followed = [];

    public IReadOnlyList<CombatCallout> See(IReadOnlyList<CargoTransfer> current, DateTimeOffset now)
    {
        var said = new List<CombatCallout>();
        var next = new List<Followed>();
        var unmatched = new List<Followed>(_followed);

        foreach (var transfer in current)
        {
            var left = transfer.EndsAt - now;
            var passed = Passed(left);

            var before = unmatched
                .Where(f => f.FirstReadAt == transfer.FirstReadAt)
                .MinBy(f => (f.EndsAt - transfer.EndsAt).Duration());

            if (before is null)
            {
                next.Add(new Followed(transfer.FirstReadAt, transfer.EndsAt, passed));
                continue;
            }

            unmatched.Remove(before);

            if (passed > before.Passed)
            {
                var mark = Marks[passed - 1];
                // Two transfers crossing the same mark in one look are one sentence.
                if (mark.Left - left <= Late && !said.Any(s => s.Text == mark.Text))
                    said.Add(new CombatCallout(now, Kind, mark.Text));
            }

            next.Add(new Followed(transfer.FirstReadAt, transfer.EndsAt, Math.Max(passed, before.Passed)));
        }

        // A transfer gone from the book's current list is over and forgotten.
        _followed = next;
        return said;
    }

    private static int Passed(TimeSpan left) => Marks.Count(mark => left <= mark.Left);
}
