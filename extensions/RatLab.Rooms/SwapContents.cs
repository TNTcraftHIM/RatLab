using System;
using System.Collections.Generic;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>按原餐厅中的路径和原位选择整组物件，局部让路由 SwapLayout 统一计算。</summary>
internal static class SwapContents
{
    internal static void Select(NativeReorder.Plan plan)
    {
        // 两个主题容器横跨餐厅。只登记直接子树，保留容器、主题开关和原有父子关系。
        var index = new Dictionary<string, List<Transform>>(StringComparer.Ordinal);
        foreach (var root in plan.Roots)
        {
            string name = root.name;
            if (name is "ActiveForHolidays" or "InactiveForHolidays")
            {
                foreach (Transform child in root.transform)
                    Add(name + "/" + child.name, child);
            }
            else
                Add(name, root.transform);
        }

        void Add(string path, Transform item)
        {
            if (!index.TryGetValue(path, out var matches))
                index.Add(path, matches = new List<Transform>(1));
            matches.Add(item);
        }

        void Bind(string path, float x, float y, float z, bool movable = false)
        {
            var origin = new Vector3(x, y, z);
            if (!index.TryGetValue(path, out var matches))
                throw new InvalidOperationException($"Missing restaurant object {path} at {origin}.");

            // 食品点、杯垫与礼物在其他房间也有同名项。仅可拾取的十件原物会先收到位置同步。
            float tolerance = movable ? .4f : .04f;
            Transform found = null;
            foreach (var item in matches)
            {
                if ((item.position - origin).sqrMagnitude > tolerance * tolerance)
                    continue;
                if (found)
                    throw new InvalidOperationException($"Ambiguous restaurant object {path} at {origin}.");
                found = item;
            }
            if (!found && movable && matches.Count == 1 &&
                matches[0].TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned && !sync.CanCommitToTransform)
            {
                // 客机收到房主已搬好的唯一同名道具，沿用同步位置，避免把它再次转回原房。
                plan.RecordRespawn(sync.transform);
                return;
            }
            if (!found)
                throw new InvalidOperationException($"Restaurant object {path} moved from {origin}.");
            SwapLayout.Move(plan, found);
        }

        // Build 27255890。保留门扇、墙壳、地板洞、地下鼠道与结算模型，排除根在库房的厨房垃圾袋。
        // houtenkast 的轴心低于地面。圣诞帽礼物的轴心在办公室，帽子与礼盒都在储藏室架上。
        // 书架连同拉书机关迁移，前厅暗门及目标不动。法阵、冰箱和电箱各自保留完整子树。
        // 办公室 · 两季共用
        Bind("a4_tape (1)", -6.205f, 1.94f, 1.388f);
        Bind("ashtray", -10.7871f, 0.4429f, 0.6311f);
        Bind("beerbottle (13)", -10.44f, 0.064f, 1.224f);
        Bind("bierglas (7)", -12.701f, 0.583f, 0.536f);
        Bind("bierglas (8)", -11.311f, 0.606f, -0.016f);
        Bind("box_1 (1)", -9.208f, 0.452f, -6.134f);
        Bind("box_flat (1)", -8.0196f, 0.4606f, -5.69f);
        Bind("cardboardbox (16)", -9.037f, -0.03f, -6.029f);
        Bind("cardboardbox (17)", -8.078f, -0.022f, -5.508f);
        Bind("ceilingfan", -11.937f, 4.341f, -3.997f);
        Bind("ChefSpawn", -9.887f, 1.416f, -3.924f);
        Bind("Ciggy", -10.6681f, 0.5025f, 0.6783f, true);
        Bind("ComputerInteractable", -6.785f, 1.104f, 0.85f);
        Bind("computerTable", -6.964f, 1.086f, 0.668f);
        Bind("couch", -11.344f, 0.614f, -1.576f);
        Bind("Crumb", -6.721f, 1.1389f, 0.05f, true);
        Bind("Crumb (1)", -6.5704f, 1.1389f, 0.1667f, true);
        Bind("CrumbSpawnArea (6)", -9.68f, 0.038f, -2.25f);
        Bind("FilledBookcase", -6.367f, 1.46f, -2f);
        Bind("FilledBookcase (1)", -7.49f, 1.46f, -6.619f);
        Bind("FoodSpawn (30)", -11.81f, 0.149f, -1.466f);
        Bind("FoodSpawn (31)", -11.17f, 0.149f, 0.301f);
        Bind("houtenkast", -13.279f, -1.275f, -3.989f);
        Bind("ItemSpawn (10)", -11.87f, 0.749f, 0.415f);
        Bind("ItemSpawn (14)", -6.872f, 1.453f, 1.608f);
        Bind("ItemSpawn (2)", -7.428f, 1.453f, 0.06f);
        Bind("ItemSpawn (9)", -11.126f, 0.749f, 0.4312f);
        Bind("kast_laag", -10.947f, 0.42f, -6.577f);
        Bind("LightSwitch (1)", -6.1967f, 1.683f, -4.976f);
        Bind("mug_new", -7.135f, 1.192f, 1.335f);
        Bind("OfficeLamp", -9.548f, 3.219f, 0.31f);
        Bind("OfficePoint", -12.203f, 2.145f, -4.595f);
        Bind("Outlet", -12.6563f, 0.479f, -6.8065f);
        Bind("Outlet (1)", -6.2f, 0.2628f, 0.9837f);
        Bind("Outlet (17)", -12.396f, 0.479f, -6.8065f);
        Bind("Outlet (2)", -13.319f, 0.5008f, 2.8f);
        Bind("painting (1)", -6.202f, 2.21f, -0.148f);
        Bind("Pentagram", -11.855f, 0.454f, 0.33f);
        Bind("PickupableMouseTrap", -13.2225f, 1.072f, -4.5059f, true);
        Bind("PickupableMouseTrap (1)", -13.2225f, 1.072f, -4.1869f, true);
        Bind("PickupableMouseTrap (2)", -13.151f, 1.072f, -3.8589f, true);
        Bind("plankje (16)", -12.445f, 2.451f, 2.538f);
        Bind("plant0", -11.23f, -0f, 2.133f);
        Bind("plant0 (1)", -6.465f, 1.075f, -0.323f);
        Bind("plant2", -13.36f, -0.011f, -2.628f);
        Bind("plate_new (1)", -6.618f, 1.109f, 0.115f);
        Bind("PlayTapeInteractable", -12.651f, 0.611f, 1.906f);
        Bind("PlugWithCord", -12.6501f, 0.482f, -6.7584f);
        Bind("PlugWithCord (1)", -13.323f, 0.5101f, 2.7509f);
        Bind("PlugWithCord (7)", -12.3889f, 0.4817f, -6.7572f);
        Bind("Point Light (3)", -9.302f, 3.32f, -0.405f);
        Bind("Point Light (4)", -9.646f, 3.284f, -0.613f);
        Bind("PoisonBottle", -13.207f, 1.208f, -3.5075f, true);
        Bind("Prikbord", -13.761f, 1.931f, -4.059f);
        Bind("Probe (2)", -7.52f, 2.46f, -4.35f);
        Bind("radiator", -8.98f, 0.61f, 2.59f);
        Bind("ring_box", -10.6682f, 0.879f, -6.4362f);
        Bind("RingInteractable", -10.6641f, 0.9018f, -6.4288f, true);
        Bind("rug_circle", -11.835f, -0.042f, 0.392f);
        Bind("salontafel", -11.729f, 0.431f, 0.345f);
        Bind("small_lamp", -10.359f, 0.846f, -6.519f);
        Bind("small_plant", -10.051f, 0.895f, -6.485f);
        Bind("stalamp", -13.16f, 0.033f, -6.16f);
        Bind("Stekkerdoos", -6.387f, 0.0288f, 0.546f);
        Bind("stoel_thick (19)", -7.861f, 0.687f, 0.545f);
        Bind("table_small", -12.678f, 0.492f, 1.963f);
        Bind("tax_letter", -6.8858f, 1.0995f, 1.5786f);
        Bind("tax_letter (1)", -6.8573f, 1.1021f, 1.5157f);
        Bind("TeleportTube_Short (13)", -12.6312f, 0.028f, 2.578f);
        Bind("ThickPlugWithCord (5)", -6.397f, 0.1098f, 0.6584f);
        Bind("Tv (1)", -12.665f, 0.773f, 2.035f);
        Bind("viltje (5)", -12.685f, 0.4501f, 0.536f);
        Bind("viltje (6)", -11.307f, 0.462f, -0.016f);

        // 办公室 · 节日主题
        Bind("ActiveForHolidays/elf_hat", -13.2251f, 0.3223f, -4.2581f);
        Bind("ActiveForHolidays/GameObject (10)", -11.95f, 4.7f, -3.0164f);
        Bind("ActiveForHolidays/GameObject (11)", -11.475f, 4.7f, -1.7074f);
        Bind("ActiveForHolidays/gift1", -11.396f, 0.9852f, -6.4804f);
        Bind("ActiveForHolidays/gift1_open", -13.101f, 0.447f, -4.085f);
        Bind("ActiveForHolidays/gift2", -6.5123f, 1.674f, -2.4703f);
        Bind("ActiveForHolidays/gift2 (6)", -6.751f, 1.885f, 0.7856f);
        Bind("ActiveForHolidays/gift2 (7)", -12.621f, 1.602f, 1.5956f);
        Bind("ActiveForHolidays/gift_enterable", -10.9012f, 0.684f, -1.2166f);

        // 储藏室 · 两季共用
        Bind("beercrate (12)", 1.386f, 1.919f, -19.785f);
        Bind("beercrate (4)", -1.691f, -0.018f, -21.879f);
        Bind("beercrate (5)", -1.691f, 0.445f, -21.879f);
        Bind("beercrate (6)", -1.691f, 0.908f, -21.879f);
        Bind("blackbeans", -5.013f, 2.0403f, -22.297f);
        Bind("Bouwlamp", -0.34f, 0.025f, -20.94f);
        Bind("box_big (1)", 0.3757f, 0.915f, -13.96f);
        Bind("buis", 0.772f, 0.291f, -21.625f);
        Bind("CageSpawn (1)", -1.8117f, 0f, -16.635f);
        Bind("canned_beans", -5.0565f, 1.271f, -21.558f);
        Bind("canned_beans (1)", -5.0565f, 1.516f, -21.667f);
        Bind("canned_beans (2)", -5.0565f, 1.261f, -21.78f);
        Bind("cardboardbox (25)", 0.196f, -0.03f, -14.045f);
        Bind("cardboardbox (26)", 0.196f, 0.449f, -14.045f);
        Bind("chair_v2 (31)", 0.7769f, 0.627f, -16.7136f);
        Bind("chair_v2 (32)", 0.919f, 0.883f, -16.68f);
        Bind("chair_v2 (33)", 1.104f, 0.627f, -14.112f);
        Bind("ChefBlocker", 0.867f, 0.557f, -21.75f);
        Bind("coffee", 1.024f, 1.273f, -19.921f);
        Bind("coffee (4)", 1.217f, 1.273f, -19.565f);
        Bind("coffee (5)", 1.461f, 1.273f, -19.928f);
        Bind("coffee (6)", 1.024f, 1.273f, -19.225f);
        Bind("coffee_filters (1)", -5.428f, 1.203f, -19.751f);
        Bind("coffee_filters (2)", -4.976f, 1.272f, -19.737f);
        Bind("coffee_filters (3)", -5.143f, 1.272f, -19.876f);
        Bind("CrumbSpawnArea (3)", -1.69f, 0.038f, -18.06f);
        Bind("ElectricalBox", -4.949f, 1.747f, -14.099f);
        Bind("flour_sack", -1.7575f, 0.508f, -20.047f);
        Bind("flour_sack (1)", -1.7581f, 0.711f, -20.0245f);
        Bind("FoodSpawn (10)", -2.069f, 2.159f, -19.897f);
        Bind("FoodSpawn (11)", -2.039f, 1.497f, -20f);
        Bind("FoodSpawn (3)", 1.264f, 2.149f, -19.331f);
        Bind("FoodSpawn (5)", 1.08f, 0.716f, -18.303f);
        Bind("FoodSpawn (9)", -1.514f, 2.248f, -19.888f);
        Bind("Fridge (2)", -3.004f, 0.265f, -13.568f);
        Bind("frikandellen", -5.474f, 1.258f, -20.665f);
        Bind("frikandellen (1)", -5.035f, 1.258f, -20.665f);
        Bind("frikandellen (2)", -5.035f, 1.969f, -20.665f);
        Bind("Fust (2)", -5.266f, 0.74f, -20.142f);
        Bind("Fust (3)", -5.266f, 0.74f, -21.942f);
        Bind("Fust (4)", 1.012f, 0.441f, -14.994f);
        Bind("ItemSpawn", 1.336f, 2f, -15.284f);
        Bind("ItemSpawn (1)", -4.942f, 2.188f, -20.287f);
        Bind("ItemSpawn (11)", -4.86f, 1.413f, -20.183f);
        Bind("ItemSpawn (12)", -2.142f, 1.396f, -20.499f);
        Bind("ItemSpawn (13)", 1.229f, 1.45f, -20.53f);
        Bind("ItemSpawn (15)", -5.34f, 1.074f, -15.34f);
        Bind("ItemSpawn (8)", -1.878f, 2.188f, -20.362f);
        Bind("kratje (11)", -5.36f, 0.365f, -17.627f);
        Bind("kratje (12)", -5.36f, 0.85f, -17.747f);
        Bind("kratje (14)", -1.711f, 2.745f, -20.241f);
        Bind("kratje (16)", 1.284f, 1.207f, -17.931f);
        Bind("kratje (17)", 1.227f, 0.43f, -19.725f);
        Bind("kratje (4)", -5.3622f, 0.377f, -14.1716f);
        Bind("kratje (5)", -5.3549f, 0.862f, -14.1677f);
        Bind("kratje (7)", -5.3549f, 1.32f, -14.1677f);
        Bind("kratje (8)", -5.3629f, 0.377f, -18.7156f);
        Bind("kratje (9)", -5.3596f, 0.862f, -18.708f);
        Bind("Lamp (13)", -1.859f, 3.695f, -20.888f);
        Bind("Lamp (6)", -1.859f, 3.776f, -16.974f);
        Bind("LightSwitch (2)", -2.109f, 1.6342f, -13.2f);
        Bind("mayo (2)", 1.207f, 0.559f, -17.675f);
        Bind("mayo (3)", 1.207f, 0.881f, -17.675f);
        Bind("mayo (5)", -2.061f, 0.139f, -13.682f);
        Bind("Microwave (1)", -5.27f, 1.133f, -18.315f);
        Bind("nest_pipe", -4.25f, 0.14f, -22.5234f);
        Bind("nest_pipe (2)", 1.746f, 3.49f, -17.562f);
        Bind("nest_pipe (3)", -2.353f, 3.49f, -18.66f);
        Bind("nest_pipe (4)", 1.8265f, 4.678f, -19.2513f);
        Bind("nest_pipe (5)", -2.3555f, 4.678f, -19.971f);
        Bind("Outlet (11)", -4.45f, 0.311f, -13.197f);
        Bind("Outlet (13)", -5.796f, 1.449f, -17.514f);
        Bind("peeled_tomatoes (3)", -1.775f, 2.074f, -19.676f);
        Bind("peeled_tomatoes (4)", -1.775f, 2.074f, -20.066f);
        Bind("peeled_tomatoes (5)", -1.775f, 2.074f, -20.747f);
        Bind("peeled_tomatoes (6)", -1.71f, 2.074f, -20.401f);
        Bind("peeled_tomatoes (7)", -1.598f, 1.299f, -20.535f);
        Bind("peeled_tomatoes (8)", -1.894f, 1.297f, -20.771f);
        Bind("penne", 1.055f, 0.512f, -18.383f);
        Bind("penne (1)", 1.1887f, 0.51f, -18.3826f);
        Bind("penne (2)", 1.3495f, 0.5f, -18.3835f);
        Bind("PickupableMouseTrap (3)", -5.09f, 1.1481f, -20.285f, true);
        Bind("plankje (4)", 1.49f, 1.866f, -13.85f);
        Bind("plankje (5)", 1.49f, 1.866f, -15.76f);
        Bind("plant3", 1.409f, 1.929f, -16.022f);
        Bind("PlugWithCord (3)", -5.74f, 1.441f, -17.517f);
        Bind("Point Light (2)", -2.122f, 3.918f, -16.761f);
        Bind("radiator (1)", -3.591f, 0.596f, -13.378f);
        Bind("rice (1)", -5.007f, 2.033f, -19.805f);
        Bind("rice (2)", -5.358f, 2.033f, -19.805f);
        Bind("rice (3)", -5.028f, 1.965f, -21.54f);
        Bind("rice (4)", -5.159f, 2.813f, -21.59f);
        Bind("rice (6)", -5.1724f, 2.8124f, -22.087f);
        Bind("SharpKnife (1)", -5.391f, 0.015f, -19.802f, true);
        Bind("SmallBottle1 (3)", 1.077f, 1.925f, -17.53f);
        Bind("SmallBottle1 (4)", 1.552f, 1.925f, -17.499f);
        Bind("stellingkast (2)", -1.77f, 0.353f, -20.224f);
        Bind("stellingkast (6)", -5.28f, 0.353f, -20.139f);
        Bind("stellingkast (7)", -5.28f, 0.353f, -21.951f);
        Bind("stellingkast (8)", 1.31f, 0.353f, -17.98f);
        Bind("stellingkast (9)", 1.31f, 0.353f, -19.774f);
        Bind("sunflower_oil", 1.154f, 2.027f, -17.853f);
        Bind("sunflower_oil (1)", 1.4068f, 2.027f, -18.215f);
        Bind("sunflower_oil (2)", 1.07f, 2.027f, -18.215f);
        Bind("sunflower_oil (3)", 1.152f, 2.027f, -18.586f);
        Bind("TeleportTube_Short (6)", 1.51f, 1.953f, -13.401f);
        Bind("TeleportTube_Short (8)", -5.576f, 0.026f, -22.348f);
        Bind("ThickPlugWithCord (2)", -4.453f, 0.312f, -13.252f);
        Bind("trap", -4.4982f, -0f, -18.384f);

        // 储藏室 · 节日主题
        Bind("ActiveForHolidays/GameObject (17)", -2.642f, 4.72f, -15.5464f);
        Bind("ActiveForHolidays/GameObject (18)", -0.326f, 5.01f, -13.9344f);
        Bind("ActiveForHolidays/gift1", -2.957f, 0.692f, -22.0824f);
        Bind("ActiveForHolidays/gift1_open (1)", 1.256f, 2.852f, -18.2794f);
        Bind("ActiveForHolidays/gift2", -1.771f, 1.369f, -19.8404f);
        Bind("ActiveForHolidays/gift3", 0.962f, 0.297f, -21.7824f);
        Bind("ActiveForHolidays/gift_enterable", -5.316f, -0.004f, -15.448f);
        Bind("ActiveForHolidays/gift_enterable", -2.933f, -0.008f, -22.1934f);
        Bind("ActiveForHolidays/SantaHatGift", -12.326f, 0.112f, -4.6564f);

        // 储藏室 · 普通主题
        Bind("InactiveForHolidays/beercrate", -3.377f, -0.018f, -22.197f);
        Bind("InactiveForHolidays/beercrate (1)", -3.377f, 0.445f, -22.197f);
        Bind("InactiveForHolidays/beercrate (2)", -3.377f, 0.908f, -22.197f);
        Bind("InactiveForHolidays/beercrate (3)", -3.377f, 1.373f, -22.197f);
        Bind("InactiveForHolidays/kratje (10)", -5.3549f, 0.842f, -15.382f);
        Bind("InactiveForHolidays/kratje (15)", -5.363f, 2.758f, -19.905f);
        Bind("InactiveForHolidays/kratje (6)", -5.3487f, 0.377f, -15.338f);
    }
}
