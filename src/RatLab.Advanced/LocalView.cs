using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

/// <summary>本地输入和 HUD 只使用本轮发给当前角色的状态。</summary>
internal static class LocalView
{
    private static Frame _state;
    private static uint _epoch;
    private static float _receivedAt;
    private static bool Fresh => _epoch != 0 && _epoch == Session.Members.Epoch &&
        Time.unscaledTime - _receivedAt < 1.6f;
    private static bool Playing => GameManager.instance &&
        GameManager.instance.CurrentGameState.Value == GameState.InGame &&
        GameManager.instance.GameModeVar.Value == GameMode.Versus &&
        GameManager.instance.CurrentGameResult.Value == GameResult.None;
    private static bool AcceptInput => Fresh && _state.Phase == Phase.Match && Playing &&
        GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen &&
        GameCanvas.instance.CurrentScreen is GameScreen && InputController.instance;

    public static void Receive(Frame frame)
    {
        if (frame.Phase == Phase.Match)
            Tuning.Current = frame.Tuning;
        if (frame.Phase != Phase.Match)
            FieldEffects.Clear();
        Restaurant.Apply(frame.Phase == Phase.Match ? frame.Layout : 0);
        if (_epoch != Session.Members.Epoch || _state.Actor != frame.Actor)
            NativeHud.Reset();
        if (frame.Phase == Phase.Match && frame.CageSite != 0 &&
            (_state.CageSite != frame.CageSite || _epoch != Session.Members.Epoch))
        {
            if (MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
            NativeHud.CageMoved(frame.CageSite);
        }
        _epoch = Session.Members.Epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
    }

    public static bool TryGetState(RatController rat, out Frame state)
    {
        state = _state;
        return Playing && Fresh && state.Phase == Phase.Match &&
            rat && rat.IsSpawned && rat.IsControlled && state.Actor == rat.NetworkObjectId;
    }

    public static bool UtilityPressed() => AcceptInput && _state.Job == Job.Chef &&
        _state.MoveWait == 0 && InputController.instance.GetKeyDown(Key.G) &&
        GameManager.instance.GetControlledPlayerController() is ChefController chef && chef.NetworkObjectId == _state.Actor &&
        chef.CanControlCharacter() && !chef.IsHoldingItem && Listening.CageDistance(chef) <= Balance.CageMoveReach;

    // 原版在 RatController.Update 里先转镜头再读嘲讽。等本帧 Update 完成再读取本人的水平角。
    public static void SendDecoy()
    {
        if (_state.Job != Job.Trickster || !AcceptInput || GameManager.instance.IsHost ||
            !InputController.instance.GetTauntTriggered())
            return;
        if (GameManager.instance.GetControlledPlayerController() is RatController rat && rat.IsOwner &&
            TryGetState(rat, out _) && rat.CanControlCharacter() && rat.FirstPersonCameraPosition)
            Session.RequestDecoy(rat.FirstPersonCameraPosition.eulerAngles.y);
    }

    public static bool ActionPressed()
    {
        if (!AcceptInput)
            return false;

        if (_state.Job == Job.Medium && InputController.instance.GetTauntTriggered())
        {
            var ghost = GameManager.instance.GetControlledPlayerController() as GhostController;
            return ghost && ghost.NetworkObjectId == _state.Actor && ghost.CanControlCharacter();
        }

        if (_state.Job != Job.Chef || _state.Style == ChefStyle.None || !InputController.instance.GetSprintStarted())
            return false;

        if (!(GameManager.instance.GetControlledPlayerController() is ChefController chef) ||
            !chef.CanControlCharacter() || chef.NetworkObjectId != _state.Actor)
            return false;

        if (_state.HuntPhase == 1)
            return false;
        if (chef.IsHoldingItem || _state.Wait != 0)
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    public static void Draw()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (!canvas || !game || canvas.ShowLoadingScreen)
        {
            NativeHud.Hide();
            return;
        }
        if (Session.Offered && game.GameModeVar.Value == GameMode.Versus)
        {
            var screen = canvas.CurrentScreen;
            if (screen is GameScreen || screen is LobbySettingsScreen || screen is CustomizationScreen)
            {
                var frame = game.IsHost ? Session.LobbyFrame() : _state;
                bool synced = game.IsHost || (Fresh && frame.Phase == Phase.Lobby);
                NativeHud.Lobby(frame, synced);
            }
            else
                NativeHud.Hide();
            return;
        }
        if (!Playing || !(canvas.CurrentScreen is GameScreen) || !Fresh)
        {
            NativeHud.Hide();
            return;
        }

        if (_state.Phase == Phase.Off)
        {
            NativeHud.Off();
            return;
        }
        var actor = game.GetControlledPlayerController();
        if (_state.Phase != Phase.Match || !actor || !actor.IsSpawned || actor.NetworkObjectId != _state.Actor)
        {
            NativeHud.Hide();
            return;
        }
        NativeHud.Draw(actor, _state, Time.unscaledTime - _receivedAt);
    }
}
