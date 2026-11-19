using Multiplayer.Client.Patches;

namespace Tests;

public class InterfaceCreatedCacheEntriesTest
{
    private sealed class Owner;

    [Test]
    public void EvictsOnlyEntriesTheInterfaceAdded()
    {
        var entries = new InterfaceCreatedCacheEntries<Owner, string>();
        var owner = new Owner();
        var lookup = new Dictionary<string, int> { ["sim"] = 1 };
        var released = new List<int>();

        // Interface query: reuses the simulation's "sim" entry, adds "ui"
        var before = lookup.Keys.ToArray();
        lookup["ui"] = 2;
        entries.RecordAdded(owner, before, lookup.Keys);

        Assert.That(entries.Evict(owner, lookup, released.Add), Is.EqualTo(1));
        Assert.That(lookup.Keys, Is.EquivalentTo(new[] { "sim" }));
        Assert.That(released, Is.EqualTo(new[] { 2 }));

        // Nothing left to evict, a later simulation entry with the same key stays
        lookup["ui"] = 3;
        Assert.That(entries.Evict(owner, lookup, released.Add), Is.EqualTo(0));
        Assert.That(lookup["ui"], Is.EqualTo(3));
    }

    [Test]
    public void ForgetsEntriesTheCacheDroppedMeanwhile()
    {
        var entries = new InterfaceCreatedCacheEntries<Owner, string>();
        var owner = new Owner();
        var lookup = new Dictionary<string, int>();

        lookup["a"] = 1;
        entries.RecordAdded(owner, [], lookup.Keys);

        // A second interface query cleared the cache (data changed) and added "b"
        lookup.Clear();
        lookup["b"] = 2;
        entries.RecordAdded(owner, [], lookup.Keys);
        Assert.That(entries.Count(owner), Is.EqualTo(1));

        var released = new List<int>();
        Assert.That(entries.Evict(owner, lookup, released.Add), Is.EqualTo(1));
        Assert.That(released, Is.EqualTo(new[] { 2 }));
        Assert.That(lookup, Is.Empty);
    }

    [Test]
    public void OwnersAreIndependent()
    {
        var entries = new InterfaceCreatedCacheEntries<Owner, string>();
        Owner a = new(), b = new();
        var lookupA = new Dictionary<string, int> { ["k"] = 1 };
        var lookupB = new Dictionary<string, int> { ["k"] = 2 };

        entries.RecordAdded(a, [], lookupA.Keys);

        Assert.That(entries.Evict(b, lookupB, _ => { }), Is.EqualTo(0));
        Assert.That(lookupB.ContainsKey("k"), Is.True);
        Assert.That(entries.Evict(a, lookupA, _ => { }), Is.EqualTo(1));
    }
}
