using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 批处理没有 WaitForEndOfFrame。等原版动画、尾巴 IK 和镜像都更新后再取同一帧。
[DefaultExecutionOrder(500)]
internal sealed class MirrorPoseProbe : MonoBehaviour
{
    internal System.Action Sample;

    private void LateUpdate()
    {
        var read = Sample;
        Sample = null;
        read?.Invoke();
    }
}

internal static partial class RoomChecks
{
    private static IEnumerator CheckMirrorPose()
    {
        Room.Select(Course.Sprint);
        var rat = Exercises.Mice[0];
        var priorMove = DrillInput.Move;
        var probe = new GameObject("Practice mirror pose").AddComponent<MirrorPoseProbe>();
        try
        {
            DrillInput.Move = Vector2.zero;
            Exercises.PlaceDecoyTrial(rat);
            yield return Delay(.65f);
            var start = rat.AllVisuals.position;
            var forward = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
            var animator = rat.RatAnimation.Animator;
            var originalMode = animator.cullingMode;
            bool events = animator.fireEvents;
            double cast = rat.NetworkManager.ServerTime.Time;
            int castFrame = Time.frameCount;
            RoleRuntime.Press(RoleRuntime.Of(Job.Trickster));
            var group = Object.FindAnyObjectByType<FieldEffects>();
            var rays = DecoyRoutes(group);
            Check("six decoys use baked meshes without a second skinner", group && rays.All(t => t) &&
                !group.GetComponentInChildren<Animator>() && !group.GetComponentInChildren<SkinnedMeshRenderer>());
            if (rays.Any(t => !t))
                yield break;
            // 按键回调里先查六路有没有倒立。刚解除裁剪，脚骨与蒙皮要等本帧动画和分身都更新后再对齐。
            MeasureDecoyGroup(rat, rays, forward, cast, "cast", beforeAnimation: true);
            // 第 0 路一定是反向鼠。镜面平分它与真鼠的圆心角。
            var echo = rays[0];
            var axis = Quaternion.AngleAxis(180f / 7, Vector3.up) * forward;
            // 帽子仍借用原件，只核对动画器下六个随假鼠回收的部件。
            Mesh[] Frames(Transform ray) => ray.GetComponentsInChildren<MeshFilter>()
                .Where(p => p.transform.parent.name == rat.RatAnimation.Animator.name).Select(p => p.sharedMesh).ToArray();
            var meshes = Frames(echo);
            var middle = (start + echo.position) * .5f;
            int measured = 0;
            Vector3[] stride = null;
            var motion = new float[6];
            void Sample(string phase)
            {
                Check("six decoys survive " + phase, rays.All(t => t));
                if (rays.Any(t => !t))
                    return;
                var feet = MeasureDecoyGroup(rat, rays, forward, cast, phase);
                if (feet == null)
                    return;
                if (phase == "run")
                    stride = feet;
                else if (phase is "stride" or "turn" && stride != null)
                    for (int i = 0; i < rays.Length; i++)
                        motion[i] = Mathf.Max(motion[i], Vector3.Distance(stride[i], feet[i]));
                MeasureMirror(rat, echo, middle, axis, phase);
                MirrorPreview(rat, echo, axis, phase);
                measured++;
            }

            probe.Sample = () =>
            {
                Check("the first animated pose is measured on the cast frame", Time.frameCount == castFrame);
                Sample("idle");
            };
            yield return null;
            rat.IsSprinting = true;
            DrillInput.Move = Vector2.up;
            var runStart = rat.CharacterController.transform.position;
            float limit = Time.time + .3f;
            while (Vector3.Dot(rat.CharacterController.transform.position - runStart, forward) < .10f && Time.time < limit)
                yield return new WaitForFixedUpdate();
            // 原版 Velocity 是传给 Move 的单步位移，动画实际读取的是每秒速度 SyncedVelocity。
            float travel = Vector3.Dot(rat.CharacterController.transform.position - runStart, forward);
            float speed = Vector3.ProjectOnPlane(rat.SyncedVelocity.Value, Vector3.up).magnitude;
            Room.Trace($"Mirror run distance={travel:F3} speed={speed:F3} step={rat.Velocity.magnitude:F4}");
            Check("running pose uses a moving rat", rat.IsGroundedOrClimbing && travel >= .10f && speed > .5f);
            probe.Sample = () => Sample("run");
            yield return null;
            yield return Delay(.06f);
            probe.Sample = () => Sample("stride");
            yield return null;
            var heading = rat.AllVisuals.forward;
            rat.FirstPersonCameraPosition.Rotate(Vector3.up, 32, Space.World);
            yield return Delay(.08f);
            probe.Sample = () => Sample("turn");
            yield return null;
            Check("all six running feet move within the mesh while the caster turns", motion.All(x => x > .025f) &&
                Vector3.Angle(heading, rat.AllVisuals.forward) > 8f && rat.SyncedVelocity.Value.magnitude > .5f);
            DrillInput.Move = Vector2.zero;
            rat.IsSprinting = false;
            rat.Velocity = Vector3.zero;
            AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            limit = Time.time + .45f;
            while (rat.AllVisuals.position.y < start.y + .07f && Time.time < limit)
                yield return null;
            Check("jump lifts the original and all six decoys", !rat.IsGroundedOrClimbing &&
                rat.AllVisuals.position.y > start.y + .05f && rays.All(t => t && t.position.y > start.y + .05f));
            probe.Sample = () => Sample("jump");
            yield return null;
            Check("six decoys share the same meshes through running, turning and jumping", measured == 5 &&
                meshes.Length >= 6 && meshes.All(m => m && m.vertexCount > 0) &&
                rays.All(t => t && meshes.SequenceEqual(Frames(t))));
            Room.Select(Course.Sprint);
            yield return null;
            yield return null;
            Check("reset releases all six decoys and their temporary meshes", !group &&
                rays.All(t => !t) && meshes.All(m => !m) &&
                animator.cullingMode == originalMode && animator.fireEvents == events);
            yield return CheckDecoyRecovery(rat, probe);
        }
        finally
        {
            if (rat)
                rat.IsSprinting = false;
            DrillInput.Move = priorMove;
            Object.Destroy(probe.gameObject);
        }
    }

    // 仅用 BakeMesh 的另一种参数作参照时，真鼠停留在倒地姿势也能得到零误差。
    // Build 27255890 的 rat 网格有 766 个顶点。20、238 各只绑定一只前脚，510 在鼠背。
    private static Vector3[] MeasureDecoyGroup(RatController rat, Transform[] rays, Vector3 forward, double cast,
        string phase, bool beforeAnimation = false)
    {
        var anim = rat.RatAnimation;
        var body = rat.AllVisuals;
        var skin = anim.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "rat");
        var right = Vector3.Cross(Vector3.up, forward);
        var feet = new Vector3[6];
        bool visible = true;
        float error = 0, angle = 0, gap = float.PositiveInfinity, length = float.PositiveInfinity;
        for (int i = 0; i < rays.Length; i++)
        {
            var ray = rays[i];
            var filters = ray.GetComponentsInChildren<MeshFilter>();
            var parts = new[] { "rat", "nose", "tail" }.Select(n => filters.FirstOrDefault(f => f.name == n)).ToArray();
            if (parts.Any(p => !p || !p.sharedMesh || !p.TryGetComponent<MeshRenderer>(out var surface) ||
                !surface.enabled || surface.forceRenderingOff) || parts[0].sharedMesh.vertexCount != 766 ||
                parts[1].sharedMesh.vertexCount != 128 || parts[2].sharedMesh.vertexCount != 96)
            {
                visible = false;
                break;
            }
            bool mirror = i is 0 or 5 || i == 2 + ((long)(cast * 1000) & 1);
            var turn = Quaternion.AngleAxis(360f * (i + 1) / 7, Vector3.up);
            Vector3 Map(Vector3 offset) => turn * (mirror ? Vector3.Reflect(offset, right) : offset);
            var mesh = parts[0];
            var vertices = mesh.sharedMesh.vertices;
            Vector3 At(int index) => mesh.transform.TransformPoint(vertices[index]);
            // 骨骼局部绑定点由原版 bindpose 与单骨权重独立确定。脚步变化读蒙皮后的局部值，排除整鼠平移。
            var left = anim.LeftFootTransform.TransformPoint(new Vector3(-.08959f, -.004277f, .054173f));
            var other = anim.RightFootTransform.TransformPoint(new Vector3(-.08959f, .004277f, .054173f));
            error = Mathf.Max(error, Vector3.Distance(At(20), ray.position + Map(left - body.position)),
                Vector3.Distance(At(238), ray.position + Map(other - body.position)));
            feet[i] = vertices[20];
            var nose = parts[1].transform.TransformPoint(parts[1].sharedMesh.vertices[87]);
            var tail = parts[2].transform.TransformPoint(parts[2].sharedMesh.vertices[13]);
            var facing = Map(body.forward);
            angle = Mathf.Max(angle, Vector3.Angle(ray.forward, facing));
            gap = Mathf.Min(gap, At(510).y - Mathf.Max(At(20).y, At(238).y));
            length = Mathf.Min(length, Vector3.Dot(nose - tail, facing));
        }
        Room.Trace($"Mirror six {phase} visible={visible} footError={error:F5} backGap={gap:F5} noseLead={length:F4} " +
            $"angle={angle:F3} frame={Time.frameCount} firstPerson={rat.InFirstPerson()} skinEnabled={skin.enabled}");
        Check($"first person keeps all six decoys upright and facing the correct way at {phase}",
            rat.InFirstPerson() && !skin.enabled && visible && gap > .03f && length > .1f && angle < 1f);
        if (!beforeAnimation)
            Check($"both feet on all six decoys match the animated bones at {phase}", visible && error < .008f);
        return visible ? feet : null;
    }

    private static IEnumerator CheckDecoyRecovery(RatController rat, MirrorPoseProbe probe)
    {
        var anim = rat.RatAnimation;
        var animator = anim.Animator;
        var mode = animator.cullingMode;
        bool events = animator.fireEvents;
        bool Down() => anim.Head.position.y < Mathf.Min(anim.LeftFootTransform.position.y, anim.RightFootTransform.position.y);
        try
        {
            // 批处理也要先写入真实的倒地动作。复苏时只冻结骨骼，按下技能前就还原原版裁剪。
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rat.StunServerRpc(3f);
            yield return Delay(.65f);
            Check("native stun puts this caster on its back", rat.IsStunnedOrDead() && !rat.InFirstPerson() && Down());
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            rat.ReviveServerRpc();
            yield return Delay(.65f);
            animator.cullingMode = mode;
            Check("first-person caster wakes with a culled, upside-down pose",
                rat.InFirstPerson() && !rat.IsStunnedOrDead() && rat.IsGroundedOrClimbing && Down());
            var forward = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
            double cast = rat.NetworkManager.ServerTime.Time;
            RoleRuntime.Press(RoleRuntime.Of(Job.Trickster));
            var group = Object.FindAnyObjectByType<FieldEffects>();
            var rays = DecoyRoutes(group);
            Check("a stale pose never draws on the cast frame, including hats", group && rays.All(t => t) &&
                group.GetComponentsInChildren<MeshRenderer>(true).All(p => !p.enabled || p.forceRenderingOff) &&
                animator.fireEvents == events && System.Math.Abs(Jobs.State(rat).BoostUntil - cast - 3) < .05);
            if (rays.Any(t => !t))
                yield break;
            yield return Delay(.25f);
            bool recovered = false;
            probe.Sample = () =>
            {
                recovered = !Down() && rays.All(t => t) &&
                    MeasureDecoyGroup(rat, rays, forward, cast, "recovery") != null;
            };
            yield return null;
            Check("the caster and all six routes recover together", recovered);
            rat.StunServerRpc(3f);
            yield return null;
            yield return null;
            Check("a new stun retires the whole group and releases the animator",
                !group && animator.cullingMode == mode && animator.fireEvents == events);
        }
        finally
        {
            animator.cullingMode = mode;
            Room.Select(Course.Sprint);
        }
    }

    // 旧版骨骼位置完全正确时，渲染出的鼠仍可能四脚朝上。直接比较真身和副本的世界空间顶点。
    private static void MeasureMirror(RatController rat, Transform echo, Vector3 middle, Vector3 forward, string phase)
    {
        var anim = rat.RatAnimation;
        var sources = anim.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var filters = echo.GetComponentsInChildren<MeshFilter>();
        var right = Vector3.Cross(Vector3.up, forward);
        var scratch = new Mesh();
        try
        {
            float error = 0;
            int compared = 0;
            (Vector3[] Real, Vector3[] Copy) World(string name)
            {
                var source = sources.First(p => p.name == name);
                var target = filters.First(p => p.name == name);
                // 独立参照。false 的顶点已有原鼠缩放，只补世界旋转和平移。
                // 副本则读取 MeshFilter 真正使用的顶点和完整的 localToWorld 变换。
                source.BakeMesh(scratch, useScale: false);
                var real = scratch.vertices;
                var copy = target.sharedMesh.vertices;
                var origin = source.transform.position;
                var rotation = source.transform.rotation;
                Check($"mirror {phase} {name} is complete", real.Length > 0 && real.Length == copy.Length &&
                    target.GetComponent<MeshRenderer>().enabled);
                for (int i = 0; i < real.Length; i++)
                {
                    real[i] = origin + rotation * real[i];
                    copy[i] = target.transform.TransformPoint(copy[i]);
                    var expected = real[i] - 2 * Vector3.Dot(real[i] - middle, right) * right;
                    error = Mathf.Max(error, Vector3.Distance(copy[i], expected));
                    compared++;
                }
                return (real, copy);
            }

            static (Vector3 Real, Vector3 Copy) Point((Vector3[] Real, Vector3[] Copy) mesh, Vector3 center)
            {
                int nearest = 0;
                for (int i = 1; i < mesh.Real.Length; i++)
                    if ((mesh.Real[i] - center).sqrMagnitude < (mesh.Real[nearest] - center).sqrMagnitude)
                        nearest = i;
                return (mesh.Real[nearest], mesh.Copy[nearest]);
            }

            var body = World("rat");
            var left = Point(body, anim.LeftFootTransform.position);
            var rightFoot = Point(body, anim.RightFootTransform.position);
            var head = Point(body, anim.Head.position);
            var nose = Point(World("nose"), anim.Head.position);
            var tip = anim.Animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "c_tail_05.x");
            var tail = Point(World("tail"), tip.position);
            float Length(Vector3[] vertices, Transform root) =>
                vertices.Max(v => Vector3.Dot(v, root.forward)) - vertices.Min(v => Vector3.Dot(v, root.forward));
            float realLength = Length(body.Real, rat.AllVisuals);
            float copyLength = Length(body.Copy, echo);
            Room.Trace($"Mirror {phase} vertices={compared} max error={error:F4} length={realLength:F3}/{copyLength:F3} " +
                $"feet={left.Real.y:F3}/{left.Copy.y:F3} " +
                $"{rightFoot.Real.y:F3}/{rightFoot.Copy.y:F3} head={head.Real.y:F3}/{head.Copy.y:F3} " +
                $"nose={nose.Real}/{nose.Copy} tail={tail.Real}/{tail.Copy}");
            Check($"mirror {phase} spans the full body from the original skeleton",
                realLength > Vector3.Distance(anim.Head.position, sources.First(p => p.name == "rat").rootBone.position) &&
                Mathf.Abs(realLength - copyLength) < .008f);
            Check($"mirror {phase} feet, head, nose and tail match the world reflection", error < .008f);
            Check($"mirror {phase} keeps both feet below its head and its nose ahead of the tail",
                head.Copy.y > Mathf.Max(left.Copy.y, rightFoot.Copy.y) &&
                Vector3.Dot(nose.Copy - tail.Copy, echo.forward) > .1f);
        }
        finally
        {
            Object.Destroy(scratch);
        }
    }

    private static void MirrorPreview(RatController rat, Transform echo, Vector3 forward, string phase)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return;
        var camera = GameCamera.instance.Cam;
        var position = camera.transform.position;
        var rotation = camera.transform.rotation;
        float fov = camera.fieldOfView;
        var hats = rat.RatAnimation.Animator.GetComponentInChildren<HatHolder>(true);
        var parts = rat.RatAnimation.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(m => m.name != "eyes_dead").Cast<Renderer>()
            .Concat(hats && hats.HatRenderers != null ? hats.HatRenderers : System.Array.Empty<Renderer>())
            .Select(m => (Mesh: m, m.enabled, m.gameObject.activeSelf)).ToArray();
        try
        {
            // 第一人称隐藏了自己的网格。只在离屏预览这一刻让两只鼠同时可见。
            foreach (var part in parts)
            {
                part.Mesh.gameObject.SetActive(true);
                part.Mesh.enabled = part.Mesh != rat.EarRenderer || !hats || !hats.CurrentHat || hats.CurrentHat.ShowEars;
            }
            var focus = (rat.AllVisuals.position + echo.position) * .5f;
            var offset = forward * .84f + Vector3.up * .22f;
            camera.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset));
            camera.fieldOfView = 37;
            Snapshot("mirror-" + phase);
        }
        finally
        {
            foreach (var part in parts)
            {
                part.Mesh.enabled = part.enabled;
                part.Mesh.gameObject.SetActive(part.activeSelf);
            }
            camera.transform.SetPositionAndRotation(position, rotation);
            camera.fieldOfView = fov;
        }
    }
}
