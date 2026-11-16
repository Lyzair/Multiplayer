using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Factions;

// The faction creation pages need their own Scenario, InitData and a temporary player faction in the game. They
// exist on the creating client only, for as long as the pages are open (minutes), while the game keeps ticking.
// The simulation (ticks, synced commands, long events such as join points or another player's faction creation)
// must never see them, or that client simulates against another scenario, a live InitData and an extra faction.
//
// So the page state is in the game only while no simulation runs. Around simulation the game's own values are put
// back and the page values are kept aside; afterwards the two are swapped again. Whatever the simulation wrote into
// Scenario or InitData is what gets kept aside as the game's value, so nothing it does is lost.
public static class FactionConfigFlow
{
    public static bool Active { get; private set; }

    // True while the game holds its own values (simulation state), false while it holds the pages' values.
    private static bool gameStateIn;
    private static int simulationDepth;

    // The values not currently in the game: the game's own in page state, the pages' in simulation state.
    private static Scenario asideScenario;
    private static GameInitData asideInitData;

    private static Faction temporaryFaction;
    private static readonly List<(Faction faction, FactionRelation relation)> asideRelations = new();

    public static void Begin()
    {
        if (Active || Current.Game == null) return;

        Active = true;
        gameStateIn = false;
        asideScenario = Current.Game.Scenario;
        asideInitData = Current.Game.InitData;
    }

    public static void End()
    {
        if (!Active) return;

        if (Current.Game != null)
        {
            if (temporaryFaction != null)
                RemoveTemporaryFaction(temporaryFaction);

            if (!gameStateIn)
            {
                Current.Game.Scenario = asideScenario;
                Current.Game.InitData = asideInitData;
            }
        }

        Reset();
    }

    public static void Reset()
    {
        Active = false;
        gameStateIn = false;
        simulationDepth = 0;
        asideScenario = null;
        asideInitData = null;
        temporaryFaction = null;
        asideRelations.Clear();
    }

    // The pages' InitData, wherever it currently is.
    public static GameInitData PageInitData => gameStateIn ? asideInitData : Current.Game?.InitData;

    public static void AddTemporaryFaction(Faction faction)
    {
        temporaryFaction = faction;
        if (!gameStateIn)
            Find.FactionManager.Add(faction);
    }

    public static void RemoveTemporaryFaction(Faction faction)
    {
        if (faction == null) return;

        if (gameStateIn)
        {
            // Already out of the game; its relations on the other factions were taken out with it.
            asideRelations.Clear();
        }
        else
        {
            Find.FactionManager.Remove(faction);
            Find.FactionManager.toRemove.Remove(faction);
        }

        if (PageInitData is { } initData && initData.playerFaction == faction)
            initData.playerFaction = null;

        if (temporaryFaction == faction)
            temporaryFaction = null;
    }

    // Wraps simulation run from the tick loop. Nested scopes are fine.
    public static SimulationScope EnterSimulation()
    {
        simulationDepth++;
        PutGameStateIn();
        return new SimulationScope();
    }

    public readonly struct SimulationScope : IDisposable
    {
        public void Dispose()
        {
            simulationDepth--;
            PutPageStateBackIfIdle();
        }
    }

    // Long events run inside LongEventHandler.LongEventsUpdate, except the work of an asynchronous event, which runs
    // on its own thread between frames. Page state comes back only when neither the tick loop nor such a thread runs.
    internal static void PutPageStateBackIfIdle()
    {
        if (simulationDepth > 0 || LongEventHandler.eventThread != null) return;
        PutPageStateIn();
    }

    internal static void PutGameStateIn()
    {
        if (!Active || gameStateIn || Current.Game == null) return;
        gameStateIn = true;

        SwapScenarioAndInitData();

        if (temporaryFaction != null)
        {
            var factionManager = Find.FactionManager;
            factionManager.allFactions.Remove(temporaryFaction);

            // FactionGenerator.NewGeneratedFaction gave every other faction a relation with it.
            foreach (var faction in factionManager.allFactions)
            {
                var relations = faction.relations;
                for (int i = relations.Count - 1; i >= 0; i--)
                {
                    if (relations[i].other != temporaryFaction) continue;
                    asideRelations.Add((faction, relations[i]));
                    relations.RemoveAt(i);
                }
            }
        }
    }

    internal static void PutPageStateIn()
    {
        if (!Active || !gameStateIn || Current.Game == null) return;
        gameStateIn = false;

        SwapScenarioAndInitData();

        if (temporaryFaction != null)
        {
            var factionManager = Find.FactionManager;
            if (!factionManager.allFactions.Contains(temporaryFaction))
                factionManager.allFactions.Add(temporaryFaction);

            foreach (var (faction, relation) in asideRelations)
                if (factionManager.allFactions.Contains(faction) && !faction.relations.Contains(relation))
                    faction.relations.Add(relation);
        }

        asideRelations.Clear();
    }

    private static void SwapScenarioAndInitData()
    {
        var game = Current.Game;
        (game.Scenario, asideScenario) = (asideScenario, game.Scenario);
        (game.InitData, asideInitData) = (asideInitData, game.InitData);
    }
}

[HarmonyLib.HarmonyPatch(typeof(LongEventHandler), nameof(LongEventHandler.LongEventsUpdate))]
static class FactionConfigFlowLongEvents
{
    static void Prefix()
    {
        if (FactionConfigFlow.Active && LongEventHandler.AnyEventNowOrWaiting)
            FactionConfigFlow.PutGameStateIn();
    }

    static void Finalizer()
    {
        if (FactionConfigFlow.Active)
            FactionConfigFlow.PutPageStateBackIfIdle();
    }
}
