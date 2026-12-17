using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// 1.2.147: the cargo transfer clock said aloud - ten minutes left, five
/// minutes left, complete - on the 15 Dec 2026 load this install timed: the
/// kiosk read 00:10:51 at 22:11:50, ending at 22:22:41.
/// </summary>
public class CargoTransferWatchTests
{
    private static readonly TimeSpan Toronto = TimeSpan.FromHours(-5);
    private static readonly DateTimeOffset ReadAt = new(2026, 12, 15, 22, 11, 50, Toronto);
    private static readonly DateTimeOffset EndsAt = ReadAt + new TimeSpan(0, 10, 51);

    private static CargoTransfer Load(DateTimeOffset? ends = null, string? ship = "Drake Ironclad", DateTimeOffset? firstRead = null) =>
        new(firstRead ?? ReadAt, firstRead ?? ReadAt, ends ?? EndsAt, ship, null, "kiosk");

    /// <summary>Looks every two seconds, as the live snapshot does, and keeps what was said and when.</summary>
    private static List<(TimeSpan Before, string Text)> Watch(CargoTransferWatch watch, Func<DateTimeOffset, CargoTransfer[]> current,
        DateTimeOffset from, DateTimeOffset to)
    {
        var said = new List<(TimeSpan, string)>();
        for (var now = from; now <= to; now += TimeSpan.FromSeconds(2))
            foreach (var call in watch.See(current(now), now))
            {
                Assert.Equal(CargoTransferWatch.Kind, call.Kind);
                said.Add((EndsAt - now, call.Text));
            }
        return said;
    }

    [Fact]
    public void A_load_watched_from_the_kiosk_says_ten_five_and_complete_each_once_at_its_mark()
    {
        var said = Watch(new CargoTransferWatch(), _ => [Load()], ReadAt, EndsAt + TimeSpan.FromMinutes(5));

        Assert.Equal([CargoTransferWatch.TenText, CargoTransferWatch.FiveText, CargoTransferWatch.DoneText], said.Select(s => s.Text));
        // Each within one look of its mark, not a minute late.
        Assert.InRange(said[0].Before, TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(10));
        Assert.InRange(said[1].Before, TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(5));
        Assert.InRange(said[2].Before, -TimeSpan.FromSeconds(2), TimeSpan.Zero);
    }

    [Fact]
    public void A_mark_already_behind_the_clock_when_first_seen_is_not_said()
    {
        // The app started seven minutes into the load: five and done, never ten.
        var said = Watch(new CargoTransferWatch(), _ => [Load()], EndsAt - TimeSpan.FromMinutes(7), EndsAt + TimeSpan.FromMinutes(1));
        Assert.Equal([CargoTransferWatch.FiveText, CargoTransferWatch.DoneText], said.Select(s => s.Text));

        // And a load already finished when the app came up says nothing at all.
        Assert.Empty(Watch(new CargoTransferWatch(), _ => [Load()], EndsAt + TimeSpan.FromMinutes(2), EndsAt + TimeSpan.FromMinutes(4)));
    }

    [Fact]
    public void A_later_read_that_puts_the_clock_back_above_a_mark_does_not_say_it_again()
    {
        // The Fleet Manager read twenty seconds more than the kiosk, just after ten was said.
        var reread = ReadAt + new TimeSpan(0, 1, 0);
        var said = Watch(new CargoTransferWatch(),
            now => [Load(now < reread ? EndsAt : EndsAt + TimeSpan.FromSeconds(20))],
            ReadAt, EndsAt + TimeSpan.FromMinutes(1));

        Assert.Equal([CargoTransferWatch.TenText, CargoTransferWatch.FiveText, CargoTransferWatch.DoneText], said.Select(s => s.Text));
    }

    [Fact]
    public void Marks_crossed_while_nobody_was_looking_say_only_the_newest_and_only_when_recent()
    {
        var watch = new CargoTransferWatch();
        Assert.Empty(watch.See([Load()], ReadAt));

        // Asleep from 10:51 to 4:50 left: ten and five both passed, five a moment ago.
        Assert.Equal([CargoTransferWatch.FiveText], watch.See([Load()], EndsAt - new TimeSpan(0, 4, 50)).Select(c => c.Text));

        // Asleep again until well after the end: complete is stale news, said by the toast instead.
        Assert.Empty(watch.See([Load()], EndsAt + TimeSpan.FromMinutes(3)));
    }

    [Fact]
    public void Two_ships_read_off_one_fleet_frame_are_followed_apart_and_one_mark_is_one_sentence()
    {
        var ironclad = Load(ship: "Drake Ironclad");
        var hull = Load(EndsAt + TimeSpan.FromMinutes(3), ship: "MISC Hull B");
        var said = Watch(new CargoTransferWatch(), _ => [ironclad, hull], ReadAt, EndsAt + TimeSpan.FromMinutes(4));

        // The Hull B's marks come three minutes after the Ironclad's, each its own.
        Assert.Equal(
            [CargoTransferWatch.TenText, CargoTransferWatch.TenText, CargoTransferWatch.FiveText,
             CargoTransferWatch.FiveText, CargoTransferWatch.DoneText, CargoTransferWatch.DoneText],
            said.Select(s => s.Text));

        // Both crossing ten in the same look: said once.
        var watch = new CargoTransferWatch();
        var same = Load(ship: "MISC Hull B");
        Assert.Empty(watch.See([ironclad, same], ReadAt));
        Assert.Equal([CargoTransferWatch.TenText], watch.See([ironclad, same], EndsAt - TimeSpan.FromMinutes(10)).Select(c => c.Text));
    }

    [Fact]
    public void The_callout_has_its_own_switch_and_every_line_is_in_the_recorded_voice()
    {
        var row = Callouts.Find(CargoTransferWatch.Kind);
        Assert.NotNull(row);
        Assert.Equal(Callouts.Ship, row.Group);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        using var manifest = File.OpenRead(Path.Combine(dir!.FullName, "src", "Quantumwake.Ocr", "Voices", "af_bella", "manifest.json"));
        var pack = VoicePack.Load(manifest);
        foreach (var (_, text) in CargoTransferWatch.Marks)
            Assert.True(pack!.Clips(text) is { Count: 1 }, $"no clip for \"{text}\"");
    }
}
