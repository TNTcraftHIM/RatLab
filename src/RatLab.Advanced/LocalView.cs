using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本地输入和 HUD 只使用本轮发给当前角色的状态。</summary>
internal static class LocalView
{
    private static Frame _state;
    private static uint _epoch;
    private static float _receivedAt;
    private static bool Fresh => _epoch != 0 && _epoch == Session.Epoch &&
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
        if (_epoch != Session.Epoch || _state.Actor != frame.Actor)
            NativeHud.Reset();
        if (frame.Phase == Phase.Match && frame.CageSite != 0 &&
            (_state.CageSite != frame.CageSite || _epoch != Session.Epoch))
        {
            if (MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
            NativeHud.CageMoved(frame.CageSite);
        }
        _epoch = Session.Epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
    }

    // 等待新帧时，活鼠的上一招已经到期。离体的幽灵仍按原来的归位流程结算。
    private static bool SkillExpired(RatController rat) =>
        _state.RotationAt > 0 && rat.NetworkManager.ServerTime.Time >= _state.RotationAt;

    public static bool TryGetState(RatController rat, out Frame state)
    {
        state = _state;
        return Playing && Fresh && state.Phase == Phase.Match &&
            rat && rat.IsSpawned && rat.IsControlled && state.Actor == rat.NetworkObjectId && !SkillExpired(rat);
    }

    public static int CarryBoost(ChefController chef) =>
        Fresh && Playing && _state.Job == Job.Chef && _state.Actor == chef.NetworkObjectId &&
        chef.IsControlled && chef.HeldRat ? _state.CarryBoost : 0;

    public static bool CanMoveCage(ChefController chef) => AcceptInput && _state.Job == Job.Chef &&
        _state.MoveWait == 0 && chef && chef.IsControlled && chef.NetworkObjectId == _state.Actor &&
        GameManager.instance.GetControlledPlayerController() == chef && chef.CanControlCharacter();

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
        bool recall = _state.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(_state.Actor) &&
            !Recall.Pending(_state.Actor);
        if (chef.IsHoldingItem || (_state.Wait != 0 && !recall))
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
        if (!Playing || !(canvas.CurrentScreen is GameScreen) || !Fresh)
        {
            NativeHud.Hide();
            return;
        }

        var actor = game.GetControlledPlayerController();
        if (_state.Phase != Phase.Match || !actor || !actor.IsSpawned || actor.NetworkObjectId != _state.Actor)
        {
            NativeHud.Hide();
            return;
        }
        var state = _state;
        if (actor is RatController rat && SkillExpired(rat))
            state.Job = Job.None;
        NativeHud.Draw(actor, state, Time.unscaledTime - _receivedAt);
    }
}
