using System;
using System.Linq;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>保留厨房原门和地下鼠道。只为与门、格栅或地板洞冲突的家具组另定落点。</summary>
internal static class SwapLayout
{
    internal static void Move(NativeReorder.Plan plan, Transform item)
    {
        var p = item.position;
        if (item.name is "LightSwitch (1)" or "LightSwitch (2)")
        {
            // 灯的控制关系不变，把原开关贴到另一间房原有的门边。
            string other = item.name == "LightSwitch (1)" ? "LightSwitch (2)" : "LightSwitch (1)";
            var target = plan.Roots.SingleOrDefault(root => root.name == other);
            if (!target)
                throw new InvalidOperationException($"Missing restaurant light switch: {other}.");
            plan.Move(item, target.transform.position, target.transform.rotation * Quaternion.Inverse(item.rotation));
            return;
        }

        // 书柜转到新办公室西墙，露出戒指柜的位置，另一座带书本机关的书柜随整房移动。
        if (item.name == "FilledBookcase (1)")
        {
            plan.Move(item, new Vector3(p.z + 1, p.y, -p.x - 21.95f), Quaternion.Euler(0, 90, 0));
            return;
        }

        var shift = item.name switch
        {
            // 新办公室顶灯上方没有木梁，让原灯杆顶住天花板。
            "OfficeLamp" => new Vector3(0, .16f, 0),
            // 厨房南门。灯、线、插座和节日饰品与原来的支撑面共用一个偏移。
            "kast_laag" or "small_plant" or "small_lamp" or "ring_box" or "RingInteractable" or
                "PlugWithCord (7)" or "Outlet (17)" => new Vector3(-2.80f, 0, 0),
            "gift1" when p.x < -10 => new Vector3(-2.80f, 0, 0),
            "box_1 (1)" or "box_flat (1)" or "cardboardbox (16)" or "cardboardbox (17)" =>
                new Vector3(-.43f, 0, -.49f),
            // 东侧通风口。把夹具柜移到同一面墙靠北的一段。
            "houtenkast" or "Prikbord" or "PickupableMouseTrap" or "PickupableMouseTrap (1)" or
                "PickupableMouseTrap (2)" or "PoisonBottle" or "elf_hat" or "gift1_open" =>
                new Vector3(0, 0, 1.81f),
            "stalamp" or "Outlet" or "PlugWithCord" => new Vector3(-.71f, 0, 0),
            // 地毯留在茶几下，东沿退到旧仓库地板洞外。
            "rug_circle" => new Vector3(-.48f, 0, 0),
            // 东南地板洞的上方错开三层，顶箱与接线盒保持原来的水平距离。
            "kratje (4)" => new Vector3(-.66f, 0, 0),
            "kratje (5)" => new Vector3(-.33f, -.011f, 0),
            "kratje (7)" => new Vector3(0, .005f, 0),
            // 厨房西门。两季的箱堆、箱上的随机物品出生点一起搬。
            "kratje (6)" or "kratje (10)" or "ItemSpawn (15)" => new Vector3(-3.96f, 0, -1.35f),
            "gift_enterable" when p.z is > -16 and < -15 => new Vector3(-3.96f, 0, -1.35f),
            // 新仓库南墙格栅的开启侧。
            "cardboardbox (25)" or "cardboardbox (26)" or "box_big (1)" or "chair_v2 (33)" =>
                new Vector3(-.21f, 0, 0),
            // 东北鼠洞。架脚向西让开，管口留在货架下，仍朝向走道。
            "stellingkast (7)" or "Fust (3)" or "blackbeans" or "rice (3)" or "rice (4)" or "rice (6)" or
                "canned_beans" or "canned_beans (1)" or "canned_beans (2)" => new Vector3(-.27f, 0, -.035f),
            "TeleportTube_Short (8)" => new Vector3(0, 0, -.67f),
            _ => Vector3.zero
        };
        if (shift == Vector3.zero)
            plan.Move(item);
        else
            plan.Move(item, NativeReorder.Point(p) + shift, NativeReorder.HalfTurn);
    }
}
