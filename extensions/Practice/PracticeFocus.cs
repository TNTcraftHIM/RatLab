using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RatLab.API;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace RatLab.Practice;

// 只接管从本机练习画面打开的暂停页。普通 Esc、设置页和联网时钟仍由原版管理。
[HarmonyPatch]
internal static class PracticeFocus
{
#if RATLAB_TEST_ROOM
    private static readonly bool Checking = Room.HasArg("-ratlab-test-room-check");
#else
    private static readonly bool Checking = Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-hub-check");
#endif
    private static PauseScreen _pause;
    private static GameObject _layout;
    private static CursorLockMode _lockState;
    private static bool _visible;
    private static float _rate;
    private static int _blockedFrame = -1;

    // Unity 对象销毁后仍须归还速率。
    private static bool Owned => !ReferenceEquals(_pause, null);
    internal static bool Blocked => Owned || Time.frameCount == _blockedFrame;
    internal static bool Focused => Checking || Application.isFocused;

    private static bool Ready(GameCanvas canvas) =>
        canvas && !canvas.ShowLoadingScreen && !(TransitionScreen.instance && TransitionScreen.instance.InTransition) &&
        !(canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy) &&
        GameManager.instance && GameManager.instance.CurrentGameState != null && Round.Active;

    internal static bool Begin()
    {
        var canvas = GameCanvas.instance;
        if (Owned || !Ready(canvas) || canvas.CurrentScreen is not GameScreen || !InputController.instance)
            return false;
        var pause = canvas.GetScreen<PauseScreen>();
        var layout = pause && pause.StartGameButton ? pause.StartGameButton.transform.parent : null;
        if (!layout || layout.parent != pause.transform || !layout.gameObject.activeSelf)
        {
            Room.Trace("Practice menu unavailable: missing native pause layout.");
            return false;
        }

        _pause = pause;
        _layout = layout.gameObject;
        _rate = Time.timeScale;
        _lockState = Cursor.lockState;
        _visible = Cursor.visible;
        _blockedFrame = Time.frameCount;
        try
        {
            canvas.SetScreen(pause);
            _layout.SetActive(false);
            if (EventSystem.current)
                EventSystem.current.SetSelectedGameObject(null);
            // 仅在 LocalOnly 单人餐厅冻结物理、Time.time 和关卡的 deltaTime。
            Time.timeScale = 0f;
            ShowPointer();
            return true;
        }
        catch
        {
            End();
            throw;
        }
    }

    internal static void End()
    {
        if (!Owned)
            return;
        var pause = _pause;
        _pause = null;
        _blockedFrame = Time.frameCount;
        if (Time.timeScale == 0f)
            Time.timeScale = _rate;
        if (_layout)
            _layout.SetActive(true);
        _layout = null;

        // 返厅、切屏或销毁时只归还自己借用的对象，不覆盖原版已切换的页面。
        var canvas = GameCanvas.instance;
        if (!canvas || !pause || canvas.CurrentScreen != pause || !canvas.GetScreen<GameScreen>())
            return;
        canvas.SetScreen<GameScreen>();
        Cursor.lockState = _lockState;
        Cursor.visible = _visible;
        if (GameCamera.instance && GameCamera.instance.InFreeMode)
            canvas.MyCanvas.enabled = false;
        if (Ready(canvas) && InputController.instance)
            ReleaseInputs(GameManager.instance.GetControlledPlayerController(), InputController.instance.PlayerInput);
    }

    // 暂停期间原版不会处理松开的那一帧。恢复前按实际绑定补收冲刺和长按读条。
    private static void ReleaseInputs(PlayerController player, PlayerInput input)
    {
        if (!player || !player.IsSpawned || !player.IsControlled || !input)
            return;
        if (player is RatController rat && rat.IsSprinting && !input.actions["Sprint"].IsPressed())
            rat.IsSprinting = false;
        var active = player.LastInteractedInteractables;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var item = active[i];
            if (!item || !item.IsSpawned || item.InteractionType != InteractionType.Status_RequireInteraction ||
                !item.IsTimingVar.Value || item.InteractingPlayer != player)
                continue;
            string action = item.InteractionKey switch
            {
                InteractionKey.LeftMouseButton => "Interact_LMB",
                InteractionKey.RightMouseButton => "Interact_RMB",
                InteractionKey.Use2 => "Interact_Use_2",
                _ => "Interact_Use"
            };
            if (input.actions[action].IsPressed())
                continue;
            item.StopInteract(player);
            active.RemoveAt(i);
        }
    }

    private static bool Retain(GameCanvas canvas)
    {
        if (_pause && Ready(canvas) && canvas.CurrentScreen == _pause && InputController.instance)
            return true;
        PracticeHub.Close();
        return false;
    }

    internal static void Tick()
    {
        var canvas = GameCanvas.instance;
        var input = InputController.instance;
        if (Owned ? !Retain(canvas) : !input || !Ready(canvas) || canvas.CurrentScreen is not GameScreen)
            return;
        if (!Focused || _blockedFrame == Time.frameCount)
            return;
        var key = ReadKey(input);
#if RATLAB_TEST_ROOM
        if (Owned)
            TestHub.ReadPointer(key == Key.None && !input.CurrentSchemeIsController);
#endif
        if (key == Key.R)
            _blockedFrame = Time.frameCount;
        if (key != Key.None)
            PracticeHub.KeyDown(key);
    }

    private static Key ReadKey(InputController input)
    {
        if (input.GetKeyDown(Key.H))
            return Key.H;
        if (input.GetKeyDown(Key.R))
            return Key.R;
        if (!Owned)
            return Key.None;
#if RATLAB_TEST_ROOM
        if (!PracticeHub.PickingTarot)
        {
            if (input.GetKeyDown(Key.Digit1))
                return Key.Digit1;
            if (input.GetKeyDown(Key.Digit2))
                return Key.Digit2;
            if (input.GetKeyDown(Key.Digit3))
                return Key.Digit3;
        }
#endif

        // 方向键和左摇杆在课内仍然移动，Select/View 留给原版任务单。
        var pad = Gamepad.current;
        bool Down(Key key, ButtonControl first, ButtonControl second = null) =>
            input.GetKeyDown(key) || first?.wasPressedThisFrame == true || second?.wasPressedThisFrame == true;
        if (Down(Key.Escape, pad?.buttonEast, pad?.startButton))
            return Key.Escape;
        if (Down(Key.UpArrow, pad?.dpad.up, pad?.leftStick.up))
            return Key.UpArrow;
        if (Down(Key.DownArrow, pad?.dpad.down, pad?.leftStick.down))
            return Key.DownArrow;
        if (Down(Key.LeftArrow, pad?.dpad.left, pad?.leftStick.left))
            return Key.LeftArrow;
        if (Down(Key.RightArrow, pad?.dpad.right, pad?.leftStick.right))
            return Key.RightArrow;
        if (Down(Key.PageUp, pad?.leftShoulder))
            return Key.PageUp;
        if (Down(Key.PageDown, pad?.rightShoulder))
            return Key.PageDown;
        return Down(Key.Enter, pad?.buttonSouth) || input.GetKeyDown(Key.NumpadEnter) ? Key.Enter : Key.None;
    }

    internal static void LateTick()
    {
        var canvas = GameCanvas.instance;
        if (!Owned || !Retain(canvas))
            return;
        if (GameCamera.instance && GameCamera.instance.InFreeMode)
            canvas.MyCanvas.enabled = true;
        ShowPointer();
    }

    private static void ShowPointer()
    {
        if (!Focused || InputController.instance.CurrentSchemeIsController)
            return;
        if (Cursor.lockState != CursorLockMode.None)
            Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible)
            Cursor.visible = true;
    }

    // 原版会每帧重开隐藏的返厅按钮并重排导航。把手柄定位和取消键交给目录。
    [HarmonyPrefix, HarmonyPatch(typeof(PauseScreen), "Update")]
    private static bool PauseButtons(PauseScreen __instance) => __instance != _pause;

    [HarmonyPrefix, HarmonyPatch(typeof(GameCanvas), "UpdateUIForController")]
    private static bool ControllerCursor() => !Owned;

    // 暂停时不能累加第三人称转向和震屏。
    [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static bool Camera() => !Owned;

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetLook)), HarmonyPriority(Priority.Last)]
    private static void Look(ref Vector2 __result)
    {
        if (Blocked)
            __result = Vector2.zero;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetMove)), HarmonyPriority(Priority.Last)]
    private static void Move(ref Vector2 __result) => Look(ref __result);

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetKeyDown))]
    private static void TestKeys(Key key, ref bool __result)
    {
        if (Blocked && key is Key.Home or Key.Delete or Key.F1 or Key.F7 or Key.F12)
            __result = false;
    }

    // 不禁用 PlayerInput，原版 EventSystem 继续接收鼠标。按键确认只交给目录一次，
    // 否则 CustomButton.LateUpdate 还会点中鼠标悬停的另一行。关闭当帧也拦住开枪等动作。
    [HarmonyPatch]
    private static class GameplayButtons
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            foreach (string name in new[]
            {
                nameof(InputController.GetInteractionStartTriggered), nameof(InputController.GetInteractionEndTriggered),
                nameof(InputController.GetPauseTriggered), nameof(InputController.SubmitTriggered),
                nameof(InputController.GetJumpStarted), nameof(InputController.GetJumpEnded), nameof(InputController.GetTauntTriggered),
                nameof(InputController.GetSprintStarted), nameof(InputController.GetSprintEnded), nameof(InputController.GetSprint),
                nameof(InputController.GetShowTodo), nameof(InputController.GetEmoteTriggered),
                nameof(InputController.GetMouseButtonPressed), nameof(InputController.GetMouseButtonDown),
                nameof(InputController.GetProneTriggered), nameof(InputController.GetCrouchTriggered), nameof(InputController.ToggleFlashlightTriggered)
            })
                yield return AccessTools.Method(typeof(InputController), name);
        }

        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Consume(ref bool __result)
        {
            if (Blocked)
                __result = false;
        }
    }
}
