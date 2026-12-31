using System.Collections;
using System.Linq;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static readonly string[] PrimitiveMeshNames = { "Cube", "Sphere", "Capsule", "Cylinder", "Plane", "Quad" };
    private static readonly string[] StockDonorHints = { "table_", "stoel_", "kruk_", "kratje", "menu", "painting", "Cube.320", "Plane.021" };

    // 两处翻桌掩体和斜坡用真实角色输入。鼠从斜坡连跳浮桌和木箱，最后向西落地。
    private static IEnumerator CheckGravityAnomaly()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        if (!chef || !rat)
        {
            Check("anomaly live chef and rat present", false);
            Room.Trace($"GRAVITYANOMALY CHECKS COMPLETE failures={_failed}");
            yield break;
        }

        GravityAnomalyFixtures();

        // 1. 厨师实走多条追击路线：门口绕掩体 2、绕掩体 1 与 CageSpawn (2)、正面上下 18.7° 斜坡。
        if (GameManager.instance.GetControlledPlayerController() != chef)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);

        yield return ReorderWalk("anomaly-chef-bunker2-loop", chef, new[]
        {
            new Vector3(3.15f, 0f, -4.15f),
            new Vector3(8.25f, 0f, -4.15f),
            new Vector3(8.25f, 0f, -0.60f),
            new Vector3(9.05f, 0f, -0.60f),
            new Vector3(9.45f, 0f, 0.25f),
            new Vector3(9.45f, 0f, 2.75f),
            new Vector3(6.85f, 0f, 2.75f),
            new Vector3(6.85f, 0f, 1.05f)
        }, null, oneWay: true);

        yield return ReorderWalk("anomaly-chef-bunker1-cage", chef, new[]
        {
            new Vector3(6.75f, 0f, 3.30f),
            new Vector3(6.75f, 0f, 6.25f),
            new Vector3(3.85f, 0f, 6.25f),
            new Vector3(3.85f, 0f, 5.55f)
        }, null, oneWay: true);

        yield return ReorderWalk("anomaly-chef-ramp-up-down", chef, new[]
        {
            new Vector3(NativeGravityAnomaly.RampCenter.x, 0f, 0.25f),
            new Vector3(NativeGravityAnomaly.RampCenter.x, NativeGravityAnomaly.RampHeight, 4.22f),
            new Vector3(NativeGravityAnomaly.RampCenter.x, 0f, 0.25f)
        }, null, oneWay: true, ramp: true);

        // 斜坡西侧和大堂笼位之间是最窄的一条过道。笼子每局三处笼位抽一处，抽到大堂时这里最窄量到 1.55 米。
        // 厨师的胶囊宽 0.80 米（练习副本里量的），实走一趟。日志里记下这一局笼子在哪。
        var hallCage = GameManager.instance.RatCage;
        Room.Trace($"GravityAnomaly chef width={chef.CharacterController.radius * 2f * chef.CharacterController.transform.lossyScale.x:F2} " +
            $"cage={(hallCage ? hallCage.transform.position.ToString("F2") : "-")}");
        yield return ReorderWalk("anomaly-chef-ramp-cage-aisle", chef, new[]
        {
            new Vector3(9.69f, 0f, 2.80f),
            new Vector3(9.69f, 0f, 4.80f)
        }, null, oneWay: true);

        yield return AlarmCornerWalk("anomaly", chef);

        if (Room.HasArg("-ratlab-preview"))
            yield return GravityChefPreviews(chef);

        // 2. 老鼠完整连跳：地面 -> 1.00m 斜坡 -> 1.48m 浮空圆桌 -> 1.10m 浮空木箱 -> 落地无摔晕。
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);

        yield return GravityRatParkourLoop(rat);

        // 单独核对东侧通道到浮桌中心的视线。
        bool counterVisible = !Physics.Linecast(
            new Vector3(12.25f, 1.95f, 5.10f),
            new Vector3(NativeGravityAnomaly.Float1Center.x, NativeGravityAnomaly.Float1TopY + 0.14f, NativeGravityAnomaly.Float1Center.z),
            out var counterHit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            (counterHit.collider && counterHit.collider.GetComponentInParent<PlayerController>());
        Room.Trace($"GravityAnomaly chef->float1 sightline clear={counterVisible} hit={counterHit.collider?.name}");
        Check("anomaly chef has clear sightline to rat on floating table", counterVisible);

        if (Room.HasArg("-ratlab-preview"))
            yield return GravityRatRampPreview(rat);
        yield return ReorderBookView("anomaly");

        Room.Trace($"GRAVITYANOMALY CHECKS COMPLETE failures={_failed}");
    }

    private static void GravityAnomalyFixtures()
    {
        void Expect(string what, bool ok) => Check($"anomaly {what}", ok);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Root(string name) => roots.FirstOrDefault(o => o && o.name == name)?.transform;

        var root = Root(NativeGravityAnomaly.RootName);
        Expect("active layout and root", NativeGravityAnomaly.Active &&
            NativeReorder.Layout == NativeGravityAnomaly.Layout && root && root.gameObject.activeInHierarchy);
        if (!root)
            return;

        // 严禁无原版材质/非克隆来源的 PrimitiveType 占位几何（原版 table_rectangular (3) 内含同名 "Cube" 子网格），也不得带入 NetworkObject。
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        static bool HasStockMaterial(MeshFilter mf) =>
            mf.TryGetComponent<MeshRenderer>(out var mr) && mr.sharedMaterials.Length > 0 &&
            mr.sharedMaterials.All(m => m && m.name != "Default-Material" && m.name != "Standard" &&
                !m.name.StartsWith("Default-", System.StringComparison.Ordinal));
        bool FromStockDonor(Transform t)
        {
            for (; t && t != root; t = t.parent)
                if (StockDonorHints.Any(hint => t.name.IndexOf(hint, System.StringComparison.Ordinal) >= 0))
                    return true;
            return false;
        }
        var badPrimitives = filters.Where(mf => mf && mf.sharedMesh &&
            (!HasStockMaterial(mf) ||
             (PrimitiveMeshNames.Contains(mf.sharedMesh.name) && !FromStockDonor(mf.transform))))
            .Select(mf => $"{mf.name}({mf.sharedMesh.name})").ToArray();
        Expect($"stock cloned meshes only [{string.Join(",", badPrimitives)}]", filters.Length > 0 && badPrimitives.Length == 0);
        Expect("zero NetworkObject clones under anomaly root",
            root.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true).Length == 0);

        // 顶棚倒悬宴会：全无碰撞、无刚体、renderer.bounds.min.y >= 2.85m。
        var ceiling = root.Find(NativeGravityAnomaly.CeilingGroupName);
        var ceilingRenderers = ceiling ? ceiling.GetComponentsInChildren<MeshRenderer>(true) : System.Array.Empty<MeshRenderer>();
        float minPropY = ceilingRenderers.Length > 0 ? ceilingRenderers.Min(r => r.bounds.min.y) : 0f;
        Expect("ceiling banquet has no colliders or rigidbodies", ceiling &&
            ceiling.GetComponentsInChildren<Collider>(true).Length == 0 &&
            ceiling.GetComponentsInChildren<Rigidbody>(true).Length == 0 &&
            ceilingRenderers.Length >= 8);
        Room.Trace($"GravityAnomaly ceilingY={NativeGravityAnomaly.CeilingY:F3} minPropY={minPropY:F3} " +
            $"chefHeadroom={minPropY - 2.36f:F3}m props={ceilingRenderers.Length}");
        Expect($"ceiling props min.y >= 2.85m (got {minPropY:F3}m)", minPropY >= 2.85f);

        // 前厅密集网格净空探测：从 1.25m 向上探测至 2.85m（排除半空跳板自身投影范围）。
        var floatGroup = root.Find(NativeGravityAnomaly.FloatGroupName);
        int lowBlocked = 0;
        for (float x = 3f; x <= 14f; x += 1f)
            for (float z = -8f; z <= 7f; z += 1f)
            {
                var hits = Physics.RaycastAll(new Vector3(x, 1.25f, z), Vector3.up, 1.60f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(h => h.collider && !h.collider.isTrigger && h.collider.transform.IsChildOf(root) &&
                        (!floatGroup || !h.collider.transform.IsChildOf(floatGroup)) &&
                        h.point.y < 2.85f)
                    .ToArray();
                if (hits.Length > 0)
                {
                    lowBlocked++;
                    Room.Trace($"GravityAnomaly LOW HIT at ({x},{z}) hit={hits[0].collider.name} y={hits[0].point.y:F3}");
                }
            }
        Expect($"dense dining headroom grid clear 1.25..2.85m (hits={lowBlocked})", lowBlocked == 0);

        // 双色冷暖补光（全部禁用阴影）。
        var lightGroup = root.Find(NativeGravityAnomaly.LightGroupName);
        var lights = lightGroup ? lightGroup.GetComponentsInChildren<Light>(true) : System.Array.Empty<Light>();
        int coolCount = lights.Count(l => l.transform.position.y > 3.2f && l.color.b > l.color.r);
        int warmCount = lights.Count(l => l.transform.position.y < 1.9f && l.color.r > l.color.b);
        Expect($"dual-tone unshadowed lights cool={coolCount} warm={warmCount}",
            coolCount >= 2 && warmCount >= 2 && lights.All(l => l.shadows == LightShadows.None));

        MovedDiningFixtures("anomaly", root, Root);
        GravityObstacles(root, floatGroup, Root);
    }

    // 失重厅、打烊搬家和共用迁桌位。圆桌曾和四人桌一起封住东北角，厨师最近只到警报器 3.2 米外。
    // 厨师从大堂实走到纸箱垛旁。原版在这里最近能站到 1.23 米（同一套量法）。
    private static IEnumerator AlarmCornerWalk(string label, ChefController chef)
    {
        if (GameManager.instance.GetControlledPlayerController() != chef)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return ReorderWalk($"{label}-chef-alarm", chef, new[]
        {
            new Vector3(12.60f, 0f, 6.60f),
            new Vector3(14.20f, 0f, 7.00f),
            new Vector3(14.30f, 0f, 7.55f),
            new Vector3(14.12f, 0f, 7.62f)
        }, null, oneWay: true);
        // 原版警报器 NewAlarmGoal 挂在北墙 (13.593, 8.789)。练习房不开任务换位，它留在原处。
        float gap = LayoutDrills.Flat(chef.CharacterController.bounds.center - new Vector3(13.593f, 0f, 8.789f)).magnitude;
        Check($"{label} chef stands {gap:F2} m from the alarm, as close as the original corner allows", gap < 1.35f);
    }

    // 失重厅与打烊搬家使用相同的桌椅、餐具和刷物点，逐项检查它们与各自新障碍的关系。
    private static void MovedDiningFixtures(string label, Transform root, System.Func<string, Transform> Root)
    {
        void Expect(string what, bool ok) => Check($"{label} {what}", ok);
        // 已搬移的圆桌和四人桌附属刷新点必须仍然落在桌面上，且旧中央区域无残余桌面碰撞。
        void CheckMoved(string name, Vector2 target)
        {
            var t = Root(name);
            Expect($"{name} moved to ({target.x:F2}, {target.y:F2})", t &&
                Mathf.Abs(t.position.x - target.x) < 0.03f && Mathf.Abs(t.position.z - target.y) < 0.03f);
        }
        CheckMoved("ReadyTable_2p (2)", NativeGravityAnomaly.MovedTable2p2);
        CheckMoved("ReadyTable_2p (3)", NativeGravityAnomaly.MovedTable2p3);
        CheckMoved("ReadyTable_2p (4)", NativeGravityAnomaly.MovedTable2p4);
        CheckMoved("ReadyTable (6)", NativeGravityAnomaly.MovedTable6);

        var bar = Root("Bar");
        Expect("moved FoodSpawn/ItemSpawn/ReservedSignSpawn supported",
            ReorderSupported(label, Root("FoodSpawn (24)"), Root("ReadyTable (6)")) &&
            ReorderSupported(label, bar ? bar.Find("ItemSpawn (13)") : null, Root("ReadyTable_2p (2)")) &&
            ReorderSupported(label, bar ? bar.Find("ItemSpawn (14)") : null, Root("ReadyTable_2p (3)")) &&
            ReorderSupported(label, Root("ReservedSignSpawn (4)"), Root("ReadyTable_2p (4)")));

        // 东窗移入的 ReadyTable (6) 东侧两把椅必须停在 BigWindow (9) 内沿（X=15.8）以内。
        foreach (var chairName in new[] { "stoel_thick (2)", "stoel_thick (9)" })
        {
            var chair = Root(chairName);
            var meshes = chair ? chair.GetComponentsInChildren<MeshRenderer>(true) : System.Array.Empty<MeshRenderer>();
            float maxX = meshes.Length > 0 ? meshes.Max(r => r.bounds.max.x) : float.MaxValue;
            Room.Trace($"GravityAnomaly window chair {chairName} maxX={maxX:F3}");
            Expect($"{chairName} clears BigWindow (9) maxX={maxX:F3} <= 15.78", chair && meshes.Length > 0 && maxX <= 15.78f);
        }

        // GameObject (4)/table_high (1) 整组须已迁出东窗并与 ReadyTable (6)/其它餐桌零穿模，桌上蜡烛与 ItemSpawn (15) 仍受支撑。
        var highGroup = Root("GameObject (4)");
        var tableHigh = highGroup ? highGroup.Find("table_high (1)") : null;
        var highCandle = highGroup ? highGroup.Find("Candle (1)") : null;
        var itemSpawn15 = bar ? bar.Find("ItemSpawn (15)") : null;
        Expect($"table_high (1) relocated to ({NativeGravityAnomaly.MovedTableHigh1.x:F2}, {NativeGravityAnomaly.MovedTableHigh1.y:F2})",
            tableHigh && Mathf.Abs(tableHigh.position.x - NativeGravityAnomaly.MovedTableHigh1.x) < 0.03f &&
            Mathf.Abs(tableHigh.position.z - NativeGravityAnomaly.MovedTableHigh1.y) < 0.03f);

        static Bounds CombinedRendererBounds(Transform t, Transform separate = null)
        {
            var list = t ? t.GetComponentsInChildren<MeshRenderer>(true).Where(r => r && r.enabled &&
                r.gameObject.activeInHierarchy && (!separate || !r.transform.IsChildOf(separate))).ToArray()
                : System.Array.Empty<MeshRenderer>();
            if (list.Length == 0)
                return default;
            var b = list[0].bounds;
            for (int i = 1; i < list.Length; i++)
                b.Encapsulate(list[i].bounds);
            return b;
        }

        bool SupportedBy(Transform marker, Transform owner, float minY, float maxY, float depth = 0.55f) =>
            marker && owner && Physics.RaycastAll(marker.position + Vector3.up * 0.05f, Vector3.down, depth,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.rigidbody && !h.collider.isTrigger && !h.collider.transform.IsChildOf(marker))
                .OrderBy(h => h.distance)
                .Take(1)
                .Any(h => h.collider.transform.IsChildOf(owner) && h.point.y >= minY && h.point.y <= maxY);

        Expect("table_high (1) supports Candle (1) and ItemSpawn (15)",
            SupportedBy(highCandle, tableHigh, 1.50f, 1.58f) &&
            SupportedBy(itemSpawn15, tableHigh, 1.50f, 1.58f));

        var highBounds = CombinedRendererBounds(tableHigh);
        Room.Trace($"GravityAnomaly table_high (1) bounds={highBounds.min:F3}..{highBounds.max:F3} size={highBounds.size:F3}");
        var rt6 = Root("ReadyTable (6)");
        var rt6Top = rt6 ? rt6.Find("table_rectangular (3)") : null;
        var rt6Parts = new[] { rt6Top, Root("stoel_thick (2)"), Root("stoel_thick (9)"), Root("stoel_thick (10)"), Root("stoel_thick (11)") };
        foreach (var part in rt6Parts)
        {
            var pb = CombinedRendererBounds(part);
            bool hitHigh = highBounds.size.x > 0f && pb.size.x > 0f && pb.Intersects(highBounds);
            Expect($"{part?.name ?? "missing"} clears table_high (1)", part && !hitHigh);
        }

        // 原版随机把预订牌摆到别桌，却保留 BigTable/ReservedSign 的父子关系。
        // 牌和长桌之间的通道不是长桌的一部分。分开测牌的实际落点和完整的长桌桌椅。
        var banquet = Root("BigTable");
        var sign = Object.FindAnyObjectByType<ReservedSign>();
        var plate = sign ? sign.transform.Find("reserved_sign") : null;
        var fixedBanquet = CombinedRendererBounds(banquet, sign?.transform);
        var fullBanquet = CombinedRendererBounds(banquet);
        var slot = sign ? Object.FindObjectsByType<ItemSpawn>(FindObjectsSortMode.None)
            .Where(s => s.MySpawnType == ItemSpawnType.ReservedSign)
            .OrderBy(s => LayoutDrills.Flat(s.transform.position - sign.transform.position).sqrMagnitude)
            .FirstOrDefault() : null;
        Room.Trace($"{label} BigTable bounds={fixedBanquet.min:F3}..{fixedBanquet.max:F3} " +
            $"with sign={fullBanquet.min:F3}..{fullBanquet.max:F3} sign={sign?.transform.position:F3} " +
            $"slot={slot?.name} at={slot?.transform.position:F3}");
        Expect("long table intact and live reserved sign at a legal spawn",
            banquet && Near(banquet.position, ReorderTables(0).Long) && fixedBanquet.size.x > 0 &&
            sign && sign.TryGetComponent<StealInteractable>(out var pickup) && pickup.IsSpawned &&
            pickup.GameGoal == GameGoal.StealReservedSign && plate && plate.gameObject.activeInHierarchy &&
            plate.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled &&
            plate.TryGetComponent<BoxCollider>(out var hit) && hit.enabled && slot &&
            LayoutDrills.Flat(slot.transform.position - sign.transform.position).magnitude < .4f);

        // 所有被移动桌组之间及与保留餐桌之间不得发生包围盒相交。
        var movedSets = new[] { ("RT6", rt6Top), ("RT2p2", Root("ReadyTable_2p (2)")?.Find("table_round")),
            ("RT2p3", Root("ReadyTable_2p (3)")?.Find("table_round")), ("RT2p4", Root("ReadyTable_2p (4)")?.Find("table_round")),
            ("High1", tableHigh) };
        var fixedSets = new[] { ("RT4", Root("ReadyTable (4)")?.Find("table_rectangular (3)")),
            ("RT5", Root("ReadyTable (5)")?.Find("table_rectangular (3)")),
            ("RT2p", Root("ReadyTable_2p")?.Find("table_round")),
            ("RT2p5", Root("ReadyTable_2p (5)")?.Find("table_round")),
            ("BigTable", banquet) };
        var overlaps = new System.Collections.Generic.List<string>();
        for (int i = 0; i < movedSets.Length; i++)
        {
            var bi = CombinedRendererBounds(movedSets[i].Item2);
            if (bi.size.x <= 0f)
                continue;
            for (int j = i + 1; j < movedSets.Length; j++)
            {
                var bj = CombinedRendererBounds(movedSets[j].Item2);
                if (bj.size.x > 0f && bi.Intersects(bj))
                    overlaps.Add($"{movedSets[i].Item1}x{movedSets[j].Item1}");
            }
            foreach (var fx in fixedSets)
            {
                var bf = fx.Item2 == banquet ? fixedBanquet : CombinedRendererBounds(fx.Item2);
                if (bf.size.x > 0f && bi.Intersects(bf))
                    overlaps.Add($"{movedSets[i].Item1}x{fx.Item1}");
            }
        }
        Expect($"moved tables clear all dining tables [{string.Join(",", overlaps)}]", overlaps.Count == 0);

        // FoodSpawn (24) 与其余前厅食物点均不得埋入 table_high (1) 或任何新增碰撞体。
        var food24 = Root("FoodSpawn (24)");
        var food24Hits = food24 ? Physics.OverlapSphere(food24.position, 0.04f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Where(c => c && !c.isTrigger && !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>())
            .Select(c => c.name).ToArray() : new[] { "missing" };
        Expect($"FoodSpawn (24) unburied [{string.Join(",", food24Hits)}]", food24 && food24Hits.Length == 0);

        var buriedFood = Object.FindObjectsByType<FoodSpawn>(FindObjectsSortMode.None)
            .Where(f => f && f.gameObject.activeInHierarchy && f.transform.position.x is >= 2f and <= 16f && f.transform.position.z is >= -9.5f and <= 9f)
            .Where(f => Physics.OverlapSphere(f.transform.position, 0.03f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => c && !c.isTrigger && !c.attachedRigidbody &&
                    ((tableHigh && c.transform.IsChildOf(tableHigh)) || c.transform.IsChildOf(root))))
            .Select(f => f.name).ToArray();
        Expect($"dining FoodSpawns clear of table_high (1) and {label} colliders [{string.Join(",", buriedFood)}]", buriedFood.Length == 0);

        // 核对 ItemSpawn (13/14)、menu (9) 与调味瓶未穿入北柱 zuil (*)、墙体或北窗短管 TeleportTube_Short (2)。
        static bool HitsPillarWallOrPipe(Vector3 point, float radius, Transform ignoreSelf = null) =>
            Physics.OverlapSphere(point, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c =>
                {
                    if (!c || c.isTrigger || c.attachedRigidbody || c.GetComponentInParent<PlayerController>())
                        return false;
                    if (ignoreSelf && c.transform.IsChildOf(ignoreSelf))
                        return false;
                    string r = c.transform.root ? c.transform.root.name : string.Empty;
                    return r.StartsWith("zuil", System.StringComparison.Ordinal) ||
                        r.StartsWith("wall", System.StringComparison.Ordinal) ||
                        r.StartsWith("BigWindow", System.StringComparison.Ordinal) ||
                        r.StartsWith("TeleportTube_Short", System.StringComparison.Ordinal);
                });

        var item13 = bar ? bar.Find("ItemSpawn (13)") : null;
        var item14 = bar ? bar.Find("ItemSpawn (14)") : null;
        var menu9 = Root("menu (9)");
        var menuTable = Root("MenuTable");
        var salt4 = menuTable ? menuTable.Find("Zoutmolen (4)") : null;
        var pepper4 = menuTable ? menuTable.Find("Pepermolen (4)") : null;
        var menu7 = Root("menu (7)");
        var sign4 = Root("ReservedSignSpawn (4)");
        Expect("ItemSpawn (13/14) and ReservedSignSpawn (4) clear of pillars, walls and pipes",
            item13 && !HitsPillarWallOrPipe(item13.position, 0.08f) &&
            item14 && !HitsPillarWallOrPipe(item14.position, 0.08f) &&
            sign4 && !HitsPillarWallOrPipe(sign4.position, 0.08f));
        Expect("menu (7/9) clear of TeleportTube_Short (2), pillars and walls",
            menu7 && !HitsPillarWallOrPipe(menu7.position + Vector3.up * 0.15f, 0.12f, menu7) &&
            menu9 && !HitsPillarWallOrPipe(menu9.position + Vector3.up * 0.35f, 0.20f, menu9) &&
            Vector3.Distance(LayoutDrills.Flat(menu9.position), LayoutDrills.Flat(new Vector3(9.323f, 0f, 8.557f))) >= 1.20f);
        Expect("moved salt/pepper clear of pillars and walls",
            salt4 && !HitsPillarWallOrPipe(salt4.position, 0.06f, salt4) &&
            pepper4 && !HitsPillarWallOrPipe(pepper4.position, 0.06f, pepper4));

        var badDiningItems = Object.FindObjectsByType<ItemSpawn>(FindObjectsSortMode.None)
            .Where(s => s && s.gameObject.activeInHierarchy && s.transform.position.x is >= 2f and <= 16f && s.transform.position.z is >= -9.5f and <= 9f)
            .Where(s => HitsPillarWallOrPipe(s.transform.position, 0.05f))
            .Select(s => s.name).ToArray();
        Expect($"dining ItemSpawns clear of pillars/walls/pipes [{string.Join(",", badDiningItems)}]", badDiningItems.Length == 0);
    }

    private static void GravityObstacles(Transform root, Transform floatGroup, System.Func<string, Transform> Root)
    {
        void Expect(string what, bool ok) => Check($"anomaly {what}", ok);
        foreach (var vacated in new[] { new Vector3(4.45f, 1.4f, 4.137f), new Vector3(10.735f, 1.4f, 4.940f), new Vector3(10.035f, 1.4f, 1.040f) })
        {
            bool residue = Physics.RaycastAll(vacated, Vector3.down, 0.45f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>());
            Expect($"vacated tabletop clear at {vacated:F2}", !residue);
        }

        // 翻倒掩体、斜坡与半空跳板高度检查（均严格低于 FallDamageHeight 2.00m）。
        var b1 = NativeGravityAnomaly.Bunker1Bounds;
        var b2 = NativeGravityAnomaly.Bunker2Bounds;
        var ramp = NativeGravityAnomaly.RampBounds;
        var f1 = NativeGravityAnomaly.Float1Bounds;
        var f2 = NativeGravityAnomaly.Float2Bounds;
        Expect($"bunker1 flush y={b1.min.y:F3}..{b1.max.y:F3}", b1.min.y is >= 0.001f and <= 0.025f && b1.max.y is >= 0.55f and <= 1.20f);
        Expect($"bunker2 flush y={b2.min.y:F3}..{b2.max.y:F3}", b2.min.y is >= 0.001f and <= 0.025f && b2.max.y is >= 0.55f and <= 1.20f);
        Expect($"ramp height={ramp.max.y:F3}m < FallDamageHeight 2.0m", ramp.max.y is >= 0.96f and <= 1.04f);
        Expect($"floating round table deck y={f1.min.y:F3}..{f1.max.y:F3} (< 2.0m)",
            floatGroup && f1.max.y is >= 1.44f and <= 1.52f && f1.min.y is >= 1.34f and <= 1.42f);
        Expect($"floating crate step deck y={f2.min.y:F3}..{f2.max.y:F3} (< 2.0m)",
            floatGroup && f2.max.y is >= 1.06f and <= 1.14f && f2.min.y is >= 0.81f and <= 0.89f);

        // 掩体 1/2、斜坡与 CageSpawn (2) 四周的过道不窄于原版木门的 1.20 米净宽，厨师天天过这种门（斜坡北端衔接半空跳板链，跳过自身跳板组）。
        // 原先的线是 1.60 米，没有出处。笼子落在大堂笼位时斜坡西侧只有 1.55 米，斜坡东西两侧加起来 3.16 米，凑不出两个 1.60。
        var bunkerGroup = root.Find(NativeGravityAnomaly.BunkerGroupName);
        var rampGroup = root.Find(NativeGravityAnomaly.RampGroupName);
        float CheckAisle(string label, Bounds area, Transform ignoreRoot, Transform ignoreExtra = null)
        {
            const float probeHalf = 0.08f;
            float worst = float.MaxValue;
            var dirs = new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            foreach (var dir in dirs)
            {
                float sideDist = float.MaxValue;
                var across = Vector3.Cross(Vector3.up, dir);
                float span = Mathf.Abs(Vector3.Dot(area.extents, across));
                float startDist = Mathf.Abs(Vector3.Dot(area.extents, dir));
                foreach (float t in new[] { -0.7f, 0f, 0.7f })
                {
                    var origin = new Vector3(area.center.x, 1.05f, area.center.z) +
                        across * (span * t) + dir * (startDist + 0.05f);
                    var hits = Physics.BoxCastAll(origin, new Vector3(probeHalf, 0.65f, probeHalf), dir,
                            Quaternion.identity, 2.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider && !h.collider.isTrigger && !h.rigidbody &&
                            !h.collider.GetComponentInParent<PlayerController>() &&
                            (!ignoreRoot || !h.collider.transform.IsChildOf(ignoreRoot)) &&
                            (!ignoreExtra || !h.collider.transform.IsChildOf(ignoreExtra)))
                        .OrderBy(h => h.distance)
                        .ToArray();
                    float clear = hits.Length > 0 ? hits[0].distance + 0.05f : 2.25f;
                    if (clear < sideDist)
                    {
                        sideDist = clear;
                        if (clear < 1.65f && hits.Length > 0)
                            Room.Trace($"GravityAnomaly aisle {label} dir={dir:F0} tight={clear:F2}m hit={hits[0].collider.transform.root?.name}/{hits[0].collider.name}");
                    }
                }
                worst = Mathf.Min(worst, sideDist);
                Room.Trace($"GravityAnomaly aisle {label} dir={dir:F0} clear={sideDist:F2}m");
            }
            return worst;
        }
        float a1 = CheckAisle("bunker1", b1, bunkerGroup);
        float a2 = CheckAisle("bunker2", b2, bunkerGroup);
        float aRamp = CheckAisle("ramp", ramp, rampGroup, floatGroup);
        var cage = Root("CageSpawn (2)");
        var liveCage = GameManager.instance && GameManager.instance.RatCage ? GameManager.instance.RatCage.transform : null;
        var cageBounds = cage ? new Bounds(cage.position + Vector3.up * 0.5f, new Vector3(0.96f, 1.0f, 0.96f)) :
            new Bounds(new Vector3(8.03f, 0.5f, 4.15f), new Vector3(0.96f, 1.0f, 0.96f));
        float aCage = CheckAisle("cage2", cageBounds, liveCage && Vector3.Distance(liveCage.position, cageBounds.center) < 1.2f ? liveCage : cage);
        Expect($"aisles clear (b1={a1:F2}, b2={a2:F2}, ramp={aRamp:F2}, cage={aCage:F2})",
            a1 >= NativeRemix.DoorWidth && a2 >= NativeRemix.DoorWidth && aRamp >= NativeRemix.DoorWidth && aCage >= NativeRemix.DoorWidth);

        // floor_hole (3) 保持畅通未改动。
        var hole = Root("floor_hole (3)");
        Expect("floor_hole (3) intact", hole && hole.gameObject.activeInHierarchy &&
            Near(hole.position, new Vector3(-1f, 0f, 4f)));

        // Tab 平面图画出浮桌，但不写图名。
        var map = Root("Minimap");
        var ink = map ? map.Find("RatLab · Floor plan") : null;
        Expect("the floor plan does not name the map", ink && !ink.GetComponentsInChildren<TextMeshPro>()
            .Any(t => t.isActiveAndEnabled && t.text == AnnexNames.Words["rooms.gravity-layout"]));
    }

    private static IEnumerator GravityRatParkourLoop(RatController rat)
    {
        float rampX = NativeGravityAnomaly.RampCenter.x;
        var start = new Vector3(rampX, 0f, 0.25f);
        var landing = new Vector3(rampX, NativeGravityAnomaly.RampHeight, 4.22f);
        var pad1 = new Vector3(NativeGravityAnomaly.Float1Center.x, NativeGravityAnomaly.Float1TopY, NativeGravityAnomaly.Float1Center.z);
        var pad2 = new Vector3(NativeGravityAnomaly.Float2Center.x, NativeGravityAnomaly.Float2TopY, NativeGravityAnomaly.Float2Center.z);
        var dropOut = new Vector3(NativeGravityAnomaly.Float2Center.x - 1.05f, 0f, NativeGravityAnomaly.Float2Center.z);

        // 第一段：从地面走上 1.00m 斜坡平台。
        yield return ReorderWalk("anomaly-rat-ramp-climb", rat, new[] { start, landing }, null, oneWay: true, ramp: true);
        var body = rat.CharacterController;
        bool onLanding = body.isGrounded && body.bounds.min.y is >= 0.94f and <= 1.10f;
        Check($"anomaly rat stands on 1.00m landing (footY={body.bounds.min.y:F3})", onLanding);
        if (!onLanding)
            yield break;

        // 第二段：正常起跳登上 1.48m 浮空圆桌（+0.48m，无摔晕风险）。
        yield return GravityHop("rat-hop-float1", rat, pad1, takeoffRun: 0.14f);
        bool onPad1 = body.isGrounded && Mathf.Abs(body.bounds.min.y - NativeGravityAnomaly.Float1TopY) < 0.08f &&
            !rat.IsStunnedOrDead();
        if (!onPad1)
            yield break;

        // 第三段：横跳至 1.10m 浮空木箱踏板（-0.38m）。
        yield return GravityHop("rat-hop-float2", rat, pad2, takeoffRun: 0.16f);
        bool onPad2 = body.isGrounded && Mathf.Abs(body.bounds.min.y - NativeGravityAnomaly.Float2TopY) < 0.08f &&
            !rat.IsStunnedOrDead();
        if (!onPad2)
            yield break;

        // 第四段：从浮空木箱西沿走出落地，确认零摔晕且保持控制权。
        var tick = new WaitForFixedUpdate();
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.left);
        yield return null;
        try
        {
            for (int i = 0; i < 160; i++)
            {
                if (rat.IsStunnedOrDead())
                    break;
                var delta = LayoutDrills.Flat(dropOut - body.bounds.center);
                if (delta.magnitude < 0.16f && body.isGrounded && body.bounds.min.y < 0.14f)
                    break;
                var basis = GameCamera.instance.transform;
                var heading = delta.normalized;
                DrillInput.Move = new Vector2(
                    Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                    Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                yield return tick;
            }
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
        }

        float deadline = Time.unscaledTime + 2.5f;
        while ((!body.isGrounded || body.bounds.min.y > 0.14f) && Time.unscaledTime < deadline)
            yield return tick;
        yield return Delay(.50f);

        Room.Trace($"GravityAnomaly rat parkour exit end={body.bounds.center:F3} footY={body.bounds.min.y:F3} " +
            $"grounded={body.isGrounded} stunned={rat.IsStunnedOrDead()}");
        Check("anomaly rat exits west of the crate without fall stun",
            LayoutDrills.Flat(dropOut - body.bounds.center).magnitude < .35f &&
            body.isGrounded && body.bounds.min.y < 0.14f && !rat.IsStunnedOrDead() && rat.CanControlCharacter());
    }

    private static IEnumerator GravityHop(string id, RatController rat, Vector3 target, float takeoffRun)
    {
        var cc = rat.CharacterController;
        var tick = new WaitForFixedUpdate();
        var start = cc.bounds.center;
        var startFootY = cc.bounds.min.y;
        var face = LayoutDrills.Flat(target - start).normalized;
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(face + Vector3.up * 0.18f);
        GameCamera.instance.HardsetPosition();
        yield return null;

        bool requested = false, air = false, arrived = false;
        float peakY = startFootY;
        int steps = 0;
        try
        {
            for (; steps < 220; steps++)
            {
                var current = cc.bounds.center;
                float y = cc.bounds.min.y;
                peakY = Mathf.Max(peakY, y);
                if (!rat.CanControlCharacter() || rat.GetCurrentTeleport() || rat.IsHeldByChef ||
                    rat.IsStunnedOrDead() || y < -0.08f)
                    break;

                var delta = LayoutDrills.Flat(target - current);
                var vel = LayoutDrills.Flat(rat.Velocity);
                if (requested && !cc.isGrounded)
                {
                    LayoutInput.Jump = false;
                    air |= y > startFootY + 0.08f;
                }
                if (air && cc.isGrounded && Mathf.Abs(y - target.y) <= 0.08f && delta.magnitude < 0.42f)
                {
                    arrived = true;
                    break;
                }
                if (air && cc.isGrounded && y < target.y - 0.18f)
                    break;
                if (!requested && cc.isGrounded && Vector3.Dot(current - start, face) >= takeoffRun)
                {
                    requested = LayoutInput.Jump = true;
                    Room.Trace($"GravityAnomaly {id} takeoff={current:F3} footY={y:F3} speed={vel.magnitude:F3}");
                }

                var basis = GameCamera.instance.transform;
                var desired = delta - vel * 2.5f;
                var heading = desired.normalized;
                DrillInput.Move = desired.magnitude < 0.02f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                        Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                yield return tick;
            }
        }
        finally
        {
            LayoutInput.Jump = false;
            DrillInput.Move = Vector2.zero;
        }
        yield return Delay(.18f);
        bool ok = arrived && cc.isGrounded && Mathf.Abs(cc.bounds.min.y - target.y) <= 0.08f && !rat.IsStunnedOrDead();
        Room.Trace($"GravityAnomaly {id} from={start:F3} to={cc.bounds.center:F3} target={target:F3} " +
            $"footY={cc.bounds.min.y:F3} peakY={peakY:F3} steps={steps} air={air} grounded={cc.isGrounded} stunned={rat.IsStunnedOrDead()}");
        Check($"anomaly {id} lands cleanly without stun", ok);
    }

    private static IEnumerator GravityChefPreviews(ChefController chef)
    {
        IEnumerator Shoot(string name, Vector3 feet, Vector3 lookAt)
        {
            ReorderPosition(chef, feet, lookAt - feet);
            yield return Delay(.35f);
            Exercises.AimAtPrint(lookAt);
            yield return Delay(.28f);
            Room.Trace($"GravityAnomaly preview {name} eye={chef.GetCameraPosition():F3} target={lookAt:F3}");
            Snapshot(name, width: 1600, height: 900);
        }

        // 门口斜望全场：同时收入倒悬顶棚宴会、冷暖双色灯、翻倒掩体、斜坡与半空跳板链。
        yield return Shoot("anomaly-wide", new Vector3(3.45f, 0f, -4.15f), new Vector3(9.60f, 2.40f, 2.60f));
        // 避开浮空木箱正下方，从斜坡北平台西南空地回望两座翻倒掩体。
        yield return Shoot("anomaly-bunkers", new Vector3(9.45f, 0f, 4.85f), new Vector3(6.55f, 0.85f, 2.85f));
        // 厨师视高（y≈2.08m）从斜坡东南侧回望，完整展现斜坡 + 1.48m 浮空圆桌 + 1.10m 浮空木箱 + 倒悬顶棚。
        yield return Shoot("anomaly-floats-hero", new Vector3(12.85f, 0f, 3.00f), new Vector3(10.35f, 1.40f, 5.20f));
    }

    private static IEnumerator GravityRatRampPreview(RatController rat)
    {
        // 从斜坡东南侧 3/4 视角拍摄，同时完整呈现斜坡侧面、半空悬停的圆桌与木箱及倒悬宴会顶棚。
        var eyeFeet = new Vector3(12.65f, 0f, 2.75f);
        var aim = new Vector3(10.20f, 1.75f, 5.10f);
        ReorderPosition(rat, eyeFeet, aim - eyeFeet);
        yield return Delay(.30f);
        rat.FirstPersonCameraPosition.LookAt(aim);
        GameCamera.instance.HardsetPosition();
        yield return Delay(.28f);
        Room.Trace($"GravityAnomaly preview anomaly-rat-ramp eye={rat.GetCameraPosition():F3} aim={aim:F3}");
        Snapshot("anomaly-rat-ramp", width: 1600, height: 900);
    }

    private static void GravityRestored()
    {
        void Home(string path, float x, float z)
        {
            var item = GameObject.Find(path);
            Check($"anomaly restores {path}", item &&
                LayoutDrills.Flat(item.transform.position - new Vector3(x, 0, z)).magnitude < .02f);
        }
        Home("ReadyTable (6)", 7.805f, 7.4f);
        Home("ReadyTable_2p (2)", 4.45f, 4.137f);
        Home("ReadyTable_2p (3)", 10.735f, 4.94f);
        Home("ReadyTable_2p (4)", 10.035f, 1.04f);
        Home("GameObject (4)/table_high (1)", 14.317f, 5.033f);
        Home("Bar/ItemSpawn (15)", 14.059f, 5.47f);
        Home("FoodSpawn (24)", 8.241f, 7.76f);
        Home("ReservedSignSpawn (4)", 10.226f, 1.561f);
    }
}
