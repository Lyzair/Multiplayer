using System;

namespace Multiplayer.Client.Desyncs;

/// The thread the simulation runs on. Desync traces may only be recorded from it: mods run game code on worker
/// threads (Map Preview generates preview maps with Rand calls in the background while the game ticks), and a trace
/// from such a thread lands in one peer's opinion only - in a list that is not thread-safe. Game-free so it can be
/// unit tested.
internal static class SimulationThread
{
    private const int Unclaimed = -1;
    private static int ownerId = Unclaimed;

    /// Called once from the main thread at startup.
    public static void Claim() => ownerId = Environment.CurrentManagedThreadId;

    public static void Release() => ownerId = Unclaimed;

    /// True on the claimed thread, and on every thread while nothing has been claimed yet.
    public static bool IsCurrent => ownerId == Unclaimed || Environment.CurrentManagedThreadId == ownerId;
}
