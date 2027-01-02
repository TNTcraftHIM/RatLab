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
        // 各端 InitGoals 都会登记机关。调用方已按 GetCurrentGoals 排除完成项，绘制时不再请求结算。
        if (!NativeHud.Targets(GameManager.instance).TryGetValue(goal, out var owner) ||
            owner is not NetworkBehaviour target || !target || !target.IsSpawned || !target.isActiveAndEnabled)
            return;

        switch (goal)
        {
            case GameGoal.PrankCall when target is PhoneInteractable phone:
                if (PhoneClue.FindPaper(phone, out var paper, out _))
                    Include(paper, Lines);
                break;
            case GameGoal.ChewCables when target is ElectricalBox box:
                // 箱门上还有装饰贴。只有这张纸用当前谜题的材质。
                box.DoorHingeTransform.GetComponentsInChildren(false, Parts);
                foreach (var part in Parts)
                {
                    part.GetSharedMaterials(Labels);
                    if (Labels.Contains(box.PostItMaterial))
                        IncludePart(part, Lines);
                }
                Labels.Clear();
                Parts.Clear();
                break;
            case GameGoal.StealRing:
                // 原版挂在戒指盒上。真正能捡起的戒指可能已经掉在别处。
                Include(target, Lines);
                break;
            case GameGoal.ClogToiletMale:
            case GameGoal.ClogToiletFemale:
                Include(target, Lines);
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

    private static void AddLoose<T>(string id, PickUpInteractable held = null) where T : Component
    {
        if (held && held.ItemId == id)
            return;
        foreach (var item in Pickups)
            if (item && item.ItemId == id && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat &&
                item.TryGetComponent<T>(out _))
                Include(item, Lines);
    }
}
