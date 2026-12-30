using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

// 在原夹 Update 的同步调用内只认刚创建的那一个匿名警报。不查伤鼠、得分或扣留状态。
[HarmonyPatch(typeof(Mousetrap), "Update")]
internal static class TrapSource
{
    internal const string Badge = "RatLab · Trap source";

    [HarmonyPrefix]
    private static void Before(Mousetrap __instance, out (RectTransform Parent, int Count) __state)
    {
        __state = default;
        if (Room.Current != Course.Traps || __instance != Exercises.PracticeTrap || !Room.Ready ||
            !__instance.IsOwner || __instance.HasTriggeredVar.Value || __instance.Pickup.HeldBy ||
            !Exercises.Chef || !Exercises.Chef.IsControlled ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;
        var group = screen.AlertMessageParent;
        if (group)
            __state = (group, group.childCount);
    }

    [HarmonyPostfix]
    private static void After(Mousetrap __instance, (RectTransform Parent, int Count) __state)
    {
        var (group, first) = __state;
        if (!group || !__instance || !__instance.HasTriggeredVar.Value || group.childCount != first + 1 ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen || screen.AlertMessageParent != group)
            return;
        var marker = group.GetChild(first).GetComponent<AlertMessageElement>();
        if (!marker || !string.IsNullOrEmpty(marker.Id) ||
            (marker.WorldPos - __instance.transform.position).sqrMagnitude > .000001f)
            return;

        // 保留叹号、原音、原位、贴边和退场。仅在原生锚点下挂一块不可点击的来源牌。
        var tag = HudArt.Rect(marker.transform, Badge, HudArt.Mid, 0, -46, 128, 30);
        HudArt.Paint(tag, null, HudArt.Ink);
        void Bar(string name, float x, float y, float w, float h, float angle = 0)
        {
            var part = HudArt.Rect(tag, name, HudArt.Mid, x, y, w, h);
            part.localRotation = Quaternion.Euler(0, 0, angle);
            HudArt.Paint(part, null, HudArt.Gold);
        }
        Bar("Base", -44, -9, 30, 3);
        Bar("Left jaw", -53, 0, 20, 3, -60);
        Bar("Right jaw", -35, 0, 20, 3, 60);
        Bar("Left tooth", -54, 7, 6, 3);
        Bar("Right tooth", -34, 7, 6, 3);
        Bar("Pressure plate", -44, 1, 8, 4);
        var label = HudArt.SingleLine(HudArt.Rect(tag, "Source", HudArt.Mid, 17, 0, 90, 28),
            20, 13, HudArt.Milk, TextAlignmentOptions.Center);
        string key = "item_" + __instance.Pickup.ItemId + "_name";
        HudArt.Set(label, SokLoc.TermExists(key) ? key.Translate() :
            TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)" ? "鼠夹" : "Trap");
        tag.gameObject.AddComponent<TrapSourcePosition>().View = screen.transform as RectTransform;
    }
}

// 原版叹号可能在屏外转向。只把来源牌转正，在画布底边改放上方。
[DefaultExecutionOrder(500)]
internal sealed class TrapSourcePosition : MonoBehaviour
{
    internal RectTransform View;

    private void LateUpdate()
    {
        if (Room.Current != Course.Traps || !Room.Ready || !Exercises.Chef || !Exercises.Chef.IsControlled)
        {
            gameObject.SetActive(false);
            return;
        }
        if (!View || !transform.parent || transform.parent.localScale.x < .01f)
            return;
        var point = View.InverseTransformPoint(transform.parent.position);
        var area = View.rect;
        point.x = Mathf.Clamp(point.x, area.xMin + 82, area.xMax - 82);
        point.y += point.y < area.yMin + 74 ? 46 : -46;
        transform.SetPositionAndRotation(View.TransformPoint(point), View.rotation);
    }
}
