using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>每端只在餐厅烘焙一次两人的姿势。替身没有控制器、碰撞体或网络身份。</summary>
internal static class DuelGhost
{
    private static readonly Dictionary<(Material Source, bool Skin), Material> Copies = new();
    private static readonly List<Mesh> ChefMeshes = new();
    private static GameObject _chef, _rat;
    private static StandIn _pose;
    private static double _until;

    internal static void Show(DuelState state)
    {
        if (state.Phase != DuelPhase.Active)
        {
            Clear();
            return;
        }
        if (_chef && _rat && _until == state.Until)
            return;
        if (_until != 0)
            Clear();

        if (!FindActors(state.Chef, state.Rat, out var chef, out var rat) || !chef.Visuals)
            return;

        // 原版的传送同步可能先于技能帧到达。只读模型内的相对姿势，落点和朝向都以房主快照为准。
        try
        {
            _until = state.Until;
            _chef = new GameObject("RatLab · Duel Chef Ghost");
            _chef.transform.SetPositionAndRotation(new Vector3(state.ChefX, state.ChefY, state.ChefZ),
                Quaternion.Euler(0, state.ChefYaw, 0));
            BakeChef(chef.Visuals, _chef.transform);
            if (!Fade(_chef, chef.FlashlightLightOff, Copies))
            {
                Clear();
                return;
            }

            _rat = new GameObject("RatLab · Duel Rat Ghost");
            _rat.transform.SetPositionAndRotation(new Vector3(state.RatX, state.RatY, state.RatZ),
                Quaternion.Euler(0, state.RatYaw, 0));
            // 镜像已经处理了第一人称隐藏的鼠身、眼睛和帽子。还原横轴后不再跟随真鼠。
            _pose = StandIn.Mirror(_rat.transform, rat);
            _rat.transform.localScale = rat.AllVisuals.lossyScale;
            if (!Fade(_rat, chef.FlashlightLightOff, Copies))
                Clear();
        }
        catch (System.Exception error)
        {
            // 单端外观异常不能中断双方进出决斗的传送。
            Clear();
            Debug.LogException(error);
        }
    }

    internal static bool FindActors(ulong chefId, ulong ratId, out ChefController chef, out RatController rat)
    {
        chef = null;
        rat = null;
        var game = GameManager.instance;
        if (!game)
            return false;
        foreach (var player in game.AllPlayerControllers)
        {
            if (!player || !player.IsSpawned)
                continue;
            if (player.NetworkObjectId == chefId)
                chef = player as ChefController;
            if (player.NetworkObjectId == ratId)
                rat = player as RatController;
        }
        return chef && chef.FlashlightLightOff && rat && rat.AllVisuals && rat.RatAnimation && rat.RatAnimation.Animator;
    }

    private static void BakeChef(Transform visuals, Transform anchor)
    {
        // 同稻草人只取启用的手和身体，保留真人皮肤，去掉第一人称材质的近距裁切。
        var inverse = Quaternion.Inverse(visuals.rotation);
        foreach (var shape in visuals.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!shape.enabled || !shape.sharedMesh)
                continue;
            var frame = new Mesh { name = "RatLab " + shape.name };
            ChefMeshes.Add(frame);
            shape.BakeMesh(frame, useScale: true);
            var part = new GameObject(shape.name);
            part.transform.SetParent(anchor, false);
            part.transform.localPosition = inverse * (shape.transform.position - visuals.position);
            part.transform.localRotation = inverse * shape.transform.rotation;
            part.transform.localScale = shape.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = frame;
            part.AddComponent<MeshRenderer>().sharedMaterials = shape.sharedMaterials;
        }
    }

    // 晚到时可能先看到身体编号、再看到模型。缺少能显示的部件就等下一帧重新取样。
    internal static bool Fade(GameObject root, Material lit, Dictionary<(Material Source, bool Skin), Material> copies)
    {
        bool visible = false;
        foreach (var part in root.GetComponentsInChildren<MeshRenderer>())
        {
            part.shadowCastingMode = ShadowCastingMode.Off;
            part.receiveShadows = false;
            var materials = part.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i])
                {
                    materials[i] = Transparent(materials[i], lit, part.name is "tail" or "ears" or "nose", copies);
                    visible |= part.enabled;
                }
            part.sharedMaterials = materials;
        }
        return visible;
    }

    private static Material Transparent(Material source, Material lit, bool skin,
        Dictionary<(Material Source, bool Skin), Material> copies)
    {
        if (copies.TryGetValue((source, skin), out var copy))
            return copy;
        copy = FadedLit.Copy(lit);
        copies.Add((source, skin), copy);
        // 和幽影鼠一样，鼠身贴图是分区遮罩。衣服、手和帽子沿用自己的彩色贴图。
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
        Remove(ref _chef);
        ClearRat(ref _rat, ref _pose, Copies);
        _until = 0;
        foreach (var mesh in ChefMeshes)
            Object.Destroy(mesh);
        ChefMeshes.Clear();
    }

    internal static void ClearRat(ref GameObject rat, ref StandIn pose,
        Dictionary<(Material Source, bool Skin), Material> copies)
    {
        Remove(ref rat);
        pose?.Release();
        pose = null;
        foreach (var copy in copies.Values)
            Object.Destroy(copy);
        copies.Clear();
    }

    private static void Remove(ref GameObject root)
    {
        if (root)
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
        root = null;
    }
}
