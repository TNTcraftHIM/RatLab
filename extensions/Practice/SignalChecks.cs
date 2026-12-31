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

    // 淡出只改变画布透明度。原版锚点临近过期时还会缩小，不能用缩放代替淡出检查。
    private static float MarkAlpha(AlertMessageElement pin)
    {
        var icon = pin ? pin.GetComponent<Image>() : null;
        return icon && icon.isActiveAndEnabled ? icon.canvasRenderer.GetAlpha() : 0f;
    }

    private static void CheckFadingPair(string viewer, AlertMessageElement[] pins, float[] before)
    {
        float left = MarkAlpha(pins[0]), right = MarkAlpha(pins[1]);
        Check($"{viewer} sees both marks fade ({before[0]:F2} to {left:F2}, {before[1]:F2} to {right:F2})",
            pins[0] != pins[1] && left > 0f && left < before[0] && right > 0f && right < before[1]);
    }

    // 没给文字就是鼠刚才在的地方，只有原版的黑圈和叹号，六成大小。给了文字就是要去的地方，只有一块写着字的牌子。
    private static bool SignalPin(AlertMessageElement pin, string caption = null)
    {
        if (!pin || !pin.isActiveAndEnabled)
            return false;
        var layers = pin.GetComponentsInChildren<Graphic>().Where(layer => layer.isActiveAndEnabled).ToArray();
        if (caption != null)
            return layers.Length == 2 && layers.OfType<TMP_Text>().Single() is { raycastTarget: false } word && word.text == caption &&
                !string.IsNullOrWhiteSpace(caption);
        return layers.Length == 2 && Mathf.Abs(pin.transform.parent.localScale.x - .6f) < .001f && MarkAlpha(pin) is > 0f and <= 1f && layers.OfType<TMP_Text>().Single().text == "!";
    }
}
