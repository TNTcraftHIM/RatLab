using System.Linq;
using RatLab.Rooms;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 直达、菜单重开和同场切图都查实际交给原版相机的网格。只数角点分不出实心桌面和空框。
    private static void CheckReorderInk(int layout)
    {
        var map = GameObject.Find("/Minimap").transform;
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var layers = map.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RatLab · Floor plan").ToArray();
        void Expect(string what, bool ok) => Check($"Tab layout {layout} {what}", ok);
        // 血月不动场地，用的就是原版那张平面图。
        if (layout is 0 or NativeStormCycle.Layout)
        {
            Expect("no leftover layer or paper cuts", layers.Length == 0 && paper && paper.name != "RatLab · Floor plan");
            return;
        }
        var layer = layers.Length == 1 ? layers[0] : null;
        var mesh = layer?.GetComponent<MeshFilter>()?.sharedMesh;
        if (layout == NativeStormCycle.Layout && !mesh)
        {
            Expect("blood moon keeps the original map", paper && paper.name != "RatLab · Floor plan" && layers.Length <= 1);
            return;
        }
        var renderer = layer?.GetComponent<MeshRenderer>();
        if (!mesh || !renderer || !renderer.enabled || !layer.gameObject.activeInHierarchy)
        {
            Expect("one visible floor plan", false);
            return;
        }

        var points = mesh.vertices;
        var uv = mesh.uv;
        var source = quad.GetComponent<MeshRenderer>().sharedMaterial;
        var paint = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(paint);
        Expect("stock texture and minimap layer", layer.gameObject.layer == quad.gameObject.layer &&
            renderer.sharedMaterials.Length == mesh.subMeshCount && renderer.sharedMaterials.All(m => m == source) &&
            !paint.GetTexture("_UnlitColorMap") && uv.Length == points.Length);
        bool walls = layout is 5 or 6 or 7 or 10 or 11 or 12 or 13 or 16;
        if (walls)
            Expect("walls sample a strip of the stock drawing", uv.Length == points.Length &&
                mesh.GetTriangles(0).Select(i => uv[i]).Distinct().Count() >= 4);
        if (layout is not (2 or 3 or 4 or 5 or 8 or 9 or 11 or 12 or 13 or 15 or 16 or 22))
            return;

        int furniture = mesh.subMeshCount - (layout is 15 or 16 ? 2 : 1);
        if (furniture < 0)
        {
            Expect("furniture and ramp marks have distinct colours", false);
            return;
        }
        var faces = mesh.GetTriangles(furniture);
        renderer.GetPropertyBlock(paint, furniture);
        var grey = paint.GetColor("_UnlitColor");
        // 亮度会随颜色空间换算。家具应是实色灰，墙、管线和角标仍用底图本色。
        Expect($"solid furniture uses grey {grey}", grey.r > 0 && grey.r < source.GetColor("_UnlitColor").r &&
            grey.r == grey.g && grey.g == grey.b && grey.a == 1 && uv.Length == points.Length &&
            faces.Select(i => uv[i]).Distinct().Count() == 1 && (!walls || furniture == 1));

        // 从上方检查有向三角面。轮廓经过中心附近时，另取四个角内的落点和外缘对照。
        bool Covers(int[] triangles, Vector3 p)
        {
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = points[triangles[i]] - p;
                var b = points[triangles[i + 1]] - p;
                var c = points[triangles[i + 2]] - p;
                if (Vector3.Cross(a, b).y >= -.00001f && Vector3.Cross(b, c).y >= -.00001f &&
                    Vector3.Cross(c, a).y >= -.00001f && Vector3.Cross(b - a, c - a).y > 0)
                    return true;
            }
            return false;
        }
        var all = mesh.triangles;
        bool Marked(Vector3 p) => Covers(all, p);
        bool Filled(Vector3 p) => Covers(faces, p);
        bool Solid(Vector3 center, Vector3 x, Vector3 z) => Filled(center) &&
            new[] { x + z, x - z, -x + z, -x - z }.All(corner => Filled(center + corner * .85f) &&
                faces.Any(i => LayoutDrills.Flat(points[i] - center - corner).sqrMagnitude < .01f));
        bool Box(Bounds b) => Solid(b.center, Vector3.right * b.extents.x, Vector3.forward * b.extents.z);
        static Vector3 P(float x, float z) => new(x, 0, z);

        if (layout is 2 or 3 or 4 or 5 or 8 or 9 or 15 or 16 or 22)
        {
            static Bounds Top(string name) =>
                GameObject.Find("/" + name + "/table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
            Expect("filled four-top", Box(Top("ReadyTable (6)")));
            if (layout is 2 or 3 or 4 or 5)
            {
                var top = Top("BigTable/ReadyTable (12)");
                top.Encapsulate(Top("BigTable/ReadyTable (13)"));
                Expect("both halves of the long table filled", Box(top));
            }
            if (layout is 15 or 16)
            {
                var high = GameObject.Find("/GameObject (4)/table_high (1)").transform;
                var b = high.GetComponent<MeshFilter>().sharedMesh.bounds;
                Expect("high table keeps its angle", Solid(high.TransformPoint(b.center),
                    high.TransformVector(Vector3.right * b.extents.x), high.TransformVector(Vector3.up * b.extents.y)));
            }
            for (int n = layout is 2 or 3 or 4 or 5 ? 3 : 2; n <= 4; n++)
            {
                var round = GameObject.Find($"/ReadyTable_2p ({n})/table_round").transform;
                var b = round.GetComponent<MeshFilter>().sharedMesh.bounds;
                var center = round.TransformPoint(b.center);
                float radius = round.TransformVector(Vector3.right * b.extents.x).magnitude;
                Expect($"round table {n} filled without square corners", Filled(center) &&
                    new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back }.All(dir =>
                        Filled(center + dir * radius) && !Filled(center + Quaternion.Euler(0, 45, 0) * dir * (radius * 1.3f))));
            }
        }
        if (layout == 11)
        {
            Expect("dispatch shelf over both racks", Box(new Bounds(P(-9, -12.50f), P(1, 3.54f))));
            Expect("no new ink across dispatch doors", !Marked(P(-9, -7)) && !Marked(P(-6, -10)) && !Marked(P(-6, -16)));
        }
        if (layout == 12)
            Expect("glasswash counter", Box(new Bounds(P(4, -16), P(.986f, 1.746f))));
        if (layout is 12 or 13 or 16)
        {
            var panels = paper.vertices;
            bool PaperCut(Vector3 center)
            {
                var p = quad.InverseTransformPoint(center);
                for (int i = 0; i < panels.Length; i += 4)
                    if (p.x >= panels[i].x && p.x <= panels[i + 2].x && p.y >= panels[i].y && p.y <= panels[i + 2].y)
                        return false;
                return true;
            }
            bool Door(Vector3 p) => PaperCut(p) && !Marked(p);
            Expect("both alley doors open with intact jambs",
                new[] { -.5f, 0, .5f }.All(side => Door(P(2, -18 + side)) && Door(P(6, -13.45f + side))) &&
                new[] { -.75f, .75f }.All(side => !PaperCut(P(2, -18 + side)) && !PaperCut(P(6, -13.45f + side))));
            Expect("north and south walls join stock sides at the southeast corner",
                Marked(P(4, -19)) && Marked(P(4, -12.45f)) && Marked(P(6, -18.675f)) &&
                !Marked(P(2, -16)) && !Marked(P(6, -16)));
            if (layout == 12)
                return;
            Expect("both kitchen arches open", Door(P(-2, 3)) && Door(P(2, -3.275f)));
            Expect("kitchen island and south alley rack", Box(new Bounds(P(-2, -2.5f), P(1.54f, 2.32f))) &&
                Box(new Bounds(P(4, -16), P(.78f, 1.8f))));
            var names = layer.GetComponentsInChildren<TextMeshPro>();
            Expect("only the alley is labelled", names.Length == 1 && names[0].isActiveAndEnabled &&
                names[0].text == AnnexNames.Words["rooms.south-alley"] &&
                LayoutDrills.Flat(names[0].transform.position - P(4.15f, -14.35f)).sqrMagnitude < .01f);
        }
        if (layout is 15 or 16)
        {
            renderer.GetPropertyBlock(paint, mesh.subMeshCount - 1);
            var arrow = paint.GetColor("_UnlitColor");
            Expect("ramp markings contrast with furniture", arrow.a == 1 && arrow.r > grey.r);
            // 北窗圆桌会碰到原墙。沿小地图相机的视线量到 Quad 的距离，正值表示在墙纸后面。
            var normal = quad.forward;
            float facing = Vector3.Dot(normal, MinimapCamera.instance.transform.forward);
            float Depth(int i) => Vector3.Dot(normal, layer.TransformPoint(points[i]) - quad.position) / facing;
            var marks = mesh.GetTriangles(mesh.subMeshCount - 1);
            Expect("original walls cover ramp marks and furniture in that order", facing != 0 &&
                marks.Length > 0 && faces.Length > 0 && marks.Min(Depth) > 0 && marks.Max(Depth) < faces.Min(Depth));
            var ramp = layout == 15 ? NativeGravityAnomaly.RampBounds : NativeClosingTime.RampBounds;
            Expect("ramp outline with a clear lane", ramp.size.x > 0 && ramp.size.z > 0 &&
                Marked(ramp.min) && Marked(ramp.max) && !Marked(ramp.center + Vector3.right * .25f));
        }
        if (layout == 16)
        {
            Expect("closing tables and chair stack", Box(NativeClosingTime.TableBounds) && Box(NativeClosingTime.ChairBounds));
            Expect("loading ramp and uphill arrow", Marked(P(11.17f, .34f)) && Marked(P(11.17f, 3.08f)) &&
                Marked(P(10.79f, 2.60f)) && Marked(P(11.55f, 2.60f)));
        }
        if (layout == 15)
        {
            Expect("two upturned tables", Box(NativeGravityAnomaly.Bunker1Bounds) && Box(NativeGravityAnomaly.Bunker2Bounds));
            Expect("three treads and uphill arrow", Marked(P(11.01f, 1.6375f)) && Marked(P(11.01f, 2.375f)) &&
                Marked(P(11.01f, 3.1125f)) && Marked(P(10.84f, 3.675f)) && Marked(P(11.18f, 3.675f)));
            foreach (var (deck, yaw) in new[] { (NativeGravityAnomaly.Float1Bounds, 0f), (NativeGravityAnomaly.Float2Bounds, 14f) })
            {
                var turn = Quaternion.Euler(0, yaw, 0);
                Expect($"floating deck at {deck.center:F2} has gaps and a clear centre", !Marked(deck.center) &&
                    new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back }.All(dir =>
                        Marked(deck.center + turn * dir * deck.extents.x) &&
                        !Marked(deck.center + turn * (dir + Vector3.Cross(dir, Vector3.up) / 3) * deck.extents.x)));
            }
        }
    }
}
