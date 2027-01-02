using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 原版有些任务只给机关挂了 HighlightIfActive。按同一张任务卡补上实物和线索。
internal static partial class TaskOutline
{
    private static readonly List<Material> Labels = new();

    private static void AddMaterials(GameGoal goal, RatController rat)
    {
        if (goal == GameGoal.SetOffTraps)
            return;

        // 锁定中已交付的任务可能还在清单上。只读原版机关状态，不调用结算入口。
        NativeHud.Targets(GameManager.instance).TryGetValue(goal, out var owner);
        var target = owner as NetworkBehaviour;
        bool ready = target && target.IsSpawned && target.isActiveAndEnabled;
        if (ready && (owner.IsCompleted || target is SinkOverflow sink && sink.IsOpenVar.Value))
            return;

        // 原版戒指的标记挂在盒子上。其余机关逐件看，开了一个酒头仍要标出另外几个。
        if (goal != GameGoal.StealRing)
            foreach (var marker in HighlightIfActive.All)
                if (marker && marker.Goal == goal && marker.gameObject.activeInHierarchy && Needed(marker))
                    foreach (var part in marker.MyRenderers)
                        Include(part);

        if (!ready)
            return;

        switch (goal)
        {
            case GameGoal.PrankCall when target is PhoneInteractable phone:
                if (PhoneClue.FindPaper(phone, out var paper, out _))
                    Include(paper);
                break;
            case GameGoal.ChewCables when target is ElectricalBox box && box.DoorHingeTransform && box.PostItMaterial:
                // 箱门上还有装饰贴。只有这张纸用当前谜题的材质。
                box.DoorHingeTransform.GetComponentsInChildren(false, Parts);
                foreach (var part in Parts)
                {
                    part.GetSharedMaterials(Labels);
                    if (Labels.Contains(box.PostItMaterial))
                        IncludePart(part);
                }
                Labels.Clear();
                Parts.Clear();
                break;
            case GameGoal.StealRing:
                Include(target);
                break;
            case GameGoal.ClogToiletMale:
            case GameGoal.ClogToiletFemale:
                Include(target);
                AddLoose<Cloggable>("paper", rat.HeldObject);
                break;
            case GameGoal.OpenSafe:
                // 普通和困难难度各写一半，拿到一张后还要找另一张。
                AddLoose<PostIt>("postit");
                break;
            case GameGoal.PlayTape:
                AddLoose<HauntedTape>("tape", rat.HeldObject);
                break;
            case GameGoal.SleepingPill:
                AddLoose<SleepingPill>("pill", rat.HeldObject);
                break;
        }
    }

    // 煤气旋钮的标记挂在转动的模型上，开关在父物件。咬断的电线由原版停用整个物件。
    private static bool Needed(HighlightIfActive marker) => marker.Goal switch
    {
        GameGoal.ExtinguishCandles => marker.TryGetComponent<CandleInteractable>(out var candle) &&
            candle.IsSpawned && candle.isActiveAndEnabled && candle.IsOnVar.Value && TableCandles.HasCollider(candle),
        GameGoal.EmptyBeerTaps => marker.TryGetComponent<BeerTapInteractable>(out var tap) &&
            tap.IsSpawned && tap.isActiveAndEnabled && !tap.IsOpenVar.Value,
        GameGoal.GasLeak => marker.GetComponentInParent<FurnaceDialInteractable>() is { } dial &&
            dial.IsSpawned && dial.isActiveAndEnabled && !dial.IsOpenVar.Value,
        _ => true
    };

    private static void AddLoose<T>(string id, PickUpInteractable held = null) where T : Component
    {
        if (held && held.ItemId == id)
            return;
        foreach (var item in Pickups)
            if (TaskStep.LooseItem(item, id) && item.TryGetComponent<T>(out _))
                Include(item);
    }
}
