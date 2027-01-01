using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>
/// 盗梦镜厅窗外的倒挂街景。原版窗外只有运河、路灯、栏杆和两堵砖墙，没有别的房子，
/// 所以把这条街连同餐厅自己的外墙对折到天上。只有画面，没有碰撞和光源，随镜厅一起撤。
/// </summary>
internal static class NativeMirrorStreet
{
    internal const string GroupName = "RatLab · Folded street";
    // 倒挂街面的高度。北面压低，厨师站在大厅中间，从 3 米高的窗框下也能瞥见倒房子的窗。东面要高过对面 4.45 米的砖墙。待试玩。
    private const float NorthY = 7.2f, EastY = 9.5f;
    // 沿运河和窄街对折，餐厅的外墙落到河对岸和砖墙后面。对岸原有的栏杆路灯会折进屋里，不挂。
    private const float CanalZ = 18f, LaneX = 20.2f;
    private const float NorthWallZ = 8.85f, EastWallX = 15.85f, DiningSouthZ = -12f;
    // 倒房子背光，夜雾里只剩剪影，靠窗和路灯认出来。都是自发光，不照亮别处。待试玩。
    private const float WindowGlow = .5f, LampGlow = 1.6f;

    private static readonly int Emissive = Shader.PropertyToID("_EmissiveColor"), Base = Shader.PropertyToID("_BaseColor");
    private static readonly HashSet<string> Wall = new() { "Wall_Painted2", "Wall2_Painted", "VaultWall", "LightWood", "wall_with_window_metal" };

    internal static void Build(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var group = new GameObject(GroupName).transform;
        group.SetParent(parent, false);
        var meshes = roots.SelectMany(root => root.GetComponentsInChildren<MeshRenderer>()).Where(mesh => mesh.enabled && mesh.sharedMaterial).ToArray();
        var flame = meshes.First(mesh => mesh.name == "gracht_lantaarn").sharedMaterials.First(look => look.name == "GrachtLicht");

        var north = Side("North", new Vector3(0, NorthY, 2 * CanalZ), Vector3.right);
        var east = Side("East", new Vector3(2 * LaneX, EastY, 0), Vector3.forward);
        foreach (var mesh in meshes)
        {
            string look = mesh.sharedMaterial.name;
            var box = mesh.bounds;
            var side = box.max.z > NorthWallZ ? north : box.max.x > EastWallX && box.min.z > DiningSouthZ ? east : null;
            if (mesh.name == "gracht")
                Hang(mesh, north, mesh.sharedMaterials);
            else if (look == "OudeGrachtTiles")
                Hang(mesh, east, mesh.sharedMaterials);
            else if (mesh.name is "grachthek" or "gracht_lantaarn" && box.center.z < CanalZ)
                Tint(Hang(mesh, side, mesh.sharedMaterials), flame, LampGlow);
            else if (side && Wall.Contains(look))
                Tint(Hang(mesh, side, mesh.sharedMaterials), flame, 0);
            else if (side && look == "Glass")
                Tint(Hang(mesh, side, new[] { flame }), flame, WindowGlow);
        }

        Transform Side(string name, Vector3 at, Vector3 axis)
        {
            var side = new GameObject(name).transform;
            side.SetParent(group, false);
            side.localPosition = at;
            side.localRotation = Quaternion.AngleAxis(180f, axis);
            return side;
        }
    }

    private static MeshRenderer Hang(MeshRenderer source, Transform side, Material[] looks)
    {
        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(side, false);
        copy.localPosition = source.transform.position;
        copy.localRotation = source.transform.rotation;
        copy.localScale = source.transform.lossyScale;
        NativeMirrorHall.AddVisualMesh(copy.gameObject, source.GetComponent<MeshFilter>().sharedMesh, source, looks, receiveShadows: false);
        return copy.GetComponent<MeshRenderer>();
    }

    // 只改这一件的参数，不动原版材质，也不用另外回收。
    private static void Tint(MeshRenderer mesh, Material flame, float glow)
    {
        var looks = mesh.sharedMaterials;
        for (int i = 0; i < looks.Length; i++)
        {
            var block = new MaterialPropertyBlock();
            if (looks[i] == flame)
                block.SetColor(Emissive, flame.GetColor(Emissive) * glow);
            else
                block.SetColor(Base, Color.black);
            mesh.SetPropertyBlock(block, i);
        }
    }
}
