using System.Collections.Generic;
using Multiplayer.Common;

namespace Multiplayer.Client.Saving;

/// <summary>
/// Command queues of a game that just finished loading, built from the session's record of received commands
/// (GameDataSnapshot.MapCmds, which MultiplayerSession.ScheduleCommand appends every received command to).
///
/// Commands keep arriving while a load runs. Once the game reports Playing, ScheduleCommand also enqueues them
/// directly (into the world queue under consistentCommandOrder), and map queues are filled in
/// AsyncTimeComp.FinalizeInit. The load's last step used to replace only the world queue with the record's global
/// commands: a map command that arrived between FinalizeInit and that step was in neither queue afterwards and never
/// ran on this peer. A "Try resync" that loaded while the host was paused lost the host's unpause (MapTimeSpeed) that
/// way and stayed paused for good while the host ran on. Rebuilding every queue from the record at that
/// step covers each received command exactly once: nothing has executed before it (no ticks run during long events).
/// </summary>
public static class LoadedCommandQueues
{
    public static Queue<ScheduledCommand> Build(IReadOnlyDictionary<int, List<ScheduledCommand>> received, int tickableId) =>
        new(received != null && received.TryGetValue(tickableId, out var cmds) && cmds != null ? cmds : []);

    /// A queue head scheduled before the current timer can never run (RunCmds matches ticks == timer) and blocks
    /// every later command of that queue.
    public static bool IsStale(ScheduledCommand cmd, int timer) => cmd.ticks < timer;
}
