using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Saving
{
    // Every peer saves at the same tick only for a join point (SaveAndReload, Multiplayer.reloading); an autosave
    // (Autosaving.DoAutosave) or a player's own Save (SaveGameWindow, any peer) runs ExposeData on that peer alone and
    // keeps playing on the live state. A few vanilla ExposeData methods change live state while saving; on such a save
    // these patches put it back as it was, so the saving peer does not diverge from the others.
    public static class PeerLocalSave
    {
        public static bool Active =>
            Multiplayer.Client != null && !Multiplayer.reloading && Scribe.mode == LoadSaveMode.Saving;

        // Restores a container's order after vanilla took pawns out and appended them again (pawns saved by reference).
        public static List<Thing> CaptureOrder(ThingOwner container) =>
            Active && container is ThingOwner<Thing> owner ? new List<Thing>(owner.InnerListForReading) : null;

        public static void RestoreOrder(ThingOwner container, List<Thing> order)
        {
            if (order == null || container is not ThingOwner<Thing> owner)
                return;
            var list = owner.InnerListForReading;
            if (list.Count != order.Count)
                return;
            foreach (var thing in order)
                if (!list.Contains(thing))
                    return;
            list.Clear();
            list.AddRange(order);
        }
    }

    // Transporter contents in flight (TravellingTransporters: ActiveTransporterInfo.savePawnsWithReferenceMode, a
    // CompTransporter whose parent is not spawned) save their pawns by reference: while saving vanilla removes every
    // pawn from the container and adds it back at the end. On a peer-local save that peer's contents order changed;
    // ActiveTransporter.PodOpen places things in container order, so landed pawns and items got other cells.
    [HarmonyPatch(typeof(CompTransporter), nameof(CompTransporter.PostExposeData))]
    static class CompTransporterPeerLocalSavePatch
    {
        static void Prefix(CompTransporter __instance, out List<Thing> __state) =>
            __state = PeerLocalSave.CaptureOrder(__instance.innerContainer);

        static Exception Finalizer(Exception __exception, CompTransporter __instance, List<Thing> __state)
        {
            PeerLocalSave.RestoreOrder(__instance.innerContainer, __state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(ActiveTransporterInfo), nameof(ActiveTransporterInfo.ExposeData))]
    static class ActiveTransporterInfoPeerLocalSavePatch
    {
        static void Prefix(ActiveTransporterInfo __instance, out List<Thing> __state) =>
            __state = PeerLocalSave.CaptureOrder(__instance.innerContainer);

        static Exception Finalizer(Exception __exception, ActiveTransporterInfo __instance, List<Thing> __state)
        {
            PeerLocalSave.RestoreOrder(__instance.innerContainer, __state);
            return __exception;
        }
    }

    // MemoryThoughtHandler.ExposeData takes unsaved memories (Thought_MemoryObservationTerror) out while saving and
    // appends them again in reverse: the memory order changed on the saving peer (mood offsets summed in another
    // order, TakeTopTerrorThoughts ties). The order is restored.
    [HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.ExposeData))]
    static class MemoryThoughtHandlerPeerLocalSavePatch
    {
        static void Prefix(List<Thought_Memory> ___memories, out List<Thought_Memory> __state) =>
            __state = PeerLocalSave.Active && ___memories != null ? new List<Thought_Memory>(___memories) : null;

        static Exception Finalizer(Exception __exception, List<Thought_Memory> ___memories, List<Thought_Memory> __state)
        {
            if (__state != null && ___memories != null && ___memories.Count == __state.Count)
            {
                ___memories.Clear();
                ___memories.AddRange(__state);
            }
            return __exception;
        }
    }

    // CompBiocodable.PostExposeData nulls a discarded coded pawn while saving. CompBladelinkWeapon bonds the next
    // colonist who equips the weapon when CodedPawn is null, so after a peer-local save only that peer bonded it.
    [HarmonyPatch(typeof(CompBiocodable), nameof(CompBiocodable.PostExposeData))]
    static class CompBiocodablePeerLocalSavePatch
    {
        static void Prefix(Pawn ___codedPawn, out Pawn __state) =>
            __state = PeerLocalSave.Active ? ___codedPawn : null;

        static Exception Finalizer(Exception __exception, ref Pawn ___codedPawn, Pawn __state)
        {
            if (__state != null)
                ___codedPawn = __state;
            return __exception;
        }
    }

    // Precept_Relic.ExposeData clears relicGenerated when the relic is destroyed or discarded while saving;
    // QuestNode_Root_RelicHunt only picks relics with CanGenerateRelic, so after a peer-local save that peer's
    // storyteller could choose a relic hunt the others could not.
    [HarmonyPatch(typeof(Precept_Relic), nameof(Precept_Relic.ExposeData))]
    static class PreceptRelicPeerLocalSavePatch
    {
        static void Prefix(bool ___relicGenerated, Thing ___generatedRelic, out (bool generated, Thing relic)? __state) =>
            __state = PeerLocalSave.Active ? (___relicGenerated, ___generatedRelic) : null;

        static Exception Finalizer(Exception __exception, ref bool ___relicGenerated, ref Thing ___generatedRelic,
            (bool generated, Thing relic)? __state)
        {
            if (__state is { } state)
            {
                ___relicGenerated = state.generated;
                ___generatedRelic = state.relic;
            }
            return __exception;
        }
    }
}
