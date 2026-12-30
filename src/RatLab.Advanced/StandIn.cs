using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只在内存里复用当前角色的骨骼和外观。没有第二个玩家、网络对象或可交互碰撞体。</summary>
internal sealed class StandIn
{
    private static readonly Dictionary<Animator, (AnimatorCullingMode Mode, int Groups)> Casters = new();
    private readonly Dictionary<Transform, Transform[]> _bones = new();
    private readonly List<(SkinnedMeshRenderer Source, SkinnedMeshRenderer Copy, int Count)> _faces = new();
    private readonly List<(SkinnedMeshRenderer Source, Mesh Frame)> _skins = new();
    private Animator _walker, _caster;
    private RatController _rising;
    private MeshRenderer[] _hidden;
    private Transform _palm, _grip;
    private AnimationClip _holdClip;
    private bool _grabbing;
    internal Transform HoldPoint { get; private set; }

    public static StandIn Mirror(Transform target, RatController rat) =>
        Dress(new[] { target }, rat.RatAnimation.Animator.transform, rat.AllVisuals, mirror: true);

    internal static StandIn Mirrors(Transform[] targets, RatController rat) =>
        Dress(targets, rat.RatAnimation.Animator.transform, rat.AllVisuals, mirror: true, caster: rat);

    // 第一人称会隐藏鼠身。真鼠在镜头外时，分身也可能仍在画面内。
    // 原版裁剪会停写骨骼，直接烘焙可能一直沿用上次倒地的姿势。
    private void AnimateCaster(Animator animator)
    {
        // 冷却最短 5 秒，分身最长 10 秒。同一只鼠的两组分身可能重叠。
        if (Casters.TryGetValue(animator, out var active))
        {
            Casters[animator] = (active.Mode, active.Groups + 1);
            _caster = animator;
            return;
        }
        var mode = animator.cullingMode;
        if (mode == AnimatorCullingMode.AlwaysAnimate)
            return;
        Casters.Add(animator, (mode, 1));
        _caster = animator;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    }

    private static bool BellyUp(RatController rat)
    {
        var pose = rat.RatAnimation;
        if (!pose.Head || !pose.LeftFootTransform || !pose.RightFootTransform)
            return false;
        // 起身过半时头可能已高过两脚中点，但鼠背仍在较高的前脚下方。
        var head = pose.Head.position;
        var up = rat.AllVisuals.up;
        return Vector3.Dot(head - pose.LeftFootTransform.position, up) <= 0f ||
            Vector3.Dot(head - pose.RightFootTransform.position, up) <= 0f;
    }

    public static StandIn Scarecrow(Transform target, ChefController chef)
    {
        var pose = Dress(new[] { target }, chef.Visuals, chef.Visuals, mirror: false);
        // 原版双手与动画器同级，靠 ChefHand 每帧对齐。副本直接接到自己的腕骨，保留手型和左右手缩放。
        void Attach(ChefHand hand)
        {
            if (!hand || !hand.AttachedTo || !pose._bones.TryGetValue(hand.transform, out var palms) ||
                !pose._bones.TryGetValue(hand.AttachedTo, out var wrists))
                return;
            palms[0].SetParent(wrists[0], true);
            palms[0].localPosition = Vector3.zero;
        }

        Attach(chef.LeftChefHand);
        Attach(chef.RightChefHand);
        pose.PrepareGrip(target, chef);
        // 只复用原版动画资源。位移由房主决定，脚步由假人自己的播放逻辑处理。
        var source = chef.Animator;
        if (source && source.runtimeAnimatorController && pose._bones.TryGetValue(source.transform, out var rig))
        {
            var walker = rig[0].gameObject.AddComponent<Animator>();
            walker.applyRootMotion = false;
            walker.fireEvents = false;
            walker.avatar = source.avatar;
            walker.runtimeAnimatorController = source.runtimeAnimatorController;
            pose._walker = walker;
        }
        pose._bones.Clear();
        pose._faces.Clear();
        return pose;
    }

    // 真人手由 IK 驱动，机器没有控制器。用同一只右掌的抓鼠角度和子节点偏移确定交接点，
    // 不从真人此刻的手势或不同端的行走动画取位置。房主可在伸手前先检查落点。
    private void PrepareGrip(Transform target, ChefController chef)
    {
        var hand = chef.RightChefHand;
        var source = chef.RatHoldTransform;
        if (!hand || !hand.AttachedTo || !source || source.parent != hand.transform || !hand.MyHandData || !hand.MyAnimation ||
            !_bones.TryGetValue(hand.transform, out var palms) || !_bones.ContainsKey(hand.AttachedTo))
            return;
        foreach (var gesture in hand.MyHandData.HandAnimations)
        {
            if (gesture.HandState != HandState.RatHold)
                continue;
            _palm = palms[0];
            _holdClip = hand.MyAnimation.GetClip(gesture.AnimationName);
            _grip = new GameObject("RatLab · Warden wrist").transform;
            _grip.SetParent(target, false);
            _grip.SetLocalPositionAndRotation(new Vector3(.50f, .10f, .30f),
                Quaternion.Euler(chef.RightArmRot) * Quaternion.Euler(gesture.Rotation));
            _grip.localScale = hand.transform.localScale;
            HoldPoint = new GameObject(source.name).transform;
            HoldPoint.SetParent(_grip, false);
            HoldPoint.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            break;
        }
    }

    internal void Grab()
    {
        if (!_grip || !_palm || _grabbing)
            return;
        _grabbing = true;
        // 只采样一次原版捏鼠手势，不复制 ChefHand 脚本或派发动画事件。
        if (_holdClip)
            _holdClip.SampleAnimation(_palm.gameObject, _holdClip.length);
        Walk(0);
    }

    // 根骨继续播原版站姿。只让右臂沿当前肘弯向前伸，手心保持在各端相同的交接点。
    private void Hold()
    {
        var wrist = _palm.parent;
        var elbow = wrist.parent;
        var arm = elbow.parent;
        var reach = _grip.position - arm.position;
        float upper = Vector3.Distance(arm.position, elbow.position);
        float lower = Vector3.Distance(elbow.position, wrist.position);
        float distance = reach.magnitude;
        if (distance > .001f && upper > .001f && lower > .001f)
        {
            var axis = reach / distance;
            float along = Mathf.Clamp((upper * upper - lower * lower + distance * distance) / (2 * distance), 0, upper);
            var bend = Vector3.ProjectOnPlane(_grip.parent.right - Vector3.up, axis).normalized;
            var direction = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, direction) * arm.rotation;
            elbow.rotation = Quaternion.FromToRotation(wrist.position - elbow.position, _grip.position - elbow.position) *
                elbow.rotation;
        }
        _palm.SetPositionAndRotation(_grip.position, _grip.rotation);
    }

    public void Walk(float speed)
    {
        if (_grabbing)
            Hold();
        if (!_walker)
            return;
        // 原版 Speed 只切换站立与行走，步频要另按假人的实际水平速度调整。
        _walker.SetFloat("Speed", speed);
        _walker.SetFloat("ForwardSpeed", speed > 0 ? 1f : 0f);
        _walker.speed = WardenSteps.Playback(speed);
    }

    // 原版追鼠时在红眼和熄灯之间交替。假人只切到红眼一次，保持到该替身消失。
    public static void Alert(Transform anchor, ChefController chef)
    {
        if (!anchor || !chef || !chef.Visuals)
            return;
        var eyes = chef.Visuals.GetComponentInChildren<ChefEyeUpdater>();
        if (!eyes || !eyes.RobotEyeChasing || eyes.Renderer is not SkinnedMeshRenderer face || !face)
            return;
        foreach (var copy in anchor.GetComponentsInChildren<SkinnedMeshRenderer>())
            if (copy != face && copy.sharedMesh == face.sharedMesh && copy.sharedMaterial == eyes.RobotEyeNormal)
            {
                copy.sharedMaterial = eyes.RobotEyeChasing;
                return;
            }
    }

    // AI 和玩家共用厨师骨架。仅读取机器人材质，不调用会改动真身的 UpdateAppearance。
    private static Material RobotMaterial(SkinnedMeshRenderer shape)
    {
        if (shape.TryGetComponent(out UpdateMaterialBasedOnChefSkin skin))
            return skin.RobotMaterial;
        if (shape.TryGetComponent(out ChefEyeUpdater eyes) && eyes.Renderer == shape)
            return eyes.RobotEyeNormal;
        return null;
    }

    private static StandIn Dress(Transform[] targets, Transform source, Transform root, bool mirror,
        RatController caster = null)
    {
        var pose = new StandIn();
        var bones = pose._bones;
        bones.Add(root, targets);
        // 只反转替身的局部横轴。左右脚、头部和帽子随当前姿势一起镜像。
        var scale = root.lossyScale;
        if (mirror)
            scale.x = -scale.x;
        foreach (var target in targets)
            target.localScale = scale;

        Transform[] Bones(Transform original)
        {
            if (!original)
                return null;
            if (bones.TryGetValue(original, out var existing))
                return existing;
            var parents = Bones(original.parent);
            var copies = new Transform[targets.Length];
            for (int i = 0; i < copies.Length; i++)
            {
                copies[i] = new GameObject(original.name).transform;
                copies[i].SetParent(parents?[i], false);
            }
            bones.Add(original, copies);
            return copies;
        }

        Transform ChefBone(Transform original) => Bones(original)?[0];

        var hats = mirror ? source.GetComponentInChildren<HatHolder>(true) : null;
        foreach (var shape in source.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: mirror))
        {
            if (!shape.sharedMesh || (mirror ? shape.name == "eyes_dead" : !shape.enabled))
                continue;
            if (mirror)
            {
                // 带负缩放的蒙皮会让画出的身体倒立，即使骨骼坐标正确。先在真鼠上完成蒙皮，
                // 再由普通网格做水平反射。同组全部路线共享一份动态网格，互不依赖对方存活。
                var frame = new Mesh { name = "RatLab " + shape.name };
                frame.MarkDynamic();
                pose._skins.Add((shape, frame));
                var materials = shape.sharedMaterials;
                bool hidden = hats && hats.CurrentHat && !hats.CurrentHat.ShowEars && shape.name == "ears";
                foreach (var node in Bones(shape.transform))
                {
                    node.gameObject.AddComponent<MeshFilter>().sharedMesh = frame;
                    var surface = node.gameObject.AddComponent<MeshRenderer>();
                    surface.sharedMaterials = materials;
                    surface.enabled = !hidden;
                }
                continue;
            }
            var copy = ChefBone(shape.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = shape.sharedMesh;
            copy.sharedMaterials = shape.sharedMaterials;
            var robot = RobotMaterial(shape);
            if (robot)
                copy.sharedMaterial = robot;
            copy.bones = shape.bones.Select(ChefBone).ToArray();
            copy.rootBone = ChefBone(shape.rootBone);
            copy.localBounds = shape.localBounds;
            copy.updateWhenOffscreen = true;
            int count = shape.sharedMesh.blendShapeCount;
            if (count > 0)
                pose._faces.Add((shape, copy, count));
        }

        if (hats && hats.CurrentHat)
            foreach (var part in hats.CurrentHat.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var materials = part.sharedMaterials;
                foreach (var node in Bones(part.transform))
                {
                    node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    node.gameObject.AddComponent<MeshRenderer>().sharedMaterials = materials;
                }
            }

        bones.Remove(root);
        try
        {
            if (caster)
            {
                pose.AnimateCaster(caster.RatAnimation.Animator);
                // 苏醒时身体先恢复自由，骨骼可能还在起身。只等真鼠的第一个正立帧，路线和计时照常。
                if (BellyUp(caster))
                {
                    pose._rising = caster;
                    pose._hidden = targets.SelectMany(t => t.GetComponentsInChildren<MeshRenderer>(true)).ToArray();
                    foreach (var part in pose._hidden)
                        part.forceRenderingOff = true;
                    return pose;
                }
            }
            pose.Follow();
        }
        catch
        {
            // 首次烘焙失败时调用方还没拿到 pose，无法替它释放已分配的网格。
            pose.Release();
            throw;
        }
        return pose;
    }

    // 厨师只取初始姿势。鼠替身在原版 LateUpdate 后跟随转身、视线和眨眼。
    public void Follow()
    {
        if (_rising)
        {
            if (BellyUp(_rising))
                return;
            foreach (var part in _hidden)
                if (part)
                    part.forceRenderingOff = false;
            _hidden = null;
            _rising = null;
        }
        foreach (var pair in _bones)
        {
            if (!pair.Key)
                continue;
            var position = pair.Key.localPosition;
            var rotation = pair.Key.localRotation;
            var scale = pair.Key.localScale;
            foreach (var bone in pair.Value)
                if (bone)
                {
                    bone.SetLocalPositionAndRotation(position, rotation);
                    bone.localScale = scale;
                }
        }
        foreach (var (source, copy, count) in _faces)
            if (source)
                for (int i = 0; i < count; i++)
                    copy.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
        // Unity 6 的 useScale=true 会抵消蒙皮节点的缩放。副本保留原有层级，缩放只由它应用一次。
        foreach (var (source, frame) in _skins)
            if (source)
                source.BakeMesh(frame, useScale: true);
    }

    public void Release()
    {
        // 身体可能先于分身销毁，仍须移除它在本机的登记。
        var caster = _caster;
        if (!ReferenceEquals(caster, null))
        {
            _caster = null;
            var active = Casters[caster];
            if (active.Groups > 1)
                Casters[caster] = (active.Mode, active.Groups - 1);
            else
            {
                Casters.Remove(caster);
                if (caster && caster.cullingMode == AnimatorCullingMode.AlwaysAnimate)
                    caster.cullingMode = active.Mode;
            }
        }
        foreach (var (_, frame) in _skins)
            Object.Destroy(frame);
        _skins.Clear();
    }
}
