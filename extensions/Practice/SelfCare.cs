using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal enum CareState { Hidden, Ready, Busy, Moving, Hands, Healing }

internal static class SelfCare
{
    internal const float Seconds = 8f;
    private static RatController _rat;
    private static GameScreen _screen;
    private static Vector3 _origin;
    internal static bool Active => _rat;
    internal static float Progress => GameManager.instance ?
        TrapSnare.CareProgress(GameManager.instance.GetControlledPlayerController() as RatController) : 0f;

    internal static void Tick(bool playing)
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

        var care = TrapSnare.CareFor(rat);
        if (!Active)
        {
            _rat = rat;
            _screen = screen;
            _origin = rat.CharacterController.transform.position;
        }
        else
            care.Advance(care.Progress + Time.deltaTime / Seconds, Seconds);
        if (care.Progress >= 1f)
        {
            Cancel();
            if (TrapSnare.TreatSelf(rat))
                Room.Refresh();
            return;
        }

        // GameScreen.Update 每帧先清空文字并绘制原版交互。只在 LateUpdate 借用空闲的进度条。
        screen.StatusBarText.text = Room.Lessons["trap.self-care"];
        screen.StatusBar.fillAmount = care.Progress;
        screen.StatusBar.transform.parent.localScale = Vector3.one;
    }

    internal static CareState State(RatController rat)
    {
        if (!rat || !rat.IsSpawned || !rat.IsControlled || rat.IsStunnedOrDead() || rat == CaughtTrap.Target ||
            TrapSnare.CareFor(rat) == null)
            return CareState.Hidden;
        if (rat.HeldObject)
            return CareState.Hands;
        var input = InputController.instance;
        var screen = GameCanvas.instance ? GameCanvas.instance.CurrentScreen as GameScreen : null;
        var body = rat.CharacterController;
        // 手柄投出物品后已空手，PerformInteractions 仍会登记这次动作。
        if (!body || !body.enabled || !input || !input.PlayerInput || !rat.CanControlCharacter() ||
            !TrapSnare.CanTreatSelf(rat) || rat.LastInteractedInteractables.Count != 0 || !Available(screen, rat) ||
            Active && (_rat != rat || _screen != screen))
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
        (string.IsNullOrEmpty(screen.StatusBarText.text) || screen.StatusBarText.text == Room.Lessons["trap.self-care"]);

    internal static void Cancel()
    {
        var screen = _screen;
        _screen = null;
        _rat = null;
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
