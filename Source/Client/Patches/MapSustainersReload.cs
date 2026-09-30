using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches
{
    [HarmonyPatch(typeof(AmbientSoundManager), nameof(AmbientSoundManager.RecreateMapSustainers))]
    static class RetryMapSustainersWhenWorldNotReady
    {
        private const int MaxRetryAttempts = 40;
        private const float RetryIntervalSeconds = 0.5f;

        private static bool retryQueued;
        private static MultiplayerSession retrySession;
        private static bool retrying;

        static Exception Finalizer(Exception __exception)
        {
            if (__exception == null)
            {
                retryQueued = false;
                return null;
            }

            if (Multiplayer.Client == null)
                return __exception;

            if (retrying)
            {
                Log.Warning(
                    $"MP: RecreateMapSustainers failed again after the multiplayer reload finished, giving up until the next map switch. " +
                    $"Ambient map sound stays off. {DescribeWorldState()}: {__exception}");
                return null;
            }

            if (retryQueued && retrySession == Multiplayer.session)
                return null;

            Log.Warning(
                $"MP: RecreateMapSustainers failed during a multiplayer reload, retrying after load. " +
                $"{DescribeWorldState()}: {__exception}");

            retryQueued = true;
            retrySession = Multiplayer.session;
            OnMainThread.Enqueue(() => Retry(1));

            return null;
        }

        private static void Retry(int attempt)
        {
            if (!retryQueued || retrySession != Multiplayer.session)
                return;

            if (Multiplayer.Client == null || Find.CurrentMap == null)
            {
                retryQueued = false;
                return;
            }

            if (!CurrentMapTileResolves())
            {
                if (attempt < MaxRetryAttempts)
                {
                    OnMainThread.Schedule(() => Retry(attempt + 1), RetryIntervalSeconds);
                    return;
                }

                retryQueued = false;
                Log.Warning(
                    $"MP: giving up on the RecreateMapSustainers retry, the current map's planet tile still does not resolve after {attempt} attempts. " +
                    $"Ambient map sound stays off until the next map switch. {DescribeWorldState()}");
                return;
            }

            retryQueued = false;
            Log.Message($"MP: RecreateMapSustainers retry succeeded on attempt {attempt}. {DescribeWorldState()}");

            retrying = true;
            try
            {
                AmbientSoundManager.RecreateMapSustainers();
            }
            finally
            {
                retrying = false;
            }
        }

        private static bool CurrentMapTileResolves()
        {
            var map = Find.CurrentMap;
            if (map == null)
                return false;

            try
            {
                return map.TileInfo != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string DescribeWorldState()
        {
            return $"maps={Find.Maps?.Count ?? -1} worldGridTiles={Find.World?.grid?.TilesCount ?? -1}";
        }
    }
}
