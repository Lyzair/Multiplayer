using Multiplayer.Client.Factions;

namespace Tests;

[TestFixture]
public class RecacheOfPlayerCoreTest
{
    private const string Host = "host";
    private const string Riverwatch = "riverwatch";
    private const string Beggars = "beggars";

    private static readonly List<string> Factions = new() { Host, "spectator", Riverwatch, Beggars };

    [Test]
    public void AddingAFactionKeepsTheContext()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(true, false, Riverwatch, Host, Factions), Is.EqualTo(Riverwatch));
    }

    [Test]
    public void HostContextUnchanged()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(true, false, Host, Host, Factions), Is.EqualTo(Host));
    }

    [Test]
    public void RemovedContextFactionFallsBackToVanilla()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(true, false, "removed", Host, Factions), Is.EqualTo(Host));
    }

    [Test]
    public void LoadingKeepsVanillaPick()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(true, true, Riverwatch, Host, Factions), Is.EqualTo(Host));
    }

    [Test]
    public void FirstRecacheKeepsVanillaPick()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(true, false, null, Host, Factions), Is.EqualTo(Host));
    }

    [Test]
    public void OutsideASessionVanilla()
    {
        Assert.That(RecacheOfPlayerCore.Resolve(false, false, Riverwatch, Host, Factions), Is.EqualTo(Host));
    }
}
