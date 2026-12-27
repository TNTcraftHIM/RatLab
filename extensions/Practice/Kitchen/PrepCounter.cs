using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Practice;

/// <summary>独立练习房的双面备餐柜。长边横过厨房或顺着北门，脚下的爬行层保持畅通。</summary>
internal static class PrepCounter
{
    private static readonly List<Material> Finishes = new();
    private static GameObject _counter;
    internal static GameObject Root => _counter;

    internal static void Place(bool alternate)
    {
        Clear();
        var shader = Shader.Find("HDRP/Lit");
        if (!shader || !shader.isSupported)
            shader = Shader.Find("HDRP/Unlit");
        if (!shader || !shader.isSupported)
        {
            Debug.LogWarning("RatLab · 备餐柜找不到可用的 HDRP 着色器，保留空地。");
            return;
        }

        // 纵柜南端止于 Z=-.22，距厨房碎屑刷新区北缘仍有 .22 的间隙。
        float length = alternate ? 1.20f : 2.04f;
        float depth = alternate ? .48f : .56f;
        const float height = 1.40f;
        // 根节点保留基础体唯一的碰撞盒。子节点仅共享内置立方体网格，抽屉与把手不会绊住鼠。
        _counter = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _counter.SetActive(false);
        _counter.name = "RatLab · 双面备餐柜";
        _counter.transform.SetPositionAndRotation(new Vector3(-2, 0, alternate ? .38f : .10f),
            Quaternion.Euler(0, alternate ? 90 : 0, 0));
        _counter.GetComponent<MeshRenderer>().enabled = false;
        var cube = _counter.GetComponent<MeshFilter>().sharedMesh;
        var box = _counter.GetComponent<BoxCollider>();
        box.size = new Vector3(length, height, depth);
        box.center = Vector3.up * (height * .5f);

        var frame = Finish("深色柜架", 57, 65, 64);
        var enamel = Finish("青瓷柜门", 80, 146, 137);
        var cream = Finish("象牙白抽屉", 235, 218, 180);
        var timber = Finish("榉木台面", 196, 135, 80);
        var brass = Finish("黄铜拉手", 230, 169, 73);
        var towel = Finish("砖红茶巾", 183, 64, 48);

        Block("踢脚", frame, 0, .06f, 0, length - .10f, .12f, depth - .08f);
        Block("柜架", frame, 0, .70f, 0, length - .06f, 1.16f, depth - .12f);
        Block("封边", brass, 0, 1.29f, 0, length - .024f, .02f, depth - .024f);
        Block("台面", timber, 0, 1.35f, 0, length, .10f, depth);
        int bays = alternate ? 2 : 3;
        float pitch = (length - .10f) / bays;
        for (int side = -1; side <= 1; side += 2)
        {
            float face = side * (depth * .5f - .048f);
            float pull = side * (depth * .5f - .021f);
            for (int i = 0; i < bays; i++)
            {
                float x = (i - (bays - 1) * .5f) * pitch;
                Block("柜门", enamel, x, .585f, face, pitch - .024f, .874f, .03f);
                Block("抽屉", cream, x, 1.15f, face, pitch - .024f, .21f, .03f);
                Block("抽屉拉手", frame, x, 1.15f, pull, .20f, .036f, .032f);
                Block("柜门拉手", brass, x + side * (pitch * .5f - .076f), .87f, pull, .032f, .16f, .032f);
            }

            float end = side * (length * .5f - .024f);
            Block("侧板", enamel, end, .70f, 0, .018f, 1.12f, depth - .09f);
            Block("挂杆", brass, end + side * .011f, 1.11f, 0, .022f, .04f, depth - .13f);
            Block("茶巾", towel, end + side * .013f, .90f, 0, .012f, .46f, .22f);
            for (int i = 0; i < 2; i++)
                Block("织边", cream, end + side * .020f, .71f + i * .036f, 0, .004f, .015f, .22f);
        }
        _counter.SetActive(true);
        Physics.SyncTransforms();

        Material Finish(string name, byte red, byte green, byte blue)
        {
            var material = new Material(shader) { name = name };
            Finishes.Add(material);
            material.SetColor(material.HasProperty("_BaseColor") ? "_BaseColor" : "_UnlitColor",
                new Color32(red, green, blue, 255));
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", .26f);
            return material;
        }

        void Block(string name, Material finish, float x, float y, float z, float width, float tall, float deep)
        {
            var part = new GameObject(name);
            part.transform.SetParent(_counter.transform, false);
            part.transform.localPosition = new Vector3(x, y, z);
            part.transform.localScale = new Vector3(width, tall, deep);
            part.AddComponent<MeshFilter>().sharedMesh = cube;
            part.AddComponent<MeshRenderer>().sharedMaterial = finish;
        }
    }

    internal static void Clear()
    {
        if (_counter)
        {
            // Destroy 延至帧末，同帧换局先同步撤掉旧柜的碰撞。
            _counter.SetActive(false);
            Object.Destroy(_counter);
        }
        _counter = null;
        foreach (var finish in Finishes)
            Object.Destroy(finish);
        Finishes.Clear();
    }
}
