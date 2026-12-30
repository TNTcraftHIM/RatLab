using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class SelfCare
{
    internal const float Seconds = 8f;
    private static RatController _rat;
    private static GameScreen _screen;
    private static Vector3 _origin;
    private static float _started;

    internal static bool Active => _rat;
    internal static float Progress => Active ? Mathf.Clamp01((Time.time - _started) / Seconds) : 0f;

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
        if (!Ready(rat, input) || !Available(screen, rat) || (Active && _screen != screen))
        {
            Cancel();
            return;
        }

        if (!Active)
        {
            _rat = rat;
            _screen = screen;
            _origin = rat.CharacterController.transform.position;
            _started = Time.time;
        }
        float progress = Progress;
        if (progress >= 1f)
        {
            Cancel();
            if (TrapSnare.TreatSelf(rat))
                Room.Refresh();
            return;
        }

        // GameScreen.Update 每帧先清空文字并绘制原版交互。只在 LateUpdate 借用空闲的进度条。
        screen.StatusBarText.text = Room.Lessons["trap.self-care"];
        screen.StatusBar.fillAmount = progress;
        screen.StatusBar.transform.parent.localScale = Vector3.one;
    }

    private static bool Ready(RatController rat, InputController input)
    {
        // 手柄投出物品后已空手，PerformInteractions 仍会登记这次动作。
        if (!rat || !rat.IsSpawned || !rat.CanControlCharacter() || rat.HeldObject || rat.LastInteractedInteractables.Count != 0)
            return false;
        // 同帧点按再松开的原版动作已从登记表移除，候选列表仍能看出这一按用在了哪里。
        foreach (var action in rat.PossibleInteractables)
            if (action && (action.InteractionKey == InteractionKey.Use2 || input.GetInteractionStartTriggered(action.InteractionKey)))
                return false;
        var body = rat.CharacterController;
        return body && body.enabled && body.isGrounded && rat.IsGroundedVar.Value && rat.moveTimer == 0f &&
            input.GetMove() == Vector2.zero && !input.GetJumpStarted() &&
            (!Active || (_rat == rat && (body.transform.position - _origin).sqrMagnitude <= .0001f)) &&
            TrapSnare.CanTreatSelf(rat);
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
