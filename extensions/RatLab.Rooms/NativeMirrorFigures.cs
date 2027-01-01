using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>盗梦镜厅天花板上的人影。各端照着自己看到的身体摆，不发联机消息，也不带碰撞和脚本。</summary>
internal static class NativeMirrorFigures
{
    internal const string FigurePrefix = "RatLab · Figure ";
    private static readonly Dictionary<PlayerController, Figure> Figures = new();
    private static readonly List<PlayerController> Gone = new();
    internal static int Count => Figures.Count;

    // 排在原版动画、手部和帽子之后，见 NativeMirrorHall 的 MirrorDriver。
    internal static void Follow(Transform parent)
    {
        foreach (var body in GameManager.instance.AllPlayerControllers)
            if (Alive(body) && !Figures.ContainsKey(body))
                Figures.Add(body, new Figure(body, parent));

        foreach (var pair in Figures)
            if (!Alive(pair.Key) || !pair.Value.Follow())
                Gone.Add(pair.Key);
        // 死亡和掉线就此撤掉。换帽子的下一帧照新样子重搭，复活的是另一具身体。
        foreach (var body in Gone)
        {
            Figures[body].Release();
            Figures.Remove(body);
        }
        Gone.Clear();
    }

    internal static void Reset()
    {
        foreach (var figure in Figures.Values)
            figure.Release();
        Figures.Clear();
    }

    private static bool Alive(PlayerController body) => body && body.IsSpawned &&
        !(body is RatController rat && rat.RatStateVar.Value == RatController.RatState.Dead);

    private static Transform Visuals(PlayerController body) => body switch
    {
        RatController rat => rat.AllVisuals,
        GhostController ghost => ghost.AllVisuals,
        _ => ((ChefController)body).Visuals
    };

    /// <summary>
    /// 照着天花板翻上去。真正的镜像要用负缩放，蒙皮会画反，
    /// 这里改成转半圈：头朝下、脸朝原来的方向，只有左右手对调。
    /// </summary>
    private readonly struct Flip
    {
        private readonly Vector3 _from, _to;
        private readonly Quaternion _turn;

        internal Flip(PlayerController body)
        {
            var root = Visuals(body);
            _from = root.position;
            _to = new Vector3(_from.x, 2f * NativeMirrorHall.CeilingY - _from.y, _from.z);
            _turn = Quaternion.LookRotation(Over(root.forward), Over(root.up)) * Quaternion.Inverse(root.rotation);
        }

        private static Vector3 Over(Vector3 way) => new(way.x, -way.y, way.z);

        internal void Place(Transform source, Transform copy)
        {
            copy.SetPositionAndRotation(_to + _turn * (source.position - _from), _turn * source.rotation);
            copy.localScale = source.lossyScale;
        }
    }

    private sealed class Figure
    {
        private static readonly List<Material> Worn = new();
        private readonly PlayerController _body;
        private readonly RatController _rat;
        private readonly Transform _source, _copy;
        private readonly Renderer[] _hat;
        private readonly Dictionary<Transform, Transform> _bones = new();
        private readonly List<(Renderer Source, Renderer Copy)> _parts = new();

        internal Figure(PlayerController body, Transform parent)
        {
            _body = body;
            _rat = body as RatController;
            _source = Visuals(body);
            _copy = new GameObject(FigurePrefix + body.name).transform;
            _copy.SetParent(parent, false);

            foreach (var skin in _source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                AddSkin(skin);
            _hat = _rat ? _rat.HatHolder.HatRenderers : null;
            if (_hat != null)
                foreach (var part in _hat)
                    if (part is MeshRenderer)
                    {
                        var copy = Bone(part.transform).gameObject;
                        copy.AddComponent<MeshFilter>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                        Add(part, copy.AddComponent<MeshRenderer>());
                    }
        }

        private void AddSkin(SkinnedMeshRenderer skin)
        {
            var holder = new GameObject(skin.name);
            holder.transform.SetParent(_copy, false);
            var copy = holder.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = skin.sharedMesh;
            copy.bones = skin.bones.Select(Bone).ToArray();
            copy.rootBone = Bone(skin.rootBone);
            copy.localBounds = skin.localBounds;
            Add(skin, copy);
        }

        private void Add(Renderer source, Renderer copy)
        {
            copy.renderingLayerMask = source.renderingLayerMask;
            copy.shadowCastingMode = ShadowCastingMode.Off;
            copy.allowOcclusionWhenDynamic = false;
            _parts.Add((source, copy));
        }

        // 照原层级搭一副空骨架，父骨先建。原版压扁身体的非等比缩放也能照样传下去。
        private Transform Bone(Transform source)
        {
            if (source == _source)
                return _copy;
            if (_bones.TryGetValue(source, out var copy))
                return copy;
            var parent = Bone(source.parent);
            copy = new GameObject(source.name).transform;
            copy.SetParent(parent, false);
            _bones.Add(source, copy);
            return copy;
        }

        // 原版换帽子会整顶重建，返回 false 让外层照新样子重搭。
        internal bool Follow()
        {
            if (_rat && !ReferenceEquals(_hat, _rat.HatHolder.HatRenderers))
                return false;
            // 被抱着的鼠和厨师绕同一个轴翻转，留在倒影的手里。
            new Flip(_rat && _rat.HeldByVar.Value.TryGet(out ChefController chef) ? chef : _body).Place(_source, _copy);

            bool inside = NativeMirrorRoom.Shows(_source.position);
            // 本人第一人称时原版关掉了整只鼠，镜子里仍应看得见自己。
            bool self = _rat && _rat.InFirstPerson();
            foreach (var (source, copy) in _parts)
            {
                copy.enabled = inside && source.gameObject.activeInHierarchy && !source.forceRenderingOff &&
                    (source.enabled || self && !Covered(source));
                // 换皮、渐隐和完全隐身都是换材质或关绘制，照抄当前这份。
                source.GetSharedMaterials(Worn);
                copy.SetSharedMaterials(Worn);
            }
            if (!inside)
                return true;
            // 原版只在镜头看得见鼠身时才写骨骼，抬头时本体多半在画面外。鼠的分身收场也会改回去，所以每帧写。
            if (_rat)
                _rat.RatAnimation.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var pair in _bones)
            {
                pair.Key.GetLocalPositionAndRotation(out var position, out var rotation);
                pair.Value.SetLocalPositionAndRotation(position, rotation);
                pair.Value.localScale = pair.Key.localScale;
            }
            return true;
        }

        private bool Covered(Renderer source) => source == _rat.EarRenderer &&
            _rat.HatHolder.CurrentHat && !_rat.HatHolder.CurrentHat.ShowEars;

        internal void Release()
        {
            if (_copy)
                Object.Destroy(_copy.gameObject);
            // 原版预制体的取值。身体掉线时已经跟着销毁。
            if (_rat)
                _rat.RatAnimation.Animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }
    }
}
