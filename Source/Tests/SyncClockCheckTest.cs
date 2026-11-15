using Multiplayer.Common;

namespace Tests;

[TestFixture]
public class SyncClockCheckTest
{
    [Test]
    public void SameClockIsNoDesync()
    {
        Assert.That(SyncClockCheck.Compare("on map 0", 296924, 3, 296924, 3), Is.Null);
    }

    [Test]
    public void UnknownTickIsSkipped()
    {
        Assert.That(SyncClockCheck.Compare("on map 0", -1, 0, 296924, 3), Is.Null);
        Assert.That(SyncClockCheck.Compare("on map 0", 296924, 3, -1, 0), Is.Null);
    }

    [Test]
    public void OffsetStartIsReportedAsClockOffset()
    {
        // tavern-17 Desync-01: same sync tick, host at 297013, client at 296988
        var msg = SyncClockCheck.Compare("on map 0", 297013, 3, 296988, 3);
        Assert.That(msg, Does.StartWith("Game clock offset on map 0: tick 297013 != 296988"));
        Assert.That(msg, Does.Contain("+25 ticks"));
    }

    [Test]
    public void DifferentTickCountIsReportedAsRateDifference()
    {
        var msg = SyncClockCheck.Compare("for the world", 1000, 3, 1000, 1);
        Assert.That(msg, Does.StartWith("Game clock rate differs for the world: 3 != 1"));
    }
}
