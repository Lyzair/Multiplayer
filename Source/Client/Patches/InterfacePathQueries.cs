using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Util;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

/// PathFinder.FindPathNow called from the interface (Reverse Commands sorts the right-click pawn list by path cost and
/// draws the hover path, Achtung sorts forced-work targets) writes the map's shared path caches:
/// PathFinderMapData.lastGatherTick (and consumes the pending cell deltas), PathFinder.cachedTick (door/pawn/cost
/// provider lists) and adds grid jobs to PathFinder.gridJobLookup. All are keyed by TicksGame, and the next map tick's
/// MapPreTick runs at the same TicksGame as the interface and the commands executed before it (MapPreTick precedes
/// the tick increment, in vanilla and in AsyncTimeComp.Tick). So on the peer whose interface asked for a path, the
/// next PathFinderTick skips its data gather, keeps its door/pawn snapshot and reuses the interface's grid - all taken
/// before the commands of that tick changed the map - while the other peer gathers fresh: a one-peer path difference.
///
/// Rule: in multiplayer an interface path query leaves the gather and door/pawn stamps as the simulation set them (the
/// simulation gathers again at the same point on every peer; consuming the deltas early does not change the gathered
/// data), and the grid jobs it added are evicted before the simulation next uses the path finder.
[HarmonyPatch(typeof(PathFinder), nameof(PathFinder.FindPathNow),
    typeof(IntVec3), typeof(LocalTargetInfo), typeof(TraverseParms), typeof(PathFinderCostTuning?), typeof(PathEndMode),
    typeof(PathRequest.IPathGridCustomizer))]
static class IsolateInterfacePathQueries
{
    internal static readonly InterfaceCreatedCacheEntries<PathFinder, PathFinder.MapGridRequest> GridJobs = new();

    internal struct Stamps
    {
        public int lastGatherTick;
        public int cachedTick;
        public PathFinder.MapGridRequest[] gridKeysBefore;
    }

    static void Prefix(PathFinder __instance, out Stamps? __state)
    {
        __state = null;
        if (Multiplayer.Client == null) return;

        if (Multiplayer.Ticking || Multiplayer.ExecutingCmds)
        {
            EvictInterfaceGridJobs(__instance);
            return;
        }

        __state = new Stamps
        {
            lastGatherTick = __instance.mapData.lastGatherTick,
            cachedTick = __instance.cachedTick,
            gridKeysBefore = __instance.gridJobLookup.Keys.ToArray()
        };
    }

    static void Finalizer(PathFinder __instance, Stamps? __state)
    {
        if (__state is not { } s) return;

        __instance.mapData.lastGatherTick = s.lastGatherTick;
        __instance.cachedTick = s.cachedTick;
        GridJobs.RecordAdded(__instance, s.gridKeysBefore, __instance.gridJobLookup.Keys);
    }

    internal static void EvictInterfaceGridJobs(PathFinder pathFinder)
    {
        int evicted = GridJobs.Evict(pathFinder, pathFinder.gridJobLookup, job =>
        {
            job.handle.Complete();
            var scheduled = pathFinder.scheduledGridJobs;
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (!scheduled[i].output.grid.Equals(job.output.grid)) continue;
                scheduled.RemoveAt(i);
                pathFinder.gridJobOutputs.Enqueue(job.output);
                break;
            }
        });

        if (evicted > 0)
            MpLog.Debug($"Evicted {evicted} interface path grid job(s) on map {pathFinder.map?.uniqueID}");
    }
}

[HarmonyPatch(typeof(PathFinder), nameof(PathFinder.PathFinderTick))]
static class EvictInterfacePathGridJobsBeforeTick
{
    static void Prefix(PathFinder __instance)
    {
        if (Multiplayer.Client != null)
            IsolateInterfacePathQueries.EvictInterfaceGridJobs(__instance);
    }
}
