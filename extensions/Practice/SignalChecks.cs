using System.Linq;
using FMODUnity;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 静音副本也会走到原版空间音效入口。只数警报音，敲锅的预警铃另算。
    [HarmonyPatch(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
        new[] { typeof(EventReference), typeof(Vector3), typeof((string, float)[]) })]
    private static class SignalAlerts
    {
        internal static int Count;
        internal static Vector3 Last;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix]
        private static void Played(EventReference eventReference, Vector3 pos)
        {
            if (!GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
                screen.AlertSound.IsNull || eventReference.Guid != screen.AlertSound.Guid)
                return;
            Count++;
            Last = pos;
        }
    }

    // 原生黑圈与红叹号在不同图层。核对活动组件，不能只看新增图标或锚点编号。
    private static bool SignalPin(AlertMessageElement pin, string caption = null)
    {
        if (!pin || !pin.isActiveAndEnabled || pin.SetAngle || pin.ShakeTime < pin.MaxTime)
            return false;
        bool sign = caption != null;
        var icon = pin.transform.Find(sign ? "Signpost" : "Last position")?.GetComponent<Graphic>();
        Color tint = new Color32(255, sign ? (byte)204 : (byte)183, 74, 255);
        if (!icon || !icon.isActiveAndEnabled || icon.raycastTarget || icon.color != tint ||
            icon.rectTransform.sizeDelta != Vector2.one * (sign ? 40 : 44) ||
            pin.GetComponentsInChildren<Image>().Any(layer => layer.isActiveAndEnabled))
            return false;
        var labels = pin.GetComponentsInChildren<TMP_Text>().Where(t => t.isActiveAndEnabled).ToArray();
        return sign ? labels.Length == 1 && labels[0].name == "Goal" && !labels[0].raycastTarget &&
            labels[0].text == caption && !string.IsNullOrWhiteSpace(caption) : labels.Length == 0;
    }
}
