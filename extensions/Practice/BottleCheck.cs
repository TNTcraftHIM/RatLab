using System;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 一瓶只抽一次。时间取自原版累计推力，松手、换鼠或切设备都不能延长或重抽。
internal static class BottleCheck
{
    private static readonly TimingCheck Check = new();
    private static PushableBottle _tourBottle;
    private static Action _restore;
    private static bool _used;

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
            Check.Pause();
            return;
        }
        if (tour && !_tourBottle)
        {
            _tourBottle = Object.FindAnyObjectByType<PushableBottle>();
            if (_tourBottle && _tourBottle.IsSpawned)
                _restore = SaveTourBottle(_tourBottle);
        }
        if (Check.Done)
            return;

        var game = GameManager.instance;
        if (game.GetControlledPlayerController() is not RatController rat || !rat.CanControlCharacter() ||
            rat.IsHeldByChef || rat.IsStunnedOrDead() || rat.GetCurrentInteractable() is not PushableBottle bottle ||
            !bottle.IsSpawned || bottle.IsCompleted || (!tour && !ServiceTask.Revealed(GameGoal.PushBottle)))
        {
            Check.Pause();
            return;
        }
        _used |= tour && bottle == _tourBottle;
#if !RATLAB_TEST_ROOM
        // 测试房只保留巡览重置酒瓶的能力，推瓶和进度沿用正式对局。
        float duration = bottle.InteractionTime;
        float pushed = bottle.FillAmountVar.Value * duration;
        if (Check.Step(rat, pushed, duration, guaranteed: tour, healing: false) is not bool hit)
            return;
        // 由原版筛选听众。单人操控鼠时只看本地反馈，不补发给以后切换的厨师。
        if (!hit)
            game.ShowAlertClientRpc(bottle.transform.position);
        Room.Trace($"Bottle check hit={hit} elapsedMs={Check.Elapsed} pushedMs={Mathf.RoundToInt(pushed * 1000f)} point={bottle.transform.position:F3}");
#endif
    }

    internal static void Reset()
    {
        Check.Reset();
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
