using System;

namespace LuguanWang.Game
{
    internal sealed partial class MatchReader
    {
        private long _serviceManager;

        // A missing field/read is not a zero score. The result packet also has explicit
        // presence bits, including for matches where the player earned exactly zero.
        private static int? RatingField(Mono m, long obj, string field)
        {
            long address = m.FieldAddr(obj, field);
            return address != 0 && m.M.Bytes(address, 4) is byte[] bytes ? BitConverter.ToInt32(bytes, 0) : null;
        }

        private static (int After, int Change)? ReadSettlement(Mono m, long gameEntity)
        {
            long result = m.Obj(gameEntity, "<RatingChangeData>k__BackingField");
            if (result == 0 || m.ClassName(m.ClassOf(result)) != "BattlegroundsRatingChange" ||
                (m.Int(result, "HasNewRating") & 255) != 1 || (m.Int(result, "HasRatingChange") & 255) != 1 ||
                RatingField(m, result, "_NewRating") is not int after || after < 0 ||
                RatingField(m, result, "_RatingChange") is not int change || change > after) return null;
            return (after, change);
        }

        // NetCache is a runtime service, available in the lobby as well as during a game.
        // Resolve the current objects each time: the client replaces them on account changes.
        internal (int? Solo, int? Duos) ReadRatings()
        {
            var m = _mono;
            if (m == null || !_statics) return default;
            if (_serviceManager == 0)
                _serviceManager = m.ClassIn("Blizzard.T5.ServiceLocator", "Blizzard.T5.Services.ServiceManager");
            long runtime = m.StaticObj(_serviceManager, "s_runtimeServices");
            long target = m.Class("NetCache");
            if (runtime == 0 || target == 0) return default;
            foreach (long entry in m.ReferenceValues(m.Obj(runtime, "m_services")))
            {
                long service = m.Obj(entry, "<Service>k__BackingField");
                if (service == 0 || m.ClassOf(service) != target) continue;
                foreach (var pair in m.RefMap(m.Obj(service, "m_netCache"), 4096))
                {
                    long info = pair.Value;
                    if (info == 0 || m.ClassName(m.ClassOf(info)) != "NetCacheBaconRatingInfo") continue;
                    int? solo = RatingField(m, info, "<Rating>k__BackingField");
                    int? duos = RatingField(m, info, "<DuosRating>k__BackingField");
                    return (solo >= 0 ? solo : null, duos >= 0 ? duos : null);
                }
                break;
            }
            return default;
        }
    }
}
