using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// 原版的反向动力学每帧先把骨骼归位再重算，只有人影抄完的这一刻两边才对得上。
[DefaultExecutionOrder(20001)]
internal sealed class MirrorFigureProbe : MonoBehaviour
{
    internal System.Action Sample;

    private void LateUpdate()
    {
        var read = Sample;
        Sample = null;
        read?.Invoke();
    }
}

// 原版写完手臂后、倒影抄姿势前，借一帧让左右手一起抬到脸旁。
[DefaultExecutionOrder(19999)]
internal sealed class MirrorChefReach : MonoBehaviour
{
    internal ChefController Chef;

    private void LateUpdate()
    {
        if (!Chef)
            return;
        foreach (var hand in new[] { Chef.LeftChefHand, Chef.RightChefHand })
        {
            // 按原版腕、肘、肩的层级转动上臂，不改骨长，手仍由原版对齐腕骨。
            var wrist = hand.AttachedTo;
            var shoulder = wrist.parent.parent;
            var aim = Chef.Visuals.forward + Vector3.up * (Chef.HeadTransform.position.y - shoulder.position.y);
            shoulder.rotation = Quaternion.FromToRotation(wrist.position - shoulder.position, aim) * shoulder.rotation;
            hand.UpdatePosition();
        }
        Chef = null;
    }
}

internal static partial class RoomChecks
{
    // 倒影照本体摆，位置和姿势都直接量场景里的骨骼，不调用搭建代码算目标。
    private static IEnumerator CheckMirrorFigures()
    {
        var root = GameObject.Find(NativeMirrorHall.RootName).transform;
        var rat = Exercises.Mice[0];
        var hidden = Exercises.Mice[1];
        var chef = Exercises.Chef;
        Transform Figure(PlayerController body) => root.Cast<Transform>().Where(t =>
            t.name == NativeMirrorFigures.FigurePrefix + body.name).OrderBy(t => Gap(t, Visuals(body))).FirstOrDefault();
        static Transform Visuals(PlayerController body) => body is RatController r ? r.AllVisuals : ((ChefController)body).Visuals;
        static float Gap(Transform copy, Transform source) => LayoutDrills.Flat(copy.position - source.position).magnitude;
        static int Drawn(Transform figure) => figure.GetComponentsInChildren<Renderer>().Count(r => r.enabled);

        // 吧台后和前厅各放一只鼠，厨师站在十字通道上。
        ReorderPosition(rat, new Vector3(6.6f, 0f, 2.6f), Vector3.forward);
        ReorderPosition(hidden, new Vector3(3.6f, 0f, -7.4f), Vector3.right);
        ReorderPosition(chef, new Vector3(8.03f, 0f, 2.4f), Vector3.back);
        yield return Delay(.6f);
        DrillInput.Move = Vector2.up;
        yield return Delay(.3f);

        Check("every live body has one mirrored figure without colliders", NativeMirrorFigures.Count == 5 &&
            root.Cast<Transform>().Count(t => t.name.StartsWith(NativeMirrorFigures.FigurePrefix)) == 5 &&
            !root.GetComponentInChildren<Collider>(true));
        var probe = root.gameObject.AddComponent<MirrorFigureProbe>();
        float chefSize = 0, reflectedSize = 0, chefScale = 0;
        probe.Sample = () =>
        {
            foreach (var body in new PlayerController[] { rat, hidden, chef })
            {
                var source = Visuals(body);
                var figure = Figure(body);
                // 左右对调是有意的，只比前后和高低。头离天花板的距离应该等于本体头骨离地的距离。
                const string bone = "head.x";
                var head = source.GetComponentsInChildren<Transform>().First(t => t.name == bone);
                var copy = figure.GetComponentsInChildren<Transform>().First(t => t.name == bone);
                // 吧台上方另有一圈低吊顶，鼠的倒影挂在那下面，从大厅才看得见。
                float ceiling = body == hidden ? 2.98f : NativeMirrorHall.CeilingY;
                float scale = figure.lossyScale.y / source.lossyScale.y;
                var expected = new Vector3(head.position.x, ceiling - head.position.y, head.position.z);
                float off = Vector3.ProjectOnPlane(copy.position - expected, source.right).magnitude;
                Room.Trace($"Mirror {body.name} gap={Gap(figure, source) * 100:F1}cm head off={off * 100:F1}cm " +
                    $"scale={scale:F2} drawn={Drawn(figure)}");
                Check($"{body.name} hangs within 5 cm of the body and keeps its pose", Gap(figure, source) < .05f &&
                    off < .05f && figure.up.y < -.9f && Drawn(figure) > 0);
                if (body == chef)
                {
                    // 同帧量两副骨架。把实测缩放代回目标位置，旧版半大的倒影也能过关。
                    static float Span(Transform model, Transform skull) => Vector3.Distance(skull.position,
                        model.GetComponentsInChildren<Transform>(true).First(t => t.name == "foot.l").position);
                    chefSize = Span(source, head);
                    reflectedSize = Span(figure, copy);
                    chefScale = scale;
                }
            }
        };
        yield return null;
        yield return null;
        Check($"mirror chef keeps full size head to foot, {chefSize:F3} m vs {reflectedSize:F3} m",
            chefSize > 0 && Mathf.Abs(chefScale - 1f) < .01f && Mathf.Abs(reflectedSize - chefSize) < .01f);
        DrillInput.Move = Vector2.zero;
        Snapshot("mirror-look-up", width: 640, height: 360);
        yield return MirrorChefOverlap(chef, Figure(chef), probe);
        Object.Destroy(probe);

        // 家具也照天花板上下翻：桌面、椅子朝向和站在桌上的鼠要同时对得上，差几厘米鼻子就会戳穿倒挂的桌面。
        var hung = root.Find(NativeMirrorHall.CeilingGroupName);
        Transform Copy(string name, Vector3 at) => hung.Cast<Transform>().Where(t => t.name == "RatLab · Mirror " + name)
            .Select(t => t.GetChild(0)).OrderBy(t => LayoutDrills.Flat(t.position - at).magnitude).First();
        static float Off(Transform copy, Transform source) => new[] { Vector3.zero, Vector3.up, Vector3.forward }.Max(p =>
        {
            var expected = source.TransformPoint(p);
            expected.y = NativeMirrorHall.CeilingY - expected.y;
            return (copy.TransformPoint(p) - expected).magnitude;
        });
        var table = GameObject.Find("ReadyTable_2p (2)").transform.Find("table_round");
        var chair = GameObject.Find("stoel_thick (9)").transform;
        float tableOff = Off(Copy("table_round", table.position), table), chairOff = Off(Copy(chair.name, chair.position), chair);
        Check($"the hanging table and chair are true mirror images, off={tableOff * 100:F1}cm {chairOff * 100:F1}cm", tableOff < .02f && chairOff < .02f);
        float top = table.GetComponent<MeshRenderer>().bounds.max.y;
        float below = Copy("table_round", table.position).GetComponent<MeshRenderer>().bounds.min.y;
        ReorderPosition(rat, new Vector3(table.position.x + .25f, top + .05f, table.position.z + .1f), Vector3.forward);
        yield return Delay(.5f);
        float feet = rat.CharacterController.bounds.min.y - top, hanging = below - Figure(rat).position.y;
        Check($"a rat on the table hangs off the mirrored tabletop, feet={feet * 100:F1}cm root below={hanging * 100:F1}cm",
            feet is > -.02f and < .1f && hanging > .05f && hanging < .25f);

        // 帽子是另外生成的，换上的下一帧整个人影重搭。
        int bare = Drawn(Figure(hidden));
        hidden.HatIndexVar.Value = GameManager.instance.IdToHat.Keys.Max();
        yield return Delay(.2f);
        int hat = hidden.HatHolder.HatRenderers.Length;
        Check($"a new hat with {hat} parts reaches the reflection", hat > 0 && NativeMirrorFigures.Count == 5 &&
            root.Cast<Transform>().Count(t => t.name.StartsWith(NativeMirrorFigures.FigurePrefix)) == 5 &&
            Drawn(Figure(hidden)) >= bare + hat - 1);

        // 原版镜头有时会隐藏洞口的陪练鼠。再让本人进出同一个拱顶，第一人称看不见自己时也要有洞外倒影。
        var bar = GameObject.Find("new_bar").transform;
        var cabinet = bar.GetComponent<MeshCollider>();
        var mouth = bar.Find("Plane.152").GetComponent<MeshCollider>();
        IEnumerator Bar(RatController mouse, bool self)
        {
            var figure = Figure(mouse);
            int visible = Drawn(figure);
            // Build 27255890 的主柜底、洞口拱顶和台面分别高 0.294、0.239、1.394 米。
            foreach (var (part, feetAt, roof) in new[]
            {
                ("inside", new Vector3(5.67f, 0f, -7.4f), cabinet),
                ("north mouth", new Vector3(5.672f, 0f, -4.69f), mouth),
                ("outside north", new Vector3(5.672f, 0f, -4.31f), null),
                ("west mouth", new Vector3(5.30f, 0f, -9.245f), mouth),
                ("outside west", new Vector3(4.96f, 0f, -9.245f), null),
                ("countertop", new Vector3(5.67f, 1.394f, -6.8f), null)
            })
            {
                ReorderPosition(mouse, feetAt, Vector3.forward);
                yield return Delay(.3f);
                var bounds = mouse.CharacterController.bounds;
                var up = new Ray(bounds.center, Vector3.up);
                bool overhead = roof ? roof.Raycast(up, out _, .3f) :
                    !cabinet.Raycast(up, out _, .3f) && !mouth.Raycast(up, out _, .3f);
                bool real = mouse.RatAnimation.RatRenderers.Any(r => r && r.enabled && !r.forceRenderingOff);
                int drawn = Drawn(figure);
                float gap = Gap(figure, mouse.AllVisuals);
                Check($"mirror bar {part} at {bounds.center:F3} draws {drawn}/{visible} parts " +
                    $"self={self} real={real} roof={overhead} gap={gap:F3} teleport={(bool)mouse.GetCurrentTeleport()}",
                    overhead && LayoutDrills.Flat(bounds.center - feetAt).magnitude < .03f &&
                    Mathf.Abs(bounds.min.y - feetAt.y) < .08f && !mouse.GetCurrentTeleport() &&
                    (self ? mouse.InFirstPerson() : real || roof == mouth) &&
                    gap < .05f && visible > 0 && drawn == (roof ? 0 : visible));
            }
        }
        yield return Bar(hidden, false);

        // 完全隐身和套身都是关掉本体的绘制，倒影要跟着消失。
        var meshes = hidden.AllVisuals.GetComponentsInChildren<Renderer>();
        foreach (var mesh in meshes)
            mesh.forceRenderingOff = true;
        yield return null;
        yield return null;
        Check("a fully hidden body leaves no reflection", Drawn(Figure(hidden)) == 0);
        foreach (var mesh in meshes)
            mesh.forceRenderingOff = false;
        ReorderPosition(hidden, new Vector3(-2f, 0f, -5f), Vector3.right);
        yield return Delay(.3f);
        Check("a rat in the kitchen has no reflection over the dining room", Drawn(Figure(hidden)) == 0);
        yield return Bar(rat, true);
        yield return ReorderBookView("mirror");

        // 死亡和掉线都要当场撤掉，不留物件。只动没人控制的两只鼠，练习房不会给它们生成幽灵。
        Exercises.Mice[2].RatStateVar.Value = RatController.RatState.Dead;
        Exercises.Mice[3].NetworkObject.Despawn();
        yield return null;
        yield return null;
        Check("a dead rat and a disconnected rat take their figures with them", NativeMirrorFigures.Count == 3 &&
            root.Cast<Transform>().Count(t => t.name.StartsWith(NativeMirrorFigures.FigurePrefix)) == 3);
    }

    // 站直和起身时量到真的帽顶。只查绘制中的三角面，裁掉的顶点仍留在网格里。
    private static IEnumerator MirrorChefOverlap(ChefController chef, Transform figure, MirrorFigureProbe probe)
    {
        static bool Draws(Renderer r) => r && r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff;
        var originals = chef.Visuals.GetComponentsInChildren<SkinnedMeshRenderer>()
            .Where(Draws)
            .Select(r => (Part: r, Mesh: r.sharedMesh)).ToArray();
        // Build 27255890 的两个 hand1 共用一张网格，袖子可能合在 body。分开辨认，免得少一只手也通过。
        SkinnedMeshRenderer Palm(ChefHand hand) => originals.Single(o =>
            o.Part.name == "hand1" && o.Part.transform.IsChildOf(hand.transform)).Part;
        var left = Palm(chef.LeftChefHand);
        var right = Palm(chef.RightChefHand);
        var sleeves = originals.Where(o => o.Part.name is "body" or "hands").ToArray();
        var reach = probe.gameObject.AddComponent<MirrorChefReach>();
        var skins = figure.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var surfaces = figure.GetComponentsInChildren<MeshRenderer>(true);
        var posture = chef.MovementStateVar.Value;
        var pose = new Mesh();

        // BakeMesh(false) 的顶点已含缩放，和分身姿势检查一样只补世界旋转和平移。
        float Height(SkinnedMeshRenderer part, bool highest)
        {
            part.BakeMesh(pose, useScale: false);
            var t = part.transform;
            var origin = t.position;
            var rotation = t.rotation;
            var heights = pose.vertices.Select(v => (origin + rotation * v).y);
            return highest ? heights.Max() : heights.Min();
        }

        IEnumerator Measure(string step, bool prone)
        {
            yield return Delay(.6f);
            float top = 0, bottom = float.PositiveInfinity;
            bool intact = false, complete = false;
            string lowest = null;
            if (step == "raised")
                reach.Chef = chef;
            void Include(float y, string part)
            {
                if (y < bottom)
                    (bottom, lowest) = (y, part);
            }
            probe.Sample = () =>
            {
                intact = originals.Count(o => o.Part.name is "head" or "hat") == 2 &&
                    originals.All(o => Draws(o.Part) && o.Part.sharedMesh == o.Mesh);
                top = originals.Where(o => o.Part.name is "head" or "hat").Max(o => Height(o.Part, true));
                if (step == "raised")
                {
                    float line = NativeMirrorHall.CeilingY - top;
                    float l = Height(left, true), r = Height(right, true), arms = sleeves.Max(o => Height(o.Part, true));
                    Check($"both hands and sleeves would cross the cut, left={l:F3} right={r:F3} arms={arms:F3} line={line:F3}",
                        l > line && r > line && arms > line);
                }
                complete = originals.GroupBy(o => o.Mesh).All(g =>
                    skins.Count(s => Draws(s) && s.sharedMesh == g.Key) == g.Count()) && !surfaces.Any(Draws);
                foreach (var skin in skins.Where(Draws))
                    Include(Height(skin, false), skin.name);
                foreach (var surface in surfaces.Where(Draws))
                {
                    var mesh = surface.GetComponent<MeshFilter>().sharedMesh;
                    var vertices = mesh.vertices;
                    var world = surface.transform.localToWorldMatrix;
                    foreach (int index in mesh.triangles)
                        Include(world.MultiplyPoint3x4(vertices[index]).y, surface.name);
                }
            };
            yield return null;
            Check($"mirror chef {step} keeps real body, top={top:F3} reflected bottom={bottom:F3} lowest={lowest} complete={complete}",
                intact && chef.MovementStateVar.Value == (prone ? ChefMovementState.Prone : ChefMovementState.Default) &&
                (prone ? complete && bottom > top : !complete && Mathf.Abs(bottom - top) < .01f));
            if (step != "restored" && Room.HasArg("-ratlab-preview"))
                MirrorChefPictures(chef, step);
        }

        try
        {
            // 从东西两桌以南的通道看向厨师，鼠眼和正面照都对准上下两层之间。
            var center = new Vector3(8.03f, 0f, 2.4f);
            ReorderPosition(chef, center, Vector3.left);
            ReorderPosition(Exercises.Mice[0], center + Vector3.left * 3f,
                Vector3.right * 3f + Vector3.up * (NativeMirrorHall.CeilingY * .5f));
            yield return Measure("standing", false);
            yield return Measure("raised", false);
            chef.MovementStateVar.Value = ChefMovementState.Prone;
            yield return Measure("prone", true);
            chef.MovementStateVar.Value = posture;
            yield return Measure("restored", false);
        }
        finally
        {
            chef.MovementStateVar.Value = posture;
            Object.Destroy(reach);
            Object.Destroy(pose);
        }
    }

    private static void MirrorChefPictures(ChefController chef, string step)
    {
        var camera = GameCamera.instance.Cam;
        var view = camera.transform;
        var saved = new Pose(view.position, view.rotation);
        float fov = camera.fieldOfView;
        try
        {
            Snapshot($"mirror-{step}-rat", width: 640, height: 360);
            var center = chef.Visuals.position;
            center.y = NativeMirrorHall.CeilingY * .5f;
            view.SetPositionAndRotation(center + Vector3.left * 4f, Quaternion.LookRotation(Vector3.right));
            camera.fieldOfView = 70f;
            Snapshot($"mirror-{step}-front", width: 640, height: 360);
        }
        finally
        {
            camera.fieldOfView = fov;
            view.SetPositionAndRotation(saved.position, saved.rotation);
        }
    }
}
