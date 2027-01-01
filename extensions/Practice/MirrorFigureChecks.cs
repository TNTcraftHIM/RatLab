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
                // 左右对调是有意的，只比前后和高低。头骨离天花板的距离，上下应该相等。
                const string bone = "head.x";
                var head = source.GetComponentsInChildren<Transform>().First(t => t.name == bone);
                var copy = figure.GetComponentsInChildren<Transform>().First(t => t.name == bone);
                float scale = figure.lossyScale.y / source.lossyScale.y;
                var expected = new Vector3(head.position.x, 2f * NativeReorder.CeilingY - head.position.y, head.position.z);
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
        Object.Destroy(probe);

        // 家具也照天花板上下翻：桌面、椅子朝向和站在桌上的鼠要同时对得上，差几厘米鼻子就会戳穿倒挂的桌面。
        var hung = root.Find(NativeMirrorRoom.GroupName);
        Transform Copy(string name, Vector3 at) => hung.Cast<Transform>().Where(t => t.name == "RatLab · " + name)
            .OrderBy(t => LayoutDrills.Flat(t.position - at).magnitude).First();
        static float Off(Transform copy, Transform source) => new[] { Vector3.zero, Vector3.up, Vector3.forward }.Max(p =>
        {
            var expected = source.TransformPoint(p);
            expected.y = 2f * NativeReorder.CeilingY - expected.y;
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

        // 一局里会变的东西，楼上跟着变。笼子在后厨时没有倒影，搬进大厅才有。动完马上放回去。
        var cage = GameObject.Find("RatCage").transform.Find("cage");
        var flame = GameObject.Find("ReadyTable_2p (2)").transform.Find("Candle/candle").GetComponent<Renderer>();
        var cageCopy = Copy(cage.name, cage.position).GetComponent<Renderer>();
        var flameCopy = Copy(flame.name, flame.transform.position).GetComponent<Renderer>();
        var spawn = cage.position;
        bool burning = flame.enabled, mirrored = flameCopy.enabled;
        cage.position = new Vector3(-2.2f, spawn.y, -6.8f);
        flame.enabled = !burning;
        yield return null;
        yield return null;
        bool kitchen = cageCopy.enabled, followed = flameCopy.enabled == flame.enabled;
        cage.position = new Vector3(9f, spawn.y, 4.15f);
        yield return null;
        yield return null;
        float moved = Off(cageCopy.transform, cage);
        bool hall = cageCopy.enabled;
        cage.position = spawn;
        flame.enabled = burning;
        Check($"the mirrored cage and candle follow the real ones, off={moved * 100:F1}cm kitchen={kitchen} hall={hall} flame={burning}/{mirrored}/{followed}",
            moved < .02f && !kitchen && hall && mirrored == burning && followed);

        // 鼠钻进吧台底下的鼠道，靠倒过来的台面挡住它的倒影。台面和洞口没对准就会露出来。
        var bar = GameObject.Find("new_bar").transform;
        foreach (var part in new[] { bar, bar.Find("Plane.152") })
        {
            float barOff = Off(Copy(part.name, part.position), part);
            Check($"the mirrored bar part {part.name} covers the burrow, off={barOff * 100:F1}cm", barOff < .02f);
        }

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
        yield return ReorderBookView("mirror");

        // 死亡和掉线都要当场撤掉，不留物件。只动没人控制的两只鼠，练习房不会给它们生成幽灵。
        Exercises.Mice[2].RatStateVar.Value = RatController.RatState.Dead;
        Exercises.Mice[3].NetworkObject.Despawn();
        yield return null;
        yield return null;
        Check("a dead rat and a disconnected rat take their figures with them", NativeMirrorFigures.Count == 3 &&
            root.Cast<Transform>().Count(t => t.name.StartsWith(NativeMirrorFigures.FigurePrefix)) == 3);
    }
}
