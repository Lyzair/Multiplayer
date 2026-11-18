using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using RimWorld.Planet;
using Verse;
using Verse.Profile;

namespace Multiplayer.Client.Saving;

public static class Loader
{
    public static void ReloadGame(List<int> mapsToLoad, bool changeScene, bool forceAsyncTime) => ReloadGame(mapsToLoad,
        changeScene, () =>
        {
            if (forceAsyncTime) Multiplayer.game.gameComp.asyncTime = true;
        });

    public static void ReloadGame(List<int> mapsToLoad, bool changeScene, Action customPostLoadAction)
    {
        var gameDoc = DataSnapshotToXml(Multiplayer.session.dataSnapshot, mapsToLoad);

        LoadPatch.gameToLoad = new TempGameData(gameDoc, Multiplayer.session.dataSnapshot.SessionData);
        TickPatch.replayTimeSpeed = TimeSpeed.Paused;

        if (changeScene)
        {
            LongEventHandler.QueueLongEvent(() =>
            {
                MemoryUtility.ClearAllMapsAndWorld();
                Current.Game = new Game
                {
                    InitData = new GameInitData
                    {
                        gameToLoad = "server"
                    }
                };

                LongEventHandler.ExecuteWhenFinished(() =>
                {
                    LongEventHandler.QueueLongEvent(() =>
                    {
                        PostLoad();
                        customPostLoadAction();
                    }, "MpSimulating", false, null);
                });
            }, "Play", "MpLoading", true, null);
        }
        else
        {
            LongEventHandler.QueueLongEvent(() =>
            {
                SaveLoad.LoadInMainThread(LoadPatch.gameToLoad);
                PostLoad();
                customPostLoadAction();
            }, "MpLoading", false, null);
        }
    }

    private static void PostLoad()
    {
        // If the client gets disconnected during loading
        if (Multiplayer.Client == null) return;

        Multiplayer.session.dataSnapshot = Multiplayer.session.dataSnapshot with
        {
            CachedAtTime = TickPatch.Timer
        };

        Multiplayer.session.replayTimerStart = TickPatch.Timer;

        Multiplayer.game.ChangeRealPlayerFaction(
            Find.FactionManager.GetById(Multiplayer.session.myFactionId) ?? Multiplayer.WorldComp.spectatorFaction
        );
        Multiplayer.game.myFactionLoading = null;

        RestoreCurrentMap();

        Multiplayer.AsyncWorldTime.cmds = new Queue<ScheduledCommand>(
            Multiplayer.session.dataSnapshot.MapCmds.GetValueSafe(ScheduledCommand.Global) ?? []);
        // Map cmds are added in MapAsyncTimeComp.FinalizeInit
    }

    // Multifaction join points drop currentMapIndex (SaveLoad.CreateGameDataSnapshot), so the game loads with no current
    // map. A fresh joiner is a spectator and picks a faction (FactionSidebar sets the map), but a client that loads
    // straight into its faction (rejoin, "Try resync") or a host loading a multifaction replay would sit on the world
    // view with its own map unreachable. Put it back on the map it last reported viewing, else its faction's home map.
    // Local view state only; VTRSync is suspended here and reports the map once simulation finishes.
    private static void RestoreCurrentMap()
    {
        if (Find.CurrentMap != null || !Multiplayer.GameComp.multifaction) return;
        if (VTRSync.lastMovedToMapId == VTRSync.WorldMapId) return;

        var faction = Multiplayer.RealPlayerFaction;
        if (faction == null || faction == Multiplayer.WorldComp.spectatorFaction) return;

        var map = Find.Maps.FirstOrDefault(m => m.uniqueID == VTRSync.lastMovedToMapId)
                  ?? Find.Maps.FirstOrDefault(m => m.ParentFaction == faction && !m.IsPocketMap);
        if (map == null) return;

        Current.Game.CurrentMap = map;
        Find.World.renderer.wantedMode = WorldRenderMode.None;
    }

    private static XmlDocument DataSnapshotToXml(GameDataSnapshot dataSnapshot, List<int> mapsToLoad)
    {
        XmlDocument gameDoc = ScribeUtil.LoadDocument(dataSnapshot.GameData);
        XmlNode gameNode = gameDoc.DocumentElement["game"];

        foreach (int map in mapsToLoad)
        {
            using XmlReader reader = XmlReader.Create(new MemoryStream(dataSnapshot.MapData[map]));
            XmlNode mapNode = gameDoc.ReadNode(reader);
            gameNode["maps"].AppendChild(mapNode);
        }

        return gameDoc;
    }
}
