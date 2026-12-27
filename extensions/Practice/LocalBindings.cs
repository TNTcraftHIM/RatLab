using RatLab.Practice;
using UnityEngine;

// This assembly is compiled separately. The four normal plugins do not reference these adapters.
namespace RatLab.API
{
    internal static class Round
    {
        internal static int Id { get; set; }
        public static bool Active
        {
            get
            {
                var game = GameManager.instance;
                if (!Room.Enabled || !game || !game.NetworkManagerReal || !game.NetworkManagerReal.IsHost)
                    return false;
                var net = game.NetworkManagerReal;
                return TrainingRules.Ready(net.IsHost, net.NetworkConfig.NetworkTransport is LocalOnly,
                    game.InTestModeVar.Value, net.ConnectedClientsIds.Count,
                    game.CurrentGameState.Value == GameState.InGame);
            }
        }
    }
    internal static class Panel
    {
        public static void Notify(string message) => Room.Toast(message);
        public static void Text(Rect rect, string message) => PracticeHud.Write(rect, message);
    }
}

namespace RatLab.Advanced
{
    internal static class Plugin { public static bool Active => API.Round.Active; }
    internal static class Session
    {
        public static Roster Members { get; } = new();
        public static Job Preference { get; set; } = Job.Trickster;
        public static bool Offered => false;
        public static Frame LobbyFrame(ulong player) => default;
        public static void Cycle() { }
    }
}

namespace RatLab.QoL
{
    internal static class Plugin
    {
        public static bool FasterRescue => API.Round.Active && Room.Quick;
        public static bool Sudoku => API.Round.Active;
    }
}
