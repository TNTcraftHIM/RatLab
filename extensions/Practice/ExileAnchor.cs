using System.Collections.Generic;
using RatLab.API;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Practice;

internal static class ExileAnchor
{
    private static readonly Dictionary<(Material Source, bool Skin), Material> Copies = new();
    private static GameObject _root;
    private static StandIn _pose;

    internal static void Show(RatController rat)
    {
        Clear();
        var body = rat.CharacterController;
        _root = new GameObject("RatLab · Exile Anchor");
        var anchor = _root.transform;
        anchor.SetPositionAndRotation(body.transform.position, rat.AllVisuals.rotation);
        // Mirror 已烘焙当前姿势和帽子。还原根节点的横轴，此后不再跟随真鼠。
        _pose = StandIn.Mirror(anchor, rat);
        anchor.localScale = rat.AllVisuals.lossyScale;

        // 练习刚重置时胶囊可能尚未被地面托起。只抬高模型，保留离场坐标。
        if (FieldEffects.Floor(anchor.position, out var floor))
        {
            float lift = floor.point.y - body.bounds.min.y;
            if (lift > 0f)
                foreach (Transform child in anchor)
                    child.position += Vector3.up * lift;
        }

        foreach (var part in anchor.GetComponentsInChildren<MeshRenderer>())
        {
            part.shadowCastingMode = ShadowCastingMode.Off;
            part.receiveShadows = false;
            var materials = part.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i])
                    materials[i] = Fade(materials[i], part.name is "tail" or "ears" or "nose");
            part.sharedMaterials = materials;
        }
    }

    private static Material Fade(Material source, bool skin)
    {
        if (Copies.TryGetValue((source, skin), out var copy))
            return copy;
        copy = FadedLit.Copy(Exercises.Chef.FlashlightLightOff);
        Copies.Add((source, skin), copy);
        // 同幽影，鼠皮的 _MainTexture 是分区遮罩，只有饰品使用原贴图。
        Color color;
        if (source.HasProperty("_FurColor"))
            color = source.GetColor(skin ? "_SkinColor" : "_FurColor");
        else
        {
            color = source.HasProperty(FadedLit.Tint) ? source.GetColor(FadedLit.Tint) :
                source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            if (source.HasProperty("_Texture"))
                copy.SetTexture("_BaseColorMap", source.GetTexture("_Texture"));
            else if (source.HasProperty("_BaseColorMap"))
                copy.SetTexture("_BaseColorMap", source.GetTexture("_BaseColorMap"));
        }
        color.a = .45f;
        copy.SetColor(FadedLit.Tint, color);
        copy.SetFloat("_Metallic", 0f);
        copy.SetFloat("_Smoothness", .3f);
        copy.SetColor("_EmissiveColor", Color.black);
        return copy;
    }

    internal static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
        _pose?.Release();
        _pose = null;
        foreach (var copy in Copies.Values)
            Object.Destroy(copy);
        Copies.Clear();
    }
}
