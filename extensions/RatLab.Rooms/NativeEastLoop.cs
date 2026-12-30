using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>洗杯后廊把储藏室东门接到洗手间前室。厨师从厨房东门内出发，另可经办公室北廊回前厅。</summary>
internal static class NativeEastLoop
{
    internal const int Layout = ShortcutRoute.EastLayout;
    internal const string RootName = "RatLab · East loop";
    internal const float Width = 1.32f;
    internal static readonly Vector3 Storage = new(2, 0, -18);
    internal static readonly Vector3 Wash = new(6, 0, -13.45f);
    private static readonly Vector3 OriginalSpawn = new(-9.887f, 1.416f, -3.924f);
    internal static readonly Vector3 Spawn = new(.25f, 1.416f, -3.75f);
    internal static readonly Bounds Area = new(new Vector3(4, 2.4f, -15.725f), new Vector3(4, 5.2f, 6.55f));
    internal static string Name => AnnexNames.Words["rooms.east-loop"];

    internal static Transform Original(NativeReorder.Plan plan, string name, Vector3 home)
    {
        var match = plan.Roots.SingleOrDefault(go => go && go.name == name &&
            (go.transform.position - home).sqrMagnitude < .0001f);
        return match ? match.transform : throw new InvalidOperationException($"Missing east passage fixture {name} at {home}.");
    }

    internal static void Select(NativeReorder.Plan plan)
    {
        var start = Original(plan, "ChefSpawn", OriginalSpawn);
        if (!start.GetComponent<ChefSpawn>())
            throw new InvalidOperationException("Missing restaurant chef spawn.");
        plan.Move(start, Spawn, Quaternion.identity);

        // 货架中线在 (4, -16)。普通物品、食物出生点和节日礼物各有自己的根节点。
        var shift = new Vector3(2.69f, 0, 1.98f);
        void Stock(string name, Vector3 home)
        {
            var item = Original(plan, name, home);
            plan.Move(item, item.position + shift, Quaternion.identity);
        }
        Stock("stellingkast (8)", new(1.31f, .353f, -17.98f));
        Stock("kratje (16)", new(1.284f, 1.207f, -17.931f));
        Stock("mayo (2)", new(1.207f, .559f, -17.675f));
        Stock("mayo (3)", new(1.207f, .881f, -17.675f));
        Stock("penne", new(1.055f, .512f, -18.383f));
        Stock("penne (1)", new(1.189f, .510f, -18.383f));
        Stock("penne (2)", new(1.349f, .500f, -18.384f));
        Stock("sunflower_oil", new(1.154f, 2.027f, -17.853f));
        Stock("sunflower_oil (1)", new(1.407f, 2.027f, -18.215f));
        Stock("sunflower_oil (2)", new(1.07f, 2.027f, -18.215f));
        Stock("sunflower_oil (3)", new(1.152f, 2.027f, -18.586f));
        Stock("SmallBottle1 (3)", new(1.077f, 1.925f, -17.53f));
        Stock("SmallBottle1 (4)", new(1.552f, 1.925f, -17.499f));
        Stock("FakeRat (3)", new(1.12f, 1.93f, -18.652f));
        Stock("FoodSpawn (5)", new(1.08f, .716f, -18.303f));
        var gift = plan.All.SingleOrDefault(t => t && t.name == "gift1_open (1)" && t.parent &&
            t.parent.name == "ActiveForHolidays" &&
            (t.position - new Vector3(1.256f, 2.852f, -18.2794f)).sqrMagnitude < .0001f);
        if (!gift)
            throw new InvalidOperationException("Missing seasonal shelf parcel.");
        plan.Move(gift, gift.position + shift, Quaternion.identity);

        // 隔间门向外小开时会把人夹在水槽边。真槽沿墙北移，吧台原凳移到槽边当跳台。
        var sink = Original(plan, "bathroom_sink_2", new(6.557f, 1.268f, -12.548f));
        if (!sink.TryGetComponent<SinkOverflow>(out var basin) || basin.Location != Location.RestRoom ||
            !basin.WaterPlane || !basin.WaterPlaneTarget || !basin.WaterPlane.IsChildOf(sink) ||
            !basin.WaterPlaneTarget.IsChildOf(sink) || !sink.GetComponentInChildren<OpenFaucetInteractable>(true))
            throw new InvalidOperationException("Unexpected washroom sink or tap.");
        plan.Move(sink, sink.position + Vector3.forward * .65f, Quaternion.identity);
        var stool = Original(plan, "kruk_round (2)", new(7.395f, 1.058f, -10.416f));
        plan.Move(stool, new Vector3(7.35f, 1.058f, -12.22f), Quaternion.identity);

        var paper = Original(plan, "paper dispenser", new(6.299f, 2.025f, -13.187f));
        plan.Move(paper, paper.position + new Vector3(-3.968f, 0, -.26f), Quaternion.identity);
        var bin = Original(plan, "wc_bin", new(6.512f, .003f, -13.324f));
        var lid = bin.Find("Cube.421");
        if (!lid || !lid.GetComponent<MeshCollider>())
            throw new InvalidOperationException("Missing waste bin lid.");
        // 原桶盖略向内斜。绕下沿向墙再开 22°，让鼠在桶底向上跳时不蹭盖边。
        var moveBin = new Vector3(-4, 0, -.19f);
        var pivot = new Vector3(2.352f, 1.033f, -13.515f);
        var turn = Quaternion.Euler(0, 0, 22);
        plan.Move(bin, bin.position + moveBin, Quaternion.identity);
        plan.Move(lid, pivot + turn * (lid.position + moveBin - pivot), turn);
    }

#if !RATLAB_PRACTICE
    // 原版由厨师拥有端在 OnNetworkSpawn 读取出生点。仅补早于本次地图确认、仍在旧点等待放行的客机。
    internal static void AlignOwnerSpawn(NativeReorder.Plan plan)
    {
        var game = GameManager.instance;
        if (!game || game.IsHost || BranchRound.ReorderLayout != Layout || RoomsPlugin.Released ||
            !GameCanvas.instance || !GameCanvas.instance.ShowLoadingScreen || !GameCamera.instance ||
            game.GetControlledPlayerController() is not ChefController chef ||
            !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || !chef.CharacterController ||
            chef.HeldRat || chef.HeldObject || !plan.All.Contains(chef.transform))
            return;
        var delta = chef.CharacterController.transform.position - OriginalSpawn;
        // 遮罩内仍有重力，只容许竖直落地和几厘米的水平误差。
        if (!(Mathf.Abs(delta.y) <= .45f && delta.x * delta.x + delta.z * delta.z <= .0025f))
            return;
        var marker = Original(plan, "ChefSpawn", Spawn);
        chef.TeleportTo(marker.position, marker.rotation);
        Debug.Log("[RatLab.Rooms] East passage confirmed after the local chef spawned.");
    }
#endif

    // 水面零点由原版按世界坐标缓存。移入和还原都只改 Z，保持本局真实水位和开关状态。
    internal static void AlignWater(SinkOverflow basin)
    {
        ref var start = ref AccessTools.FieldRefAccess<SinkOverflow, Vector3>(basin, "waterPlaneStart");
        if (start == Vector3.zero)
            return; // 原版尚未生成，OnNetworkSpawn 将在移动后读取水面。
        start.z = basin.WaterPlaneTarget.position.z;
        basin.WaterPlane.position = Vector3.Lerp(start, basin.WaterPlaneTarget.position, basin.FillAmountVar.Value);
    }
}
