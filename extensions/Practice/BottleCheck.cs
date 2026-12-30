using System;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 一瓶只抽一次。时间取自原版累计推力，松手、换鼠或切设备都不能延长或重抽。
internal static class BottleCheck
{
    private static readonly System.Random Draw = new();
    private static PushableBottle _tourBottle;
    private static Action _restore;
    private static bool _used;
    private static BottleTiming _timing;
    private static RatController _actor;
    private static InputActionAsset _actions;
    private static bool _gamepad, _dirty;
    private static ButtonControl _button;
    private static string _key;

    internal static void Tick()
    {
        bool tour = !ReorderLab.Requested && Room.Current == Course.Layout && !VariantLesson.Active && !PhoneRelay.Active;
        if (Room.LegacyChecks || !tour && !ReorderLab.Scoring)
            return;
        var canvas = GameCanvas.instance;
        var input = InputController.instance;
        if (!Room.Ready || !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen screen ||
            (canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy) ||
            (TransitionScreen.instance && TransitionScreen.instance.InTransition) || !PracticeFocus.Focused ||
            PracticeFocus.Blocked || PracticeHub.Open || !input || !input.PlayerInput || input.GetShowTodo() ||
            (screen.EmoteMenu && screen.EmoteMenu.IsActive) || GoalLock.Remaining > 0)
        {
            Hide();
            return;
        }
        if (tour && !_tourBottle)
        {
            _tourBottle = Object.FindAnyObjectByType<PushableBottle>();
            if (_tourBottle && _tourBottle.IsSpawned)
                _restore = SaveTourBottle(_tourBottle);
        }
        BottleCheckHud.Tick();
        if (_timing?.Done == true)
            return;

        var game = GameManager.instance;
        if (game.GetControlledPlayerController() is not RatController rat || !rat.CanControlCharacter() ||
            rat.IsHeldByChef || rat.IsStunnedOrDead() || rat.GetCurrentInteractable() is not PushableBottle bottle ||
            !bottle.IsSpawned || bottle.IsCompleted || (!tour && !ServiceTask.Revealed(GameGoal.PushBottle)))
        {
            if (_button != null)
                Hide();
            return;
        }
        _used |= tour && bottle == _tourBottle;
        if (bottle.FillAmountVar.Value < BottleTiming.Trigger)
        {
            if (_button != null)
                Hide();
            return;
        }

        _timing ??= new BottleTiming();
        bool changed = Bind(rat, input.PlayerInput.actions, input.CurrentSchemeIsController);
        int total = Mathf.RoundToInt(bottle.InteractionTime * 1000f);
        int pushed = Mathf.RoundToInt(bottle.FillAmountVar.Value * total);
        var result = _timing.Step(pushed, total, tour, Draw, !string.IsNullOrWhiteSpace(_key),
            changed, _button?.wasPressedThisFrame == true);
        if (result == BottleTiming.Cue.Show)
        {
            BottleCheckHud.Show(_timing.Progress, _key);
            return;
        }
        if (result == BottleTiming.Cue.Skip)
        {
            Hide();
            return;
        }
        Unbind();
        bool hit = result == BottleTiming.Cue.Hit;
        BottleCheckHud.Result(hit);
        // 由原版筛选听众。单人操控鼠时只看本地反馈，不补发给以后切换的厨师。
        if (!hit)
            game.ShowAlertClientRpc(bottle.transform.position);
        Room.Trace($"Bottle check hit={hit} elapsedMs={_timing.Elapsed} pushedMs={pushed} point={bottle.transform.position:F3}");
    }

    // 只在提示存续期间监听改键。常规帧只读已选按钮，不反复解析整张动作表。
    private static void Rebound(object source, InputActionChange change)
    {
        if (change == InputActionChange.BoundControlsChanged)
            _dirty = true;
    }

    private static bool Bind(RatController rat, InputActionAsset actions, bool gamepad)
    {
        if (!_dirty && _actor == rat && _actions == actions && _gamepad == gamepad)
            return false;
        if (_actor is null)
            InputSystem.onActionChange += Rebound;
        var action = actions["Prone"];
        var button = Available(action, gamepad);
        if (button == null)
        {
            action = actions["Crouch"];
            button = Available(action, gamepad);
        }
        bool changed = _actor != rat || _button != button;
        _actor = rat;
        _actions = actions;
        _gamepad = gamepad;
        _dirty = false;
        _button = button;
        int index = button == null ? -1 : action.GetBindingIndexForControl(button);
        _key = index < 0 ? null : action.GetBindingDisplayString(index);
        return changed;
    }

    // 只借厨师的空闲姿势键。按实际解析的控件排除改键冲突，不拦截原版输入。
    private static ButtonControl Available(InputAction action, bool gamepad)
    {
        foreach (var control in action.controls)
        {
            if (control is not ButtonControl button || (control.device is Gamepad) != gamepad ||
                button is KeyControl { keyCode: Key.H or Key.R or Key.G or Key.T or Key.Y or Key.V or
                    Key.Home or Key.Delete or Key.F1 or Key.F3 or Key.F7 or Key.F12 })
                continue;
            if (!Busy(action.actionMap, button))
                return button;
        }
        return null;
    }

    private static bool Busy(InputActionMap map, ButtonControl button)
    {
        foreach (var other in map.actions)
        {
            if (other.name is "Prone" or "Crouch")
                continue;
            foreach (var used in other.controls)
                if (used == button)
                    return true;
        }
        return false;
    }

    private static void Unbind()
    {
        if (_actor is not null)
            InputSystem.onActionChange -= Rebound;
        _actor = null;
        _actions = null;
        _button = null;
        _key = null;
    }

    private static void Hide()
    {
        Unbind();
        BottleCheckHud.Hide();
    }

    internal static void Reset()
    {
        Hide();
        _timing = null;
        if (_used && _tourBottle && _tourBottle.IsSpawned && Round.Active)
            _restore?.Invoke();
        _used = false;
        _tourBottle = null;
        _restore = null;
    }

    // 只有巡览在原场景重练。保留进课前的读条和瓶塞，落地碎片仍由原版 FallAnimation 回收。
    private static Action SaveTourBottle(PushableBottle bottle)
    {
        var fall = bottle.GetComponent<FallAnimation>();
        if (bottle.IsCompleted || !fall || fall.Fall || !fall.KurkRigidbody)
            return null;
        var cork = fall.KurkRigidbody.transform;
        var pose = new Pose(cork.localPosition, cork.localRotation);
        var player = bottle.InteractingPlayerVar.Value;
        var owner = bottle.CompletedBy;
        float elapsed = AccessTools.FieldRefAccess<Interactable, float>(bottle, "interactionTimer");
        float progress = bottle.FillAmountVar.Value;
        return () =>
        {
            if (!fall || !cork)
                return;
            if (bottle.InteractingPlayer is PlayerController actor && actor)
            {
                if (bottle.IsTimingVar.Value)
                    bottle.StopInteract(actor);
                actor.LastInteractedInteractables.Remove(bottle);
            }
            bottle.InteractingPlayerVar.Value = player;
            bottle.CompletedBy = owner;
            bottle.WasPushedVar.Value = false;
            AccessTools.FieldRefAccess<Interactable, float>(bottle, "interactionTimer") = elapsed;
            bottle.FillAmountVar.Value = fall.Progress = progress;
            fall.Fall = false;
            fall.KurkRigidbody.isKinematic = true;
            cork.localPosition = pose.position;
            cork.localRotation = pose.rotation;
        };
    }
}
