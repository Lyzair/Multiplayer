using Multiplayer.Client.Patches;

namespace Tests;

public class OutOfSimulationObjectsTest
{
    private sealed class Obj;

    [Test]
    public void KeepsOutEverythingWhileCreating()
    {
        var objects = new OutOfSimulationObjects<Obj>();
        var existing = new Obj();

        Assert.That(objects.ShouldKeepOut(existing), Is.False);

        objects.Enter();
        // Discarded attempts and by-products of an interface creation are local too.
        Assert.That(objects.ShouldKeepOut(existing), Is.True);
        objects.Exit();

        Assert.That(objects.ShouldKeepOut(existing), Is.False);
    }

    [Test]
    public void KeepsOutRegisteredObjectsAfterCreation()
    {
        var objects = new OutOfSimulationObjects<Obj>();
        var preview = new Obj();

        objects.Enter();
        objects.Register(preview);
        objects.Exit();

        Assert.That(objects.ShouldKeepOut(preview), Is.True);
        Assert.That(objects.ShouldKeepOut(new Obj()), Is.False);
        Assert.That(objects.ShouldKeepOut(null!), Is.False);
    }

    [Test]
    public void NestedCreationStaysOpenUntilOutermostExit()
    {
        var objects = new OutOfSimulationObjects<Obj>();

        objects.Enter();
        objects.Enter();
        objects.Exit();
        Assert.That(objects.Creating, Is.True);
        objects.Exit();
        Assert.That(objects.Creating, Is.False);

        // An unbalanced exit never drives the depth negative.
        objects.Exit();
        objects.Enter();
        Assert.That(objects.Creating, Is.True);
    }

    [Test]
    public void ResetForgetsEverything()
    {
        var objects = new OutOfSimulationObjects<Obj>();
        var preview = new Obj();
        objects.Enter();
        objects.Register(preview);

        objects.Reset();

        Assert.That(objects.Creating, Is.False);
        Assert.That(objects.ShouldKeepOut(preview), Is.False);
    }
}
