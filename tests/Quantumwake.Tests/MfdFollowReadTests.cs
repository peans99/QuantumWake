using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// What the screen reader said, kept with a switch to Target (1.4.34), is cut
/// at <see cref="MfdFollowLog.MaxRead"/>. A cut between the two halves of one
/// character left half a pair, which cannot be written as JSON: the entry
/// threw instead of being kept (1.4.52).
/// </summary>
public class MfdFollowReadTests
{
    [Fact]
    public void A_reading_cut_at_the_limit_never_ends_on_half_a_character()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-follow-" + Guid.NewGuid().ToString("N"));
        try
        {
            var log = new MfdFollowLog(Path.Combine(dir, "mfd-follow.jsonl"));
            var at = new DateTimeOffset(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);
            // 159 letters, then a character that takes two: the limit falls between its halves.
            var read = new string('x', MfdFollowLog.MaxRead - 1) + "\U0001F680" + "tail";

            Assert.True(log.Add(new(at, "right", "switch", "fight", "target", read)));

            var kept = Assert.Single(log.Read()).Read!;
            Assert.Equal(new string('x', MfdFollowLog.MaxRead - 1), kept);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
