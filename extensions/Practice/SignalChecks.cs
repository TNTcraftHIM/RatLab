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

    // 爪印淡出只改变画布透明度。原版锚点临近过期时还会缩小，不能用缩放代替淡出检查。
    private static Graphic PawIcon(AlertMessageElement pin) =>
        pin ? pin.transform.Find("Last position")?.GetComponent<Graphic>() : null;

    private static float PawAlpha(AlertMessageElement pin)
    {
        var icon = PawIcon(pin);
        return icon && icon.isActiveAndEnabled ? icon.canvasRenderer.GetAlpha() : 0f;
    }

    private static void CheckPawPair(string viewer, AlertMessageElement[] pins, float[] before)
    {
        float left = PawAlpha(pins[0]), right = PawAlpha(pins[1]);
        Check($"{viewer} sees both paw prints fade ({before[0]:F2} to {left:F2}, {before[1]:F2} to {right:F2})",
            pins[0] != pins[1] && left > 0f && left < before[0] && right > 0f && right < before[1]);
    }

    // 原生黑圈与红叹号在不同图层。核对活动组件，不能只看新增图标或锚点编号。
    private static bool SignalPin(AlertMessageElement pin, string caption = null)
    {
        if (!pin || !pin.isActiveAndEnabled || pin.SetAngle || pin.ShakeTime < pin.MaxTime)
            return false;
        bool sign = caption != null;
        var icon = sign ? pin.transform.Find("Signpost")?.GetComponent<Graphic>() : PawIcon(pin);
        Color tint = sign ? new Color32(255, 204, 74, 255) : RatLab.Advanced.NativeHud.PawTint;
        if (!icon || !icon.isActiveAndEnabled || icon.raycastTarget || icon.color != tint ||
            icon.rectTransform.sizeDelta != Vector2.one * (sign ? 40 : 44) ||
            pin.GetComponentsInChildren<Image>().Any(layer => layer.isActiveAndEnabled))
            return false;
        float alpha = icon.canvasRenderer.GetAlpha();
        if (sign ? !Mathf.Approximately(alpha, 1f) : icon.GetType().Name != "PawPrint" || alpha is not (> 0f and <= 1f))
            return false;
        var labels = pin.GetComponentsInChildren<TMP_Text>().Where(t => t.isActiveAndEnabled).ToArray();
        return sign ? labels.Length == 1 && labels[0].name == "Goal" && !labels[0].raycastTarget &&
            labels[0].text == caption && !string.IsNullOrWhiteSpace(caption) : labels.Length == 0;
    }
}
