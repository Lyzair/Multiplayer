using HarmonyLib;
using Multiplayer.Client.Util;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client.Patches;

/// Pawns generated outside the simulation - in the interface, e.g. a tab or window that builds a preview pawn to read
/// stats from - exist on the generating peer only. Vanilla treats them like any other pawn: generation may redress an
/// existing world pawn (removing it from WorldPawns) and may generate relatives (editing existing world pawns, passing
/// new ones to the world), and Pawn.Destroy always ends in WorldPawns.PassToWorld. Each of these changes the shared
/// world on one peer only: the pawn and its gear sit in that peer's WorldPawns, AddPawn cancels its running GC pass,
/// and the later GC discard runs in the world tick on that peer alone (0.8.23 world desync from the Numbers tab's
/// AncientSoldier/Thrumbo preview pawns, whose unrolled Itemization gear was rolled at discard).
///
/// Rule: in multiplayer, a pawn generated in the interface is always newly generated (no redress), generates no
/// relations, and never enters WorldPawns - neither while it is generated (discarded attempts) nor later. A pawn a
/// synced command carries (exposeParameters) is deserialized as a new object on every peer and is not affected.
[HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), typeof(PawnGenerationRequest))]
static class InterfacePawnGeneration
{
    public static readonly OutOfSimulationObjects<Pawn> Pawns = new();

    static void Prefix(ref PawnGenerationRequest request, ref bool __state)
    {
        __state = Multiplayer.Client != null && Multiplayer.InInterface;
        if (!__state) return;

        request.CanGeneratePawnRelations = false;
        request.ForceGenerateNewPawn = true;
        Pawns.Enter();
    }

    static void Postfix(Pawn __result, bool __state)
    {
        if (__state) Pawns.Register(__result);
    }

    static void Finalizer(bool __state)
    {
        if (__state) Pawns.Exit();
    }
}

[HarmonyPatch(typeof(WorldPawns), nameof(WorldPawns.PassToWorld))]
static class KeepInterfacePawnsOutOfWorld
{
    static bool Prefix(Pawn pawn)
    {
        if (Multiplayer.Client == null || !InterfacePawnGeneration.Pawns.ShouldKeepOut(pawn)) return true;

        MpLog.Debug($"Kept interface-generated pawn {pawn} out of WorldPawns");
        return false;
    }
}
