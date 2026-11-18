using System.Runtime.CompilerServices;

namespace Multiplayer.Client.Patches;

/// Remembers objects one peer created outside the simulation (in the interface) so they can be kept out of shared
/// game state later, and whether such a creation is in progress. Game-free so it can be unit tested.
internal sealed class OutOfSimulationObjects<T> where T : class
{
    private static readonly object Marker = new();
    private readonly ConditionalWeakTable<T, object> created = new();
    private int depth;

    public bool Creating => depth > 0;

    public void Enter() => depth++;

    public void Exit()
    {
        if (depth > 0) depth--;
    }

    public void Register(T obj)
    {
        if (obj != null) created.AddOrUpdate(obj, Marker);
    }

    public bool WasCreatedOutOfSimulation(T obj) => obj != null && created.TryGetValue(obj, out _);

    /// True while an out-of-simulation creation runs (its discarded attempts and by-products are local too) and for
    /// every object it produced, wherever that object turns up later.
    public bool ShouldKeepOut(T obj) => Creating || WasCreatedOutOfSimulation(obj);

    public void Reset()
    {
        depth = 0;
        created.Clear();
    }
}
