using System;
using UnityEngine;
using static RatLab.Rooms.NativeRoomComposer;

namespace RatLab.Rooms;

/// <summary>在传菜间和原厨房之间放一面共用的鼠洞墙，原货架不动。</summary>
internal static class NativePantry
{
    // 只从备货间副本中去掉洞前的酒桶和两把叠放的椅子，留出转身空间。
    internal static bool AtHatch(string name) => name is "Fust (4)" or "chair_v2 (31)" or "chair_v2 (32)";

    internal static void Build(Transform root)
    {
        var originals = root.gameObject.scene.GetRootGameObjects();
        Transform Find(string name, Vector3 point)
        {
            var found = Array.Find(originals, go => go.name == name &&
                (go.transform.position - point).sqrMagnitude < .0001f);
            return found ? found.transform : throw new InvalidOperationException($"Missing pantry landmark {name}.");
        }

        Find("stellingkast (12)", new Vector3(-5.243f, .353f, -9.179f));
        var wall = Find("wall (39)", new Vector3(-5, 0, -10)).Find("Plane.021");
        var arch = Find("wall_with_rathole (2)", new Vector3(1, 0, -10)).Find("Plane.045");
        if (!wall || !arch)
            throw new InvalidOperationException("Missing kitchen wall or arch.");

        var hatch = new GameObject("RatLab · Pantry hatch").transform;
        hatch.SetParent(root, false);
        var east = Quaternion.LookRotation(Vector3.up, Vector3.back);
        var west = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        // 两格合计 Z = -11…-7。原洞在南端向内 1/5 处，3.25 米宽的墙让洞心正对架底的 -9.60。
        // 共用一份厚 40 厘米的拱面，两边都用原楼板承重，孔内没有门槛。
        Panel(hatch, wall, east, new Vector3(-6, 2.2f, -10.625f), new Vector3(.4f, 4.4f, .75f));
        Panel(hatch, arch.Find("Cube.240"), east, new Vector3(-6, .24f, -8.625f), new Vector3(.4f, .48f, 3.25f));
        Panel(hatch, arch, east, new Vector3(-6, 2.44f, -8.625f), new Vector3(.4f, 3.92f, 3.25f));

        // 厨房一面接原墙的瓷砖。踢脚线两头都用朝向洞口的封边，北端只在传菜间侧收短避让转角。
        var tile = wall.Find("Plane.042");
        var face = Quaternion.LookRotation(Vector3.right, Vector3.forward);
        Panel(hatch, tile, face, new Vector3(-5.795f, 1.09f, -9), new Vector3(.01f, 1.22f, 4));
        var south = arch.Find("Cube.240/Cube.333");
        var north = arch.Find("Cube.240/Cube.261");
        Side(-11, -9.81f, south, north);
        Side(-9.39f, -7, north, south);

        void Side(float start, float end, Transform pantry, Transform kitchen)
        {
            float z = (start + end) * .5f, span = end - start;
            Panel(hatch, tile, face, new Vector3(-5.795f, .286f, z), new Vector3(.01f, .388f, span));
            Panel(hatch, kitchen, west, new Vector3(-5.775f, .046f, z), new Vector3(.05f, .092f, span));
            float trim = end == -7 ? .20f : 0;
            Panel(hatch, pantry, east, new Vector3(-6.225f, .046f, z - trim * .5f), new Vector3(.05f, .092f, span - trim));
        }
    }
}
