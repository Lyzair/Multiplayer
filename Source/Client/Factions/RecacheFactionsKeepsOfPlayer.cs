using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Factions;

// FactionManager.Add and Remove call RecacheFactions, which sets OfPlayer to the first player faction in the list. In
// multifaction that is the host's, whatever faction context is pushed: after a quest added its temporary faction
// (beggars, refugees, ...) or the world tick removed one, the rest of that command or tick ran as the host's faction -
// on every peer, so without a desync - and e.g. the letter of another faction's quest went to the host.
[HarmonyPatch(typeof(FactionManager), nameof(FactionManager.RecacheFactions))]
static class RecacheFactionsKeepsOfPlayer
{
    static void Prefix(FactionManager __instance, out Faction __state)
    {
        __state = __instance.ofPlayer;
    }

    static void Postfix(FactionManager __instance, Faction __state)
    {
        __instance.ofPlayer = RecacheOfPlayerCore.Resolve(
            Multiplayer.Client != null,
            Scribe.mode != LoadSaveMode.Inactive,
            __state,
            __instance.ofPlayer,
            __instance.allFactions
        );
    }
}
