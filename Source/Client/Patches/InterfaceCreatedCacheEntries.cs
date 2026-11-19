using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Multiplayer.Client.Patches;

/// Remembers which entries of a shared keyed cache one peer's interface added, so they can be evicted before the
/// simulation reads that cache again: the simulation then computes those entries itself at the same point on every
/// peer instead of reusing a value this peer alone computed at interface time. Game-free so it can be unit tested.
internal sealed class InterfaceCreatedCacheEntries<TOwner, TKey> where TOwner : class
{
    private readonly ConditionalWeakTable<TOwner, HashSet<TKey>> created = new();

    /// Records the keys present in <paramref name="keysAfter"/> but not in <paramref name="keysBefore"/> as added by
    /// the interface. Keys recorded earlier that the cache no longer holds (it was cleared since) are forgotten.
    public void RecordAdded(TOwner owner, ICollection<TKey> keysBefore, ICollection<TKey> keysAfter)
    {
        var set = created.GetValue(owner, _ => new HashSet<TKey>());
        set.RemoveWhere(k => !keysAfter.Contains(k));

        foreach (var key in keysAfter)
            if (!keysBefore.Contains(key))
                set.Add(key);
    }

    public int Count(TOwner owner) => created.TryGetValue(owner, out var set) ? set.Count : 0;

    /// Removes every interface-added entry still in <paramref name="lookup"/> and hands its value to
    /// <paramref name="release"/>. Entries the interface only read are not touched. Returns the number evicted.
    public int Evict<TValue>(TOwner owner, IDictionary<TKey, TValue> lookup, Action<TValue> release)
    {
        if (!created.TryGetValue(owner, out var set) || set.Count == 0) return 0;

        int evicted = 0;
        foreach (var key in set)
        {
            if (!lookup.TryGetValue(key, out var value)) continue;
            lookup.Remove(key);
            release(value);
            evicted++;
        }

        set.Clear();
        return evicted;
    }
}
