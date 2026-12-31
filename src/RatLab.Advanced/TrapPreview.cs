using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RatLab.API;
using TMPro;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>用原版查询落点，显示半透明的待发鼠夹和触发原位。</summary>
internal static class TrapPreview
{
    private static readonly Func<Placeable, Vector3?> FreePosition =
        typeof(Placeable).GetMethod("GetFreePlacePosition", BindingFlags.NonPublic | BindingFlags.Instance,
            null, Type.EmptyTypes, null) is { } method && method.ReturnType == typeof(Vector3?)
            ? (Func<Placeable, Vector3?>)method.CreateDelegate(typeof(Func<Placeable, Vector3?>)) : null;
    private static readonly Dictionary<Material, Material> Fades = new();
    private static readonly Dictionary<ulong, double> Marked = new();
    private static Transform _preview;
    private static GameObject _marks;

    internal static void Draw(ChefController chef)
    {
        if (_marks && (!chef || _marks.transform.childCount == 0))
            ClearMarks();
        if (!chef || !GameCamera.instance || !GameCanvas.instance || GameCanvas.instance.ShowLoadingScreen ||
            !chef.CanControlCharacter() || chef.HeldObject is not { } item || !item ||
            !item.TryGetComponent<Mousetrap>(out var trap) || !trap.Placeable ||
            item.HeldBy != chef || !chef.PossibleInteractables.Contains(trap.Placeable) ||
#if RATLAB_PRACTICE
            RatLab.Practice.LockTrapAnchor.Preview(chef, trap, FreePosition, out var rotation) is not Vector3 point)
#else
            FreePosition?.Invoke(trap.Placeable) is not Vector3 point)
#endif
        {
            if (_preview && _preview.gameObject.activeSelf)
                _preview.gameObject.SetActive(false);
            return;
        }

        if (!_preview)
        {
            _preview = TrapModel.Create(trap);
            if (!_preview)
                return;
            // 弹簧与夹圈共用钢材。只为每种原材质创建一次副本，反复瞄准时复用。
            foreach (var mesh in _preview.GetComponentsInChildren<MeshRenderer>())
            {
                var source = mesh.sharedMaterial;
                if (!Fades.TryGetValue(source, out var fade))
                {
                    fade = FadedLit.Copy(source);
                    // 原夹不透明材质的这两个关键字不在游戏保留的普通透明 Forward 变体里。
                    fade.DisableKeyword("_DISABLE_DECALS");
                    fade.DisableKeyword("_DISABLE_SSR");
                    var color = source.GetColor(FadedLit.Tint);
                    color.a = .5f;
                    fade.SetColor(FadedLit.Tint, color);
                    Fades.Add(source, fade);
                }
                mesh.sharedMaterial = fade;
            }
        }

        // Placeable 按相机的水平朝向放下，落点就是原件根节点的位置。
        var forward = GameCamera.instance.transform.forward;
        forward.y = 0;
        var facing = forward.sqrMagnitude > .00000001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
#if RATLAB_PRACTICE
        facing = rotation ?? facing;
#endif
        _preview.SetPositionAndRotation(point, facing);
        if (!_preview.gameObject.activeSelf)
            _preview.gameObject.SetActive(true);
    }

    // 原版警报已给出屏幕边缘方向和提示音，只在原位补上短暂的地圈。
    internal static void Mark(Cast cast, double now)
    {
        float left = 3f - Mathf.Max(0, (float)(now - cast.Start));
        if (left <= 0 || GameManager.instance.GetControlledPlayerController() is not ChefController ||
            (Marked.TryGetValue(cast.Actor, out double stamp) && stamp >= cast.Start))
            return;
        Marked[cast.Actor] = cast.Start;
        if (!_marks)
            _marks = new GameObject("RatLab · 触发位置");
        var ring = new GameObject("RatLab · 地圈").AddComponent<LineRenderer>();
        ring.transform.SetParent(_marks.transform, false);
        ring.useWorldSpace = false;
        ring.sharedMaterial = Graphic.defaultGraphicMaterial;
        ring.startColor = ring.endColor = new Color32(255, 99, 39, 255);
        ring.startWidth = ring.endWidth = .032f;
        ring.transform.position = new Vector3(cast.X, cast.Y + .035f, cast.Z);
        ring.loop = true;
        ring.positionCount = 24;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = 2 * Mathf.PI * i / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .24f);
        }
        Object.Destroy(ring.gameObject, left);
    }

    private static void ClearMarks()
    {
        if (_marks)
        {
            _marks.SetActive(false);
            Object.Destroy(_marks);
        }
        _marks = null;
    }

    internal static void Clear()
    {
        ClearMarks();
        Marked.Clear();
        if (_preview)
        {
            _preview.gameObject.SetActive(false);
            Object.Destroy(_preview.gameObject);
        }
        _preview = null;
        foreach (var fade in Fades.Values)
            Object.Destroy(fade);
        Fades.Clear();
    }
}

// 只给鼠夹自己的那次原版报警标明来源。命中与诱饵走同一条路，不读伤势或受困者。
[HarmonyPatch]
internal static class TrapSource
{
    internal const string Badge = "RatLab · Trap source";
    private const string Prefix = "ratlab-trap-";
    private static uint _sequence;

    [HarmonyTranspiler, HarmonyPatch(typeof(Mousetrap), "Update")]
    private static IEnumerable<CodeInstruction> Route(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc)),
            AccessTools.Method(typeof(TrapSource), nameof(Alert)));

    private static void Alert(GameManager game, Vector3 point)
    {
        if (Plugin.Active && Plugin.TrapsEnabled
#if RATLAB_PRACTICE
            && RatLab.Practice.Room.Current == RatLab.Practice.Course.Traps
#endif
            )
            // 两条原版 RPC 都处理机器人、投影和声音。每次独立编号，旧客户端也不会合并相邻两次报警。
            game.ShowAlertWithIdClientRpc(point, new FixedString64Bytes(Prefix + ++_sequence));
        else
            game.ShowAlertClientRpc(point);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AlertMessageElement), "Start")]
    private static void Decorate(AlertMessageElement __instance)
    {
        if (__instance.Id == null || !__instance.Id.StartsWith(Prefix, StringComparison.Ordinal))
            return;
        // 原版 Start 随后把叹号登记进列表。此时已经按来源分流，恢复地夹原有的匿名语义。
        __instance.Id = null;
        if (!GameManager.instance || GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !chef || !chef.IsOwner || chef.IsBotVar.Value || !LocalView.TryGetActorFrame(chef, out var frame) ||
            frame.TrapMeters < 0 || !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            __instance.transform.parent != screen.AlertMessageParent)
            return;

        // 保留叹号、原音、原位、贴边和退场。仅在原生锚点下挂一块不可点击的来源牌。
        var tag = HudArt.Rect(__instance.transform, Badge, HudArt.Mid, 0, -46, 128, 30);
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
        HudArt.Set(label, TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)" ? "鼠夹" : "Trap");
        var placement = tag.gameObject.AddComponent<TrapSourcePosition>();
        placement.View = screen.transform as RectTransform;
        placement.Chef = chef;
        placement.Epoch = Session.Epoch;
    }
}

// 原版叹号可能在屏外转向。只把来源牌转正，在画布底边改放上方。
[DefaultExecutionOrder(500)]
internal sealed class TrapSourcePosition : MonoBehaviour
{
    internal RectTransform View;
    internal ChefController Chef;
    internal uint Epoch;

    private void LateUpdate()
    {
        if (!Chef || !Chef.IsControlled || Session.Epoch != Epoch)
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
