using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace LuguanWang.BepInEx
{
    /// <summary>
    /// Read-only bridge between the game-local plugin and the desktop overlay.
    /// It deliberately exposes a small, version-tolerant snapshot and never calls
    /// game methods that mutate state or sends input to the client.
    /// </summary>
    internal sealed class ReadOnlyStateBridge
    {
        private readonly Action<string> _log;
        private readonly Assembly _client;
        private readonly BindingFlags _flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public ReadOnlyStateBridge(Action<string> log)
        {
            _log = log;
            _client = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "Assembly-CSharp", StringComparison.OrdinalIgnoreCase));
        }

        public string Snapshot()
        {
            try
            {
                object state = Singleton("GameState");
                object mgr = Singleton("GameMgr");
                var fields = new List<string>
                {
                    "ok=1",
                    "plugin=readonly",
                    "phase=" + Clean(Read(state, "CurrentPhase", "Phase", "GamePhase")),
                    "turn=" + Clean(Read(state, "CurrentTurn", "Turn", "GameTurn")),
                    "spectator=" + Bool(Read(mgr, "IsSpectator", "Spectator")),
                    "reconnecting=" + Bool(Read(Singleton("ReconnectMgr"), "IsReconnectingToGame", "IsRestoringGameStateFromDatabase"))
                };

                object entity = Call(state, "GetGameEntity");
                object rating = Read(entity, "RatingChangeData");
                AddIfPresent(fields, "rating", Read(rating, "Rating", "NewRating"));
                AddIfPresent(fields, "ratingChange", Read(rating, "RatingChange"));

                int board = Count(Read(state, "Board", "PlayerBoard", "FriendlyBoard"));
                int hand = Count(Read(state, "Hand", "PlayerHand", "FriendlyHand"));
                if (board >= 0) fields.Add("boardCount=" + board);
                if (hand >= 0) fields.Add("handCount=" + hand);
                return string.Join(";", fields);
            }
            catch (Exception ex)
            {
                _log?.Invoke("Read-only snapshot failed: " + ex.GetBaseException().Message);
                return "ok=0;plugin=readonly;error=" + Clean(ex.GetBaseException().Message);
            }
        }

        private object Singleton(string typeName)
        {
            Type type = _client?.GetType(typeName);
            if (type == null) return null;
            MethodInfo method = type.GetMethod("Get", _flags, null, Type.EmptyTypes, null);
            return method?.Invoke(null, null);
        }

        private object Call(object value, string name)
        {
            if (value == null) return null;
            return value.GetType().GetMethod(name, _flags, null, Type.EmptyTypes, null)?.Invoke(value, null);
        }

        private object Read(object value, params string[] names)
        {
            if (value == null) return null;
            Type type = value.GetType();
            foreach (string name in names)
            {
                try
                {
                    PropertyInfo property = type.GetProperty(name, _flags);
                    if (property != null) return property.GetValue(value, null);
                    FieldInfo field = type.GetField(name, _flags);
                    if (field != null) return field.GetValue(value);
                }
                catch { }
            }
            return null;
        }

        private static int Count(object value)
        {
            if (value is ICollection collection) return collection.Count;
            if (value is IEnumerable enumerable)
            {
                int count = 0;
                foreach (object _ in enumerable) count++;
                return count;
            }
            return -1;
        }

        private static void AddIfPresent(List<string> fields, string name, object value)
        {
            if (value != null) fields.Add(name + "=" + Clean(value));
        }

        private static string Bool(object value)
        {
            return value is bool b ? (b ? "1" : "0") : "?";
        }

        private static string Clean(object value)
        {
            return (value == null ? "?" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "?")
                .Replace(';', '_').Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
