namespace Multiplayer.Common
{
    /// <summary>
    /// Compares where two peers' game clocks stood within one sync window. Peers that executed the same timer ticks
    /// but advanced a map (or the world) from a different game tick, or by a different number of ticks, have a clock
    /// offset: one side ran while the other was paused. Their random states then differ too, but reporting that as
    /// "Wrong random state" hides the cause, so this check runs first.
    /// </summary>
    public static class SyncClockCheck
    {
        /// <param name="scope">"on map N" / "for the world"</param>
        /// <param name="firstTick">Game tick after the first tick in the window, -1 when none ran or unknown</param>
        /// <param name="tickCount">Number of ticks run in the window</param>
        public static string Compare(string scope, int firstTick, int tickCount, int otherFirstTick, int otherTickCount)
        {
            if (firstTick < 0 || otherFirstTick < 0)
                return null;

            if (firstTick != otherFirstTick)
                return $"Game clock offset {scope}: tick {firstTick} != {otherFirstTick} in the same sync window " +
                       $"({firstTick - otherFirstTick:+#;-#;0} ticks, a pause/resume one side saw alone - not an RNG divergence)";

            if (tickCount != otherTickCount)
                return $"Game clock rate differs {scope}: {tickCount} != {otherTickCount} ticks from tick {firstTick} " +
                       "in the same sync window (one side paused or ran at another speed - not an RNG divergence)";

            return null;
        }
    }
}
