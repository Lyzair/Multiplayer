using System.Collections.Generic;
using Multiplayer.Common;

namespace Multiplayer.Client.Saving;

/// <summary>
/// Command queues of a game that just finished loading, built from the session's record of received commands
/// (GameDataSnapshot.MapCmds, which MultiplayerSession.ScheduleCommand appends every received command to).
///
/// Commands keep arriving while a load runs, and the old queue setup lost two windows of them:
/// - Map queues are filled from the record in AsyncTimeComp.FinalizeInit, which runs on the async load thread
///   before Game.FinalizeInit sets ProgramState.Playing. A map command arriving between the two went only into the
///   record (ScheduleCommand enqueues nothing before Playing) and into no queue.
/// - From Playing on, ScheduleCommand also enqueues into the world queue (consistentCommandOrder). Loader.PostLoad then
///   replaced the world queue with the record's global commands only, wiping map commands that arrived between
///   Playing and PostLoad.
/// A "Try resync" that loaded while the host was paused lost the host's unpause (MapTimeSpeed) the second way and
/// stayed paused for good while the host ran on.
///
/// Rebuilding every queue from the record in PostLoad queues each received command exactly once, because none has
/// executed yet: PostLoad's long event is queued by ExecuteToExecuteWhenFinished before the load event clears
/// currentEvent and is dequeued in the same LongEventsUpdate (LongEventHandler.LongEventsUpdate, 1.7 decompile
/// LongEventHandler.cs:284-287 and 396-400), so no frame with currentEvent == null - and no TickPatch.RunCmds - lies
/// between them.
/// </summary>
public static class LoadedCommandQueues
{
    public static Queue<ScheduledCommand> Build(IReadOnlyDictionary<int, List<ScheduledCommand>> received, int tickableId) =>
        new(received != null && received.TryGetValue(tickableId, out var cmds) && cmds != null ? cmds : []);

    /// The world queue and one queue per loaded map. Recorded commands of maps that are not loaded stay out.
    public static (Queue<ScheduledCommand> world, Dictionary<int, Queue<ScheduledCommand>> maps) BuildAll(
        IReadOnlyDictionary<int, List<ScheduledCommand>> received, IEnumerable<int> loadedMapIds)
    {
        var maps = new Dictionary<int, Queue<ScheduledCommand>>();
        foreach (int mapId in loadedMapIds)
            maps[mapId] = Build(received, mapId);
        return (Build(received, ScheduledCommand.Global), maps);
    }

    /// A queue head scheduled before the current timer can never run (RunCmds used to match ticks == timer only) and
    /// blocks every later command of that queue.
    public static bool IsStale(ScheduledCommand cmd, int timer) => cmd.ticks < timer;
}
