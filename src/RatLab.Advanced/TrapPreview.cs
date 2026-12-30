using System;
using System.Collections.Generic;
using System.Reflection;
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

    // 原版 ShowAlertClientRpc 已给出屏幕边缘方向和提示音，只在原位补上短暂的地圈。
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
