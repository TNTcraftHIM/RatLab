using RatLab.Practice;
using UnityEngine;

// This assembly is compiled separately. The four normal plugins do not reference these adapters.
namespace RatLab.API
{
    internal static class Round
    {
        internal static int Id { get; set; }

        public static PlayerController ControlledPlayer(ulong clientId)
        {
            var player = Active ? GameManager.instance.GetControlledPlayerController() : null;
            return player && player.IsSpawned && player.OwnerClientId == clientId ? player : null;
        }

        public static bool Active
        {
            get
            {
                var game = GameManager.instance;
                if (!Room.Enabled || !game || !game.NetworkManagerReal || !game.NetworkManagerReal.IsHost)
                    return false;
                var net = game.NetworkManagerReal;
                // 锁机专项需暂时关闭原生测试标志，才能读取正式的已揭晓任务；仍须通过全部本地隔离检查。
                return TrainingRules.Ready(net.IsHost, net.NetworkConfig.NetworkTransport is LocalOnly,
                    game.InTestModeVar.Value || RoomChecks.TestingGoalLock, net.ConnectedClientsIds.Count,
                    game.CurrentGameState.Value == GameState.InGame);
            }
        }
    }
    internal static class Panel
    {
        public static void Notify(string message) => Room.Toast(message);
    }
}

namespace RatLab.Advanced
{
    internal static class Plugin
    {
        public static bool Active => API.Round.Active;
        public static bool MovingCage => Room.Current == Course.Listening;
        public static bool BreathEnabled => true;
        public static bool ExtraTasks => false;
        public static int GoalLockSeconds { get; set; }
    }
    internal static class Session
    {
        public static uint Epoch { get; set; }
        public static ChefStyle Style { get; set; }
        public static void Emit(Cast cast, ulong? recipient = null)
        {
            if (!recipient.HasValue || recipient == GameManager.instance.NetworkManagerReal.LocalClientId)
                FieldEffects.Play(cast);
        }
        // 练习房本人就是房主，发起分身直接走原版嘲讽事件。
        public static void RequestDecoy(float yaw) => throw new System.InvalidOperationException("Solo room has no remote client.");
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
