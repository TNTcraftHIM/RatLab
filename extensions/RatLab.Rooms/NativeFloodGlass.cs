using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>沉入水里的碎玻璃先画进水面取色的画面，免得瓶身再折射一次，把干地板盖到水上。</summary>
internal static class NativeFloodGlass
{
    private static readonly Dictionary<Material, Material> Copies = new();
    private static readonly HashSet<GameObject> Bottles = new();
    private static readonly List<Shard> Pieces = new();
    private static FallAnimation _fall;
    private static int _spawned;

    internal static void Build(IReadOnlyList<GameObject> roots)
    {
        _fall = roots.Select(root => root.GetComponentInChildren<FallAnimation>(true)).First(fall => fall);
        foreach (var root in roots)
            if (root)
                Watch(root);
        Tick();
    }

    // 原场景和开局散物是 FracturedBottle，推瓶落地生成 FracturedBottleNew，里面也只有瓶身碎片。
    internal static void Watch(GameObject bottle)
    {
        if (!bottle.name.StartsWith("FracturedBottle", System.StringComparison.Ordinal) || !Bottles.Add(bottle))
            return;
        foreach (var mesh in bottle.GetComponentsInChildren<MeshRenderer>(true))
            Pieces.Add(new Shard(mesh));
    }

    internal static void Tick()
    {
        // TrashSpawnArea 在取布局快照后才刷散物。客机收到网络物件时再补登记，不逐帧搜场景。
        var spawned = GameManager.instance.NetworkManager.SpawnManager.SpawnedObjectsList;
        if (_spawned != spawned.Count)
        {
            _spawned = spawned.Count;
            foreach (var item in spawned)
                if (item.IsSceneObject == false)
                    Watch(item.gameObject);
        }
        if (_fall && _fall.BrokenBottle && !Bottles.Contains(_fall.BrokenBottle))
            Watch(_fall.BrokenBottle);
        for (int i = Pieces.Count - 1; i >= 0; i--)
        {
            var piece = Pieces[i];
            if (!piece.Mesh)
            {
                Pieces.RemoveAt(i);
                continue;
            }
            // 每片有自己的刚体，瓶根仍停在刷出高度。
            var center = piece.Mesh.bounds.center;
            piece.SetWet(NativeFloodSurface.TryHeight(center, out float height) && center.y < height);
        }
    }

    private static Material BeforeWater(Material original)
    {
        if (Copies.TryGetValue(original, out var copy))
            return copy;
        copy = new Material(original) { hideFlags = HideFlags.DontSave };
        Copies.Add(original, copy);
        HDMaterial.SetRenderingPass(copy, HDMaterial.RenderingPass.BeforeRefraction);
        if (original.IsKeywordEnabled("_REFRACTION_PLANE"))
        {
            // Build 27255890 的 HDRP/Lit 只编入了下面这组无折射透明变体。
            // NiceGlass 的法线强度本来就是 0，水面仍使用自己的波纹。
            copy.DisableKeyword("_REFRACTION_PLANE");
            copy.DisableKeyword("_DISABLE_DECALS");
            copy.DisableKeyword("_MAPPING_TRIPLANAR");
            copy.DisableKeyword("_NORMALMAP");
            copy.SetFloat("_RefractionModel", 0f);
            // 失去二次折射后，原 19/255 和普通玻璃的 89/255 都只剩极淡的边线。
            // 使用同构建中水面底材 Frituurvet 的透明度。只改水下副本。
            Color tint = original.GetColor("_BaseColor");
            tint.a = 151f / 255f;
            copy.SetColor("_BaseColor", tint);
        }
        return copy;
    }

    private sealed class Shard
    {
        internal readonly MeshRenderer Mesh;
        private readonly Material[] _dry, _wet;
        private bool _submerged;

        internal Shard(MeshRenderer mesh)
        {
            Mesh = mesh;
            _dry = mesh.sharedMaterials;
            _wet = _dry.Select(BeforeWater).ToArray();
        }

        internal void SetWet(bool wet)
        {
            if (wet == _submerged)
                return;
            Mesh.sharedMaterials = wet ? _wet : _dry;
            _submerged = wet;
        }
    }

    internal static void Reset()
    {
        foreach (var piece in Pieces)
            if (piece.Mesh)
                piece.SetWet(false);
        Pieces.Clear();
        Bottles.Clear();
        _fall = null;
        _spawned = 0;
        foreach (var copy in Copies.Values)
            Object.Destroy(copy);
        Copies.Clear();
    }
}
