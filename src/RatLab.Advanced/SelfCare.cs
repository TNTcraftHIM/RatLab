using UnityEngine;

namespace RatLab.Advanced;

internal enum CareState { Hidden, Ready, Busy, Moving, Hands, Healing }

internal static class SelfCare
{
    internal static float Seconds => TrapSnare.SelfSeconds;
    private const double Pulse = .15;
    private static uint _epoch;
    private static double _injury, _next;
    private static float _confirmed;
    private static double _confirmedAt;
    private static RatController _rat;
    private static GameScreen _screen;
    private static Vector3 _origin;
    internal static bool Active => _rat;
    internal static float Progress => GameManager.instance ?
        TrapSnare.CareProgress(GameManager.instance.GetControlledPlayerController() as RatController) : 0f;

    // 原生交互先读键并绘制进度。本人自疗只在没有别的动作占用时借用原版进度条。
    internal static void Draw(bool playing)
    {
        playing = playing && LocalView.HasRoles && TimingCheck.Ready && GameManager.instance;
        CaughtTrap.HandleInput(playing);
        Tick(playing);
        CareHint.Tick(playing);
        CareCheck.Tick(playing);
    }

    internal static void Reset()
    {
        Cancel();
        CareHint.Reset();
        CareCheck.Reset();
    }

    private static void Tick(bool playing)
    {
        var input = InputController.instance;
        if (!playing || (!Active && !input.GetInteractionStartTriggered(InteractionKey.Use2)) ||
            input.GetInteractionEndTriggered(InteractionKey.Use2) || !input.PlayerInput.actions["Interact_Use_2"].IsPressed())
        {
            Cancel();
            return;
        }

        var screen = GameCanvas.instance.CurrentScreen as GameScreen;
        var rat = GameManager.instance.GetControlledPlayerController() as RatController;
        if (State(rat) is not (CareState.Ready or CareState.Healing))
        {
            Cancel();
            return;
        }

        double now = rat.NetworkManager.ServerTime.Time;
        if (!Active)
        {
            _rat = rat;
            _screen = screen;
            _origin = rat.CharacterController.transform.position;
            _injury = TrapView.InjuryStart(rat);
            _epoch = Session.Epoch;
            _confirmed = Progress;
            _confirmedAt = now;
            Send(CareRequest.StartAction);
            _next = now + Pulse;
        }
        else if (now >= _next)
        {
            // 房主拒绝起手或心跳断掉后，不能让没有推进的旧按键一直占住读条。
            float current = Progress;
            if (current > _confirmed)
            {
                _confirmed = current;
                _confirmedAt = now;
            }
            else if (now - _confirmedAt >= .75)
            {
                Cancel();
                return;
            }
            Send(CareRequest.Hold);
            _next = now + Pulse;
        }

        // 本机房主也走同一个请求。只画房主确认过的进度，不能靠本机时间提前治愈。
        if (!Active)
            return;
        screen.StatusBarText.text = CareHint.Copy["trap.self-care"];
        screen.StatusBar.fillAmount = Progress;
        screen.StatusBar.transform.parent.localScale = Vector3.one;
    }

    internal static CareState State(RatController rat)
    {
        // 中毒时自己包扎不了，这一行改由 CareHint 显示倒计时和原因。
        if (!rat || !rat.IsSpawned || !rat.IsControlled || rat.IsStunnedOrDead() || TrapSnare.Caught(rat) ||
            !TrapView.Attached(rat) || TrapView.Poisoned(rat) || Duel.Contains(rat) || Gamble.Contains(rat))
            return CareState.Hidden;
        if (rat.HeldObject)
            return CareState.Hands;
        var input = InputController.instance;
        var screen = GameCanvas.instance ? GameCanvas.instance.CurrentScreen as GameScreen : null;
        var body = rat.CharacterController;
        // 手柄投出物品后已空手，PerformInteractions 仍会登记这次动作。
        if (!body || !body.enabled || !input || !input.PlayerInput || !rat.CanControlCharacter() ||
            !TrapSnare.CanTreatSelf(rat) || rat.LastInteractedInteractables.Count != 0 || !Available(screen, rat) ||
            Active && (_rat != rat || _screen != screen || _epoch != Session.Epoch || _injury != TrapView.InjuryStart(rat)))
            return CareState.Busy;
        if (!body.isGrounded || !rat.IsGroundedVar.Value || rat.moveTimer != 0f ||
            input.GetMove() != Vector2.zero || input.GetJumpStarted() ||
            Active && (body.transform.position - _origin).sqrMagnitude > .0001f)
            return CareState.Moving;
        // 同帧点按再松开的原版动作已从登记表移除，候选列表仍能看出这一按用在了哪里。
        foreach (var action in rat.PossibleInteractables)
            if (action && (action.InteractionKey == InteractionKey.Use2 || input.GetInteractionStartTriggered(action.InteractionKey)))
                return CareState.Busy;
        return Active ? CareState.Healing : CareState.Ready;
    }

    private static bool Available(GameScreen screen, PlayerController player) =>
        screen && screen.StatusBar && screen.StatusBarText && (!player || !player.GetCurrentInteractable()) &&
        (string.IsNullOrEmpty(screen.StatusBarText.text) || screen.StatusBarText.text == CareHint.Copy["trap.self-care"]);

    private static void Send(byte action)
    {
        var actor = _rat.NetworkObjectId;
        Session.RequestCare(actor, actor, _injury, action, 0);
    }

    internal static void Cancel()
    {
        var rat = _rat;
        var screen = _screen;
        _screen = null;
        _rat = null;
        if (rat && rat.IsSpawned && _epoch != 0 && _epoch == Session.Epoch)
            Session.RequestCare(rat.NetworkObjectId, rat.NetworkObjectId, _injury, CareRequest.Stop, 0);
        if (!screen)
            return;
        var player = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        if (!Available(screen, player))
            return;
        screen.StatusBarText.text = string.Empty;
        screen.StatusBar.fillAmount = 0f;
        screen.StatusBar.transform.parent.localScale = Vector3.zero;
    }
}
