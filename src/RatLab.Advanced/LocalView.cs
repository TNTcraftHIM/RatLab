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

    internal static double ChefStormUntil
    {
        get
        {
            var game = GameManager.instance;
            if (!game || !Fresh || _state.Phase != Phase.Match || _state.Job != Job.Chef ||
                game.CurrentGameState.Value != GameState.InGame)
                return 0;
            double until = game.IsHost ? Powers.StormUntil : _state.StormUntil;
            if (!PowerRules.InStorm(game.NetworkManager.ServerTime.Time, until))
                return 0;
            return game.GetControlledPlayerController() is ChefController chef && chef.NetworkObjectId == _state.Actor
                ? until : 0;
        }
    }

    public static void Receive(Frame frame)
    {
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
            RatLab.API.Panel.Notify($"鼠笼已移至{CageMove.Name(frame.CageSite)}");
        }
        _epoch = Session.Members.Epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
    }

    public static bool TryGetState(RatController rat, out Frame state)
    {
        state = _state;
        var game = GameManager.instance;
        return game && game.CurrentGameState.Value == GameState.InGame &&
            game.GameModeVar.Value == GameMode.Versus && Fresh && state.Phase == Phase.Match &&
            rat && rat.IsSpawned && rat.IsControlled && state.Actor == rat.NetworkObjectId;
    }

    public static bool UtilityPressed() => Fresh && _state.Phase == Phase.Match && _state.Job == Job.Chef &&
        GameCanvas.instance && GameCanvas.instance.CurrentScreen is GameScreen &&
        InputController.instance && InputController.instance.GetKeyDown(Key.G) &&
        GameManager.instance.GetControlledPlayerController() is ChefController chef && chef.NetworkObjectId == _state.Actor &&
        chef.CanControlCharacter() &&
        (Bait.HoldingCheese(chef) ? _state.BaitWait <= 0 :
            !chef.IsHoldingItem && _state.MoveWait == 0 && Listening.CageDistance(chef) <= Balance.CageMoveReach);

    public static bool ActionPressed()
    {
        if (!Fresh || _state.Phase != Phase.Match || !GameCanvas.instance ||
            !(GameCanvas.instance.CurrentScreen is GameScreen) || !InputController.instance)
            return false;

        if (_state.Job == Job.Medium && InputController.instance.GetTauntTriggered())
        {
            var ghost = GameManager.instance.GetControlledPlayerController() as GhostController;
            return ghost && ghost.NetworkObjectId == _state.Actor && ghost.CanControlCharacter();
        }

        if (_state.Job != Job.Chef || !InputController.instance.GetSprintStarted())
            return false;

        if (!(GameManager.instance.GetControlledPlayerController() is ChefController chef) ||
            !chef.CanControlCharacter() || chef.NetworkObjectId != _state.Actor)
            return false;

        if (chef.IsHoldingItem || Listening.CageDistance(chef) <= Listen.SafeRadius || _state.Wait != 0)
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
        if (game.CurrentGameState.Value != GameState.InGame || !(canvas.CurrentScreen is GameScreen) || !Fresh)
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
        if (_state.Phase != Phase.Match || !actor || !actor.IsSpawned || actor.NetworkObjectId != _state.Actor
            || _state.Job is Job.None or Job.Ghost)
        {
            NativeHud.Hide();
            return;
        }
        NativeHud.Draw(actor, _state, Time.unscaledTime - _receivedAt);
    }
}
