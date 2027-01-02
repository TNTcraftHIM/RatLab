using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 单查任务高光名单。普通描边也能画出打火机，不能拿它当作高光的证据。
    private static bool Emphasized(Component target) =>
        target.GetComponentsInChildren<Renderer>(true).Any(TaskOutline.Emphasized);

    // 抽纸和回头点灯都与录像带同局。逐件对照全场拾取物，连被叼走和这一步用不着的也查。
    private static bool TapeMaterials(bool needLighters = false)
    {
        bool tape = false, lighter = false;
        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
        {
            bool loose = item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat && !item.HeldBy;
            bool isTape = loose && item.ItemId == "tape" && item.GetComponent<HauntedTape>();
            bool isLighter = loose && item.ItemId == "lighter";
            if (Emphasized(item) != (isTape || needLighters && isLighter))
                return false;
            tape |= isTape;
            lighter |= isLighter;
        }
        return tape && (!needLighters || lighter);
    }

    // 在回头点灯抽签前，用同一副牌交换明暗顺序。只看实物，不操作机关、不记分。
    private static IEnumerator CheckClueHighlights(BellInteractable bell)
    {
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var number = GameObject.Find("/postit (1)")?.GetComponent<MeshRenderer>();
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var notes = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        if (!phone || !number || !safe || notes.Length != 2 || !box)
        {
            Check("task highlights need a phone, a number slip, a safe, two code notes and a cable box", false);
            yield break;
        }
        var wiring = box.DoorHingeTransform.GetComponentsInChildren<MeshRenderer>(true)
            .FirstOrDefault(r => r.sharedMaterials.Contains(box.PostItMaterial));
        var first = new[] { GameGoal.PrankCall, GameGoal.OpenSafe };
        var second = new[] { GameGoal.ChewCables, GameGoal.RingBell };
        var game = GameManager.instance;
        LayoutGoals(first.Concat(second).Select(g => (int)g));
        yield return Delay();
        Check("active phone and its number slip are emphasized together",
            game.GetCurrentGoals().SequenceEqual(first) && Emphasized(phone) && TaskOutline.Emphasized(number));
        Check("active safe and both code notes are emphasized together", Emphasized(safe) && notes.All(Emphasized));
        var labels = new Component[] { phone, number, safe }.Concat(notes)
            .SelectMany(c => c.GetComponentsInChildren<TextMeshPro>()).ToArray();
        Check("task emphasis leaves the writing on the devices and notes untouched",
            labels.Length > 0 && !labels.Any(Emphasized));
        Check("hidden cable clue and bell stay unmarked", wiring && !TaskOutline.Emphasized(wiring) && !Emphasized(bell));

        LayoutGoals(second.Concat(first).Select(g => (int)g));
        yield return Delay();
        Check("revealing the cable task emphasizes its order card and the other active bell",
            game.GetCurrentGoals().SequenceEqual(second) && wiring && TaskOutline.Emphasized(wiring) && Emphasized(bell));
        Check("hiding the phone and safe removes their targets and clues",
            !Emphasized(phone) && !Emphasized(number) && !Emphasized(safe) && !notes.Any(Emphasized));
    }
}
