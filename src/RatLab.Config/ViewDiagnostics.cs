using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Config;

/// <summary>转场卡住时只记一次本机状态。不要重建角色、移动玩家或更改相机。</summary>
internal static class ViewDiagnostics
{
    private static float _nextSample;
    private static int _badSamples;
    private static bool _reported;

    internal static void Sample()
    {
        float now = Time.unscaledTime;
        if (now < _nextSample)
            return;
        _nextSample = now + 1f;
        var game = GameManager.instance;
        var canvas = GameCanvas.instance;
        if (!game || !game.IsSpawned || !game.NetworkManager || !game.NetworkManager.IsConnectedClient || !canvas ||
            game.CurrentGameState.Value is not (GameState.InLobby or GameState.InGame) ||
            canvas.CurrentScreen is not (GameScreen or PauseScreen))
        {
            _badSamples = 0;
            _reported = false;
            return;
        }

        var player = game.GetControlledPlayerController();
        var camera = GameCamera.instance;
        var body = player && player.IsSpawned ? player.CharacterController : null;
        float distance = body && camera ? Vector3.Distance(camera.transform.position, body.transform.position) : -1;
        bool transition = canvas.TransitionScreen && canvas.TransitionScreen.InTransition;
        bool suspect = !body || !camera || canvas.ShowLoadingScreen || transition ||
            (!camera.InFreeMode && (!(distance >= 0f) || distance > 15f));
        _badSamples = suspect ? _badSamples + 1 : 0;
        if (suspect ? _reported || _badSamples < 6 : !_reported)
            return;

        _reported = suspect;
        int local = 0;
        foreach (var actor in game.AllPlayerControllers)
            if (actor && actor.IsSpawned && actor.IsControlled)
                local++;
        Debug.LogWarning($"[RatLab.View] {(suspect ? "delayed" : "restored")} scene={SceneManager.GetActiveScene().name} " +
            $"state={game.CurrentGameState.Value} screen={canvas.CurrentScreen.GetType().Name} loading={canvas.ShowLoadingScreen} " +
            $"transition={transition} host={game.IsHost} controllers={game.AllPlayerControllers.Count} local={local} " +
            $"camera={(bool)camera} distance={distance:F1}");
    }
}
