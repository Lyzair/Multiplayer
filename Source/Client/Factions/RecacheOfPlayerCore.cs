#nullable enable
using System.Collections.Generic;

namespace Multiplayer.Client.Factions
{
    /// Game-free decision of RecacheFactionsKeepsOfPlayer. Unit-tested.
    public static class RecacheOfPlayerCore
    {
        /// Faction.OfPlayer after FactionManager.RecacheFactions. Vanilla's pick (the first player faction of the list)
        /// stands outside a session, while a game is loading (SaveLoad relies on it) and when there was no player
        /// faction before or the recache is due to its removal. In every other case the faction context stays.
        public static T? Resolve<T>(bool inSession, bool scribing, T? before, T? recached, ICollection<T> factions) where T : class
        {
            if (!inSession || scribing || before == null || !factions.Contains(before))
                return recached;

            return before;
        }
    }
}
