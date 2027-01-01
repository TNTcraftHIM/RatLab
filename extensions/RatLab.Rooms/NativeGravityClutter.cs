using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>失重厅顶上飘着的桌椅和餐具。只有画面，没有碰撞，全都高过老鼠能跳到的地方。</summary>
internal static class NativeGravityClutter
{
    private const string Dining = "ReadyTable (6)/", Small = "ReadyTable_2p (2)/", High = "GameObject (4)/";

    // 一件东西由前厅的哪些原件拼成。整桌连盘子、刀叉一起翻，餐具才像粘在桌面上。
    private static readonly Dictionary<string, string[]> Donors = new(StringComparer.Ordinal)
    {
        ["banquet"] = new[]
        {
            Dining + "table_rectangular (3)", Dining + "PlacematWithCutlery (1)", Dining + "PlacematWithCutlery (2)",
            Dining + "PlacematWithCutlery (3)", Dining + "PlacematWithCutlery (4)"
        },
        ["supper"] = new[] { Small + "table_round", Small + "PlacematWithCutlery (3)", Small + "PlacematWithCutlery (4)" },
        ["table"] = new[] { Small + "table_round" },
        ["chair"] = new[] { "stoel_thick (7)" },
        ["seat"] = new[] { "chair_v2 (67)" },
        ["stool"] = new[] { "kruk_round (3)" },
        ["crate"] = new[] { "kratje (16)" },
        ["menu"] = new[] { "menu (9)" },
        ["painting"] = new[] { "painting" },
        ["portrait"] = new[] { "painting2" },
        ["bottle"] = new[] { "Bar/WineBottle (1)" },
        ["mug"] = new[] { "Bar/pul" },
        ["mill"] = new[] { "Bar/Pepermolen (2)" },
        ["glass"] = new[] { High + "bierglas (3)" },
        ["candle"] = new[] { Small + "Candle/candleholder" },
        ["plate"] = new[] { Dining + "PlacematWithCutlery (1)/plate_new" },
        ["fork"] = new[] { Dining + "PlacematWithCutlery (1)/fork" },
        ["knife"] = new[] { Dining + "PlacematWithCutlery (1)/knife" }
    };

    // 桌椅、箱子和画太大，转起来会碰到旁边的，也更像落脚点，不动。
    private static readonly HashSet<string> Still = new(StringComparer.Ordinal)
    {
        "banquet", "supper", "table", "chair", "seat", "stool", "crate", "painting", "portrait"
    };

    // 名字、位置（高度写最低点）、转角（俯仰、朝向、侧倾）、大小。椅子多半横着，顶棚下那 1.2 米才塞得下。
    // 高度按两种主题里老鼠能站到的最高处、满跳 1.15 米和身高 0.2 米算，节日的圣诞树周围一米不挂矮件。
    private static readonly (string Kind, Vector3 At, Vector3 Turn, float Scale)[] Pieces =
    {
        // 主团：壁炉到中柱之间，一桌酒席整个掀上去，椅子朝不同方向散开。
        ("banquet", new(6.85f, 2.94f, -.15f), new(184f, 34f, 3f), .84f),
        ("chair", new(5.05f, 3.32f, 1.15f), new(262f, 75f, 8f), .92f),
        ("chair", new(8.60f, 3.13f, .95f), new(72f, 205f, 14f), .92f),
        ("seat", new(5.10f, 3.02f, -2f), new(198f, -40f, -22f), .95f),
        ("stool", new(7.88f, 3.10f, -1.95f), new(104f, 25f, 12f), .92f),
        ("crate", new(4.72f, 3.20f, -.6f), new(20f, 40f, 62f), .82f),
        ("painting", new(4.72f, 3.20f, 2.18f), new(14f, 18f, -24f), .86f),
        ("menu", new(6.35f, 3.18f, 1.75f), new(62f, -20f, 20f), 1f),
        ("bottle", new(6.55f, 3f, -2.95f), new(118f, 65f, 0f), .9f),
        ("plate", new(7.45f, 3.30f, 1.85f), new(38f, 0f, 30f), .8f),
        ("glass", new(6.35f, 3.02f, -2.45f), new(140f, 15f, 20f), 1f),
        ("mug", new(5.75f, 3.42f, 2.55f), new(75f, 60f, 15f), 1f),
        ("fork", new(6.60f, 3.26f, -1.75f), new(50f, 30f, 10f), .9f),
        ("knife", new(5.55f, 3.12f, .05f), new(65f, -40f, 0f), .9f),

        // 从主团甩向长桌，越远越稀。
        ("supper", new(8.55f, 3f, -5.52f), new(176f, 112f, -3f), .8f),
        ("seat", new(7.45f, 3.06f, -3.38f), new(10f, 150f, 18f), .95f),
        ("plate", new(9.20f, 3.44f, -.45f), new(70f, 30f, 10f), .8f),
        ("bottle", new(12.08f, 3.10f, -3.75f), new(200f, 20f, 24f), .9f),
        ("glass", new(10.30f, 3.74f, -4.25f), new(95f, 0f, 30f), 1f),
        ("fork", new(11.45f, 3.40f, -4.88f), new(20f, 75f, 40f), .9f),
        ("plate", new(11.05f, 3.60f, -5.45f), new(25f, 10f, -35f), .8f),

        // 次团：绕着长桌上方的吊灯，一圈座位倒着又摆了一遍，只是没摆齐。
        ("chair", new(11.25f, 3.24f, -6.20f), new(98f, 62f, -16f), .92f),
        ("chair", new(14.05f, 3.09f, -6.20f), new(250f, -70f, 12f), .88f),
        ("chair", new(11.45f, 3f, -8.55f), new(106f, 110f, 12f), .92f),
        ("stool", new(13.95f, 2.96f, -8.35f), new(108f, 0f, 18f), .92f),
        ("crate", new(12.55f, 3.12f, -5.15f), new(35f, 20f, -50f), .8f),
        ("menu", new(12.32f, 3.02f, -6.35f), new(200f, 40f, 14f), 1f),
        ("bottle", new(12.55f, 3.04f, -8.35f), new(160f, 10f, 0f), .9f),
        ("candle", new(11.75f, 3.06f, -7.30f), new(196f, 0f, 12f), 1f),
        ("mug", new(13.55f, 3.22f, -7.25f), new(110f, 20f, 0f), 1f),
        ("plate", new(12.98f, 3.06f, -6.62f), new(160f, 0f, 20f), .8f),

        // 东边一小团，斜坡上方留空。
        ("table", new(13.85f, 3.10f, 1.05f), new(184f, 156f, 3f), .74f),
        ("chair", new(12.95f, 3.16f, -.75f), new(104f, 315f, 18f), .92f),
        ("glass", new(12.75f, 3.28f, 1.95f), new(120f, 0f, 20f), 1f),
        ("mill", new(14.55f, 3.36f, -.45f), new(60f, 40f, 0f), 1f),

        // 西北角几件，把视线带过去。
        ("stool", new(3.45f, 3.04f, 5.95f), new(122f, 30f, -14f), .92f),
        ("portrait", new(3.25f, 3.12f, 7.45f), new(-12f, 60f, 20f), .78f),
        ("menu", new(4.55f, 3.48f, 6.65f), new(140f, 10f, 0f), 1f),

        // 浮台一带只有小东西，贴着顶，不会被当成落脚点。
        ("plate", new(9.70f, 3.80f, 7.35f), new(150f, 0f, 30f), .7f),
        ("fork", new(8.90f, 3.74f, 5.75f), new(40f, 60f, 10f), .9f),
        ("glass", new(7.95f, 3.68f, 6.20f), new(130f, 20f, 15f), .9f),
        ("candle", new(6.95f, 3.62f, 6.55f), new(215f, 0f, 20f), .9f),
        ("knife", new(6.60f, 3.86f, 7.25f), new(25f, 15f, 40f), .9f),
        ("mug", new(5.00f, 3.64f, 7.45f), new(80f, 0f, 30f), .9f)
    };

    internal static int Count => Pieces.Length;

    internal static void Build(Func<string, Transform> find, Transform group)
    {
        var drift = new List<Transform>();
        foreach (var (kind, at, turn, scale) in Pieces)
        {
            var piece = new GameObject("RatLab · " + kind).transform;
            piece.SetParent(group, false);
            foreach (string path in Donors[kind])
            {
                var donor = find(path);
                if (!NativeGravityAnomaly.IsStaticCloneSafe(donor))
                    throw new InvalidOperationException($"Missing stock dining piece {path} for the gravity hall ceiling.");
                var copy = NativeGravityAnomaly.CloneVisualOnly(donor, piece);
                copy.SetPositionAndRotation(donor.position, donor.rotation);
                copy.localScale = donor.lossyScale;
            }
            // 先把各件搬到原点，再一起转、一起缩，最后按转完的外框对准位置和最低点。
            var raw = NativeGravityAnomaly.MeasureMeshBounds(piece);
            foreach (Transform part in piece)
                part.position -= raw.center;
            piece.localScale = Vector3.one * scale;
            piece.rotation = Quaternion.AngleAxis(turn.y, Vector3.up) * Quaternion.Euler(turn.x, 0f, turn.z);
            var turned = NativeGravityAnomaly.MeasureMeshBounds(piece);
            piece.position += at - new Vector3(turned.center.x, turned.min.y, turned.center.z);
            if (!Still.Contains(kind))
                drift.Add(piece);
        }
        group.gameObject.AddComponent<Drift>().Begin(drift.ToArray());
    }

    /// <summary>小件极慢地转、上下浮几厘米。全屋共用这一个脚本，每帧只走一遍数组。</summary>
    private sealed class Drift : MonoBehaviour
    {
        // 看着像没动，盯住才发现在飘：一圈一分半左右，上下三厘米。待试玩。
        private const float TurnPerSecond = 4f, Rise = .03f, RisePerSecond = .45f;
        private Transform[] _pieces;
        private Vector3[] _homes;
        private Quaternion[] _turns;

        internal void Begin(Transform[] pieces)
        {
            _pieces = pieces;
            _homes = Array.ConvertAll(pieces, piece => piece.position + Vector3.up * Rise);
            _turns = Array.ConvertAll(pieces, piece => piece.rotation);
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _pieces.Length; i++)
            {
                // 绕竖直轴转，最低点不变。相邻两件转向相反，起伏也错开。
                float turn = now * TurnPerSecond * (i % 2 == 0 ? 1f : -.7f);
                _pieces[i].SetPositionAndRotation(_homes[i] + Vector3.up * (Mathf.Sin(now * RisePerSecond + i * 2.4f) * Rise),
                    Quaternion.AngleAxis(turn, Vector3.up) * _turns[i]);
            }
        }
    }
}
