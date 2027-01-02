using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 两种点法都交付一团真纸。桌烛不熄灭，打火机留在嘴里。
internal static class NapkinTask
{
    private const GameGoal Goal = ServiceTask.Napkins;
    private static readonly List<Interactable> Sources = new();
    private static readonly Dictionary<ulong, PickUpInteractable> Paper = new();
    private static ClogToiletInteractable _stockToilet;
    private static float _nextSupply, _nextScan;
    private static bool _burning;

    internal static int Required => TaskAmounts.Napkins(GameDifficultySettings.Current.ToiletClogAmount);
    internal static int Status { get; private set; }
    internal static bool Done => Status >= Required;
    internal static PlayerController Last { get; private set; }

    private static bool Item(PickUpInteractable item, string id) => item && item.IsSpawned &&
        item.HoldableByRat && item.ItemId == id && item.NetworkManager == NetworkManager.Singleton;

    // 原版餐厅的方桌、高桌也有可吹灭的桌烛，不限于回头点灯用的两支长桌烛。
    private static bool HasFlame(CandleInteractable candle) => candle && candle.IsSpawned && candle.isActiveAndEnabled &&
        candle.IsOnVar.Value;

    private static bool Lit(CandleInteractable candle) => HasFlame(candle) && TableCandles.HasCollider(candle);

    // 描边要找纸时，顺便更新本次找到的打火机。随后同帧的侦察沿用这份名单。
    private static PickUpInteractable[] Scan(bool force = false, System.Func<PickUpInteractable[]> pickups = null)
    {
        if (force)
            _nextScan = 0;
        if (!ServiceGoals.ScanDue(ref _nextScan))
            return null;

        if (Sources.Count == 0)
            Sources.AddRange(Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None));
        else
            Sources.RemoveAll(static source => source is PickUpInteractable);
        var items = pickups == null ? TaskStep.FindPickups() : pickups();
        foreach (var item in items)
            if (item.ItemId == "lighter")
                Sources.Add(item);
        return items;
    }

    internal static bool TryPrepare(GameManager game)
    {
        if (!Round.Active || game != GameManager.instance || game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.ChosenGoalsContains(ServiceTask.Relight))
            return false;
        Sources.Clear();
        Scan(force: true);
        if (!Sources.Exists(source => source is CandleInteractable c ? Lit(c) : Item((PickUpInteractable)source, "lighter")))
            return false;
        // 候选阶段不启动补纸。双厕若中选，先由它按两边的交付数补齐开局用纸。
        if (game.ChosenGoalsContains(GameGoal.ClogToiletMale) || game.ChosenGoalsContains(GameGoal.ClogToiletFemale))
            foreach (var bowl in Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None))
                if (bowl.IsSpawned && game.ChosenGoalsContains(bowl.GameGoal))
                    _stockToilet = bowl;
        CountPaper();
        return ToiletSupply.CanSupply(Needed(game) - Paper.Count);
    }

    // 原版只会抽到一侧马桶，连同烧纸最多需要 PaperSupply.Target 团。双厕已有自己的缺额检查。
    private static int Needed(GameManager game)
    {
        int needed = Required - Status;
        if (_stockToilet && _stockToilet.IsSpawned && game.ChosenGoalsContains(_stockToilet.GameGoal) &&
            !game.GoalCompleted(_stockToilet.GameGoal))
            needed += System.Math.Max(0, GameDifficultySettings.Current.ToiletClogAmount - _stockToilet.ClogAmountVar.Value);
        return needed;
    }

    private static void CountPaper()
    {
        Paper.Clear();
        foreach (var tag in Object.FindObjectsByType<Cloggable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (tag.TryGetComponent<PickUpInteractable>(out var item) && Item(item, "paper"))
                Paper.TryAdd(item.NetworkObjectId, item);
    }

    private static bool Restock(int needed)
    {
        CountPaper();
        return Paper.Count >= needed || ToiletSupply.Recover(needed, Paper.Count, Paper);
    }

    internal static void Tick()
    {
        if (Done || !Round.Active || GoalLock.Until > 0 || !ServiceTask.Revealed(Goal) ||
            !ServiceGoals.ScanDue(ref _nextSupply) || !ToiletSupply.Ensure(0))
            return;
        int needed = Needed(GameManager.instance);
        int live = 0;
        foreach (var item in Paper.Values)
        {
            if (!item || !item.IsSpawned)
                continue;
            ToiletSupply.ReturnLost(item);
            live++;
        }
        // 纸够用就不重扫场景。缺纸时先把双厕刚补出的实物算进去。
        if (live < needed)
            Restock(needed);
    }

    // 只接受纸团正下方紧贴的餐桌桌面。架在别的物件上或正从桌边落下都不算。
    private static bool OnTable(Cloggable tag)
    {
        if (!tag.TryGetComponent<Collider>(out var hit) || !hit.enabled)
            return false;
        var bounds = hit.bounds;
        // 白模桌面的实体碰撞体在 Ignore Raycast 层。查支撑时包含它，仍按原桌的名字认桌面。
        if (!Physics.Raycast(bounds.center, Vector3.down, out var surface, bounds.extents.y + 2f * Physics.defaultContactOffset,
            ~0, QueryTriggerInteraction.Ignore) || surface.normal.y < .9f)
            return false;
        for (var node = surface.collider.transform; node; node = node.parent)
            if (node.name is string name && (name.StartsWith("table_round", System.StringComparison.Ordinal) ||
                name.StartsWith("table_rectangular", System.StringComparison.Ordinal) ||
                name.StartsWith("table_high", System.StringComparison.Ordinal)))
                return true;
        return false;
    }

    private static bool Open => (Plugin.Active || LocalView.InMatch) && ServiceTask.Revealed(Goal) &&
        !GameManager.instance.ChosenGoalsContains(ServiceTask.Relight) &&
        (Round.Active ? Status : ServiceTask.Status(Goal)) < Required;

    // 锁内保留点火提示，让 GoalLock 显示倒计时，避免按键回退成原版吹灭。
    internal static bool CanUse(RatController rat, Interactable target)
    {
        if (!target || !target.IsSpawned || !target.isActiveAndEnabled || !RatStatus.CanLocate(rat) ||
            !rat.CharacterController || !rat.CharacterController.enabled || Puppet.IsPropActor(rat) || !Open)
            return false;
        var held = rat.HeldObject;
        if (!PropPickup.Held(rat, held) || !held.isActiveAndEnabled)
            return false;
        return target switch
        {
            CandleInteractable candle => Item(held, "paper") && held.TryGetComponent<Cloggable>(out _) && Lit(candle),
            PickUpInteractable paper => Item(held, "lighter") && Ready(paper),
            _ => false
        };
    }

    // 打火机只点得着直接放在餐桌上的厕纸团。
    private static bool Ready(PickUpInteractable paper) => Item(paper, "paper") && !paper.HeldBy &&
        paper.OwnerClientId == NetworkManager.ServerClientId && paper.TryGetComponent<Cloggable>(out var tag) && OnTable(tag);

    // 客机第一次描边时还没找过火源。把搜打火机时看到的物品交给同一次描边找纸。
    private static bool Scanned(out PickUpInteractable[] items, System.Func<PickUpInteractable[]> pickups = null)
    {
        items = Sources.Count == 0 ? Scan(pickups: pickups) : null;
        return Sources.Count != 0;
    }

    internal static void CollectTargets(RatController rat, List<Component> output, System.Func<PickUpInteractable[]> pickups)
    {
        if (!Open || !Scanned(out var items, pickups))
            return;
        string held = rat.HeldObject ? rat.HeldObject.ItemId : null;
        int start = output.Count;
        foreach (var source in Sources)
            if (source is CandleInteractable candle && Lit(candle))
                output.Add(candle);
        bool lit = output.Count > start;
        if (lit && held == "paper")
            return;

        items ??= Scan(force: true, pickups: pickups);
        string tool = "paper";
        if (!lit)
        {
            // 全灭时先找纸。只要有纸能在桌上点着，就只描这些纸和打火机。
            foreach (var paper in items)
                if (paper && paper.isActiveAndEnabled && Ready(paper))
                {
                    tool = "lighter";
                    if (held != "paper")
                        output.Add(paper);
                }
            if (held == "lighter")
                return;
        }
        if (held == tool)
            return;
        if (tool == "paper" && PaperTask.Supply is { } rack)
            output.Add(rack);
        foreach (var item in items)
            if (TaskStep.LooseItem(item, tool) && item.NetworkManager == NetworkManager.Singleton &&
                (tool != "paper" || item.TryGetComponent<Cloggable>(out _)))
                output.Add(item);
    }

    // 有亮着的蜡烛就指蜡烛，全灭以后指打火机。
    internal static Component Nearest(Vector3 origin)
    {
        if (!Open || !Scanned(out _))
            return null;
        var candle = NearestCandle(origin);
        if (candle)
            return candle;
        // 侦察每帧都问。只定期补进迟到的打火机，位置和是否被叼走每次重看。
        Scan();
        return TaskStep.Loose("lighter", origin, Sources);
    }

    private static CandleInteractable NearestCandle(Vector3 origin)
    {
        CandleInteractable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var source in Sources)
        {
            if (source is not CandleInteractable candle || !HasFlame(candle))
                continue;
            float distance = (candle.transform.position - origin).sqrMagnitude;
            if (distance < best && TableCandles.HasCollider(candle))
                (nearest, best) = (candle, distance);
        }
        return nearest;
    }

    internal static void Receive(ulong sender, ulong actor, ulong target, ulong held)
    {
        if (_burning || !Plugin.Active || GoalLock.Until > 0 || Round.ControlledPlayer(sender) is not RatController rat ||
            rat.NetworkObjectId != actor || !rat.HeldObject || rat.HeldObject.NetworkObjectId != held ||
            !rat.NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(target, out var obj) || !obj)
            return;
        Interactable station = obj.GetComponentInChildren<CandleInteractable>();
        if (!station)
            station = obj.GetComponentInChildren<PickUpInteractable>();
        if (!station || station.NetworkObjectId != target || !CanUse(rat, station) || RatStatus.Interacting(rat))
            return;
        var point = station.transform.position;
        var eye = rat.FirstPersonCameraPosition;
        if (!ServiceGoals.InReach(rat, point) || !eye ||
            (rat.InFirstPersonVar.Value && Vector3.Dot(eye.forward, point - eye.position) < 0) ||
            (Physics.Linecast(eye.position, point, out var hit, rat.VisibilityCheckMask, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Interactable>() != station))
            return;
        var paper = station is PickUpInteractable loose ? loose : rat.HeldObject;
        int round = Round.Id;
        _burning = true;
        try
        {
            // 最后一团烧完后不再巡查。若刚又少了纸，要在松口前留够原版堵厕的份额。
            if (Status + 1 == Required && _stockToilet)
            {
                int needed = Needed(GameManager.instance);
                if (needed > 1 && (!ToiletSupply.Ensure(0) || !Restock(needed) || Round.Id != round || !Plugin.Active))
                    return;
            }
            // 原版松口会解除双方的持有关系并归还物权。销毁本身只隐藏物件，不能代替松口。
            if (station is CandleInteractable)
            {
                paper.Drop(rat);
                if (!paper || !paper.IsSpawned || rat.HeldObject || paper.HeldBy || !Plugin.Active || Round.Id != round)
                    return;
            }
            if (!paper.IsOwner)
                return;
            paper.DespawnServerRpc();
            if ((paper && paper.IsSpawned) || !Plugin.Active || Round.Id != round)
                return;
            Status++;
            if (Done)
                Last = rat;
            ServiceAlerts.Report(Goal, ServiceAlerts.Napkins, point, Done);
        }
        finally
        {
            _burning = false;
        }
    }

    internal static void Reset()
    {
        Sources.Clear();
        Paper.Clear();
        _stockToilet = null;
        Status = 0;
        Last = null;
        _nextSupply = _nextScan = 0;
        _burning = false;
    }
}
