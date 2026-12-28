using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// 只借原版落物判定和消耗。手塞会分别发送销毁和加数请求，不能用它接管未开放的主线。
internal sealed class ToiletPair
{
    private readonly ToiletGoal _goal = new();
    private readonly Collider[] _hits = new Collider[100];
    private readonly ClogToiletInteractable[] _bowls;
    private readonly Dictionary<ulong, PickUpInteractable> _paper = new();
    private readonly bool _main;
    private float _nextSupplyCheck;

    private ToiletPair(ClogToiletInteractable[] bowls, bool main)
    {
        _bowls = bowls;
        _main = main;
    }

    internal OvenProgress State => _goal.State;
    internal int Status => _goal.Status;
    internal PlayerController LastDropper { get; private set; }
    internal System.Action<ClogToiletInteractable> Delivered { get; set; }

    // 检查整局清单，连还没揭晓的任务也要避开。测试模式下原版两侧都能收纸。
    private static bool Conflict(GameManager game) =>
        !game || !game.IsServer || game.CurrentGameState.Value != GameState.InGame ||
        game.CurrentLevel.Id != LevelId.Restaurant || game.InTestModeVar.Value ||
        game.ChosenGoals == null || game.ChosenGoals.Count == 0 ||
        game.ChosenGoalsContains(GameGoal.ClogToiletMale) ||
        game.ChosenGoalsContains(GameGoal.ClogToiletFemale) ||
        game.ChosenGoalsContains(GameGoal.OverflowSinkToilet);

    private static bool Ready(ClogToiletInteractable bowl) =>
        bowl && bowl.isActiveAndEnabled && bowl.IsSpawned && bowl.IsOwner && bowl.ClogAmountVar.Value == 0 &&
        bowl.ClogCheckCollider && bowl.ClogCheckCollider.enabled && bowl.ClogCheckCollider.gameObject.activeInHierarchy;

    private static bool Usable(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat && item.ItemId == "paper";

    // 入池只查供给能力。抽中并确定保留这张卡后，才按附近现有纸团数补足缺额。
    internal static bool CanOffer() => Inspect(true, out int nearby) != null &&
        (nearby >= 2 * TaskProgress.PerToilet || ToiletSupply.CanSupply(nearby));

    internal static bool Prepare()
    {
        if (Inspect(true, out int nearby) == null)
            return false;
        int missing = 2 * TaskProgress.PerToilet - nearby;
        return ToiletSupply.Ensure(System.Math.Max(0, missing));
    }

    // 投纸课自行提供纸团。正式揭晓时保留搬远的纸，丢失的纸由 TryTick 按实际缺额补回。
    internal static ToiletPair Find(bool requireNearby)
    {
        var pair = Inspect(!requireNearby, out int nearby);
        return !requireNearby || ToiletGoal.Draw(false, nearby, false, null) ? pair : null;
    }

    private static ToiletPair Inspect(bool main, out int nearby)
    {
        nearby = 0;
        var game = GameManager.instance;
        if (Conflict(game))
            return null;
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        if (bowls.Length != 2 || !Ready(bowls[0]) || !Ready(bowls[1]) ||
            bowls[0].IsMaleToilet == bowls[1].IsMaleToilet)
            return null;

        var pair = new ToiletPair(bowls, main);
        pair.RegisterPaper(out nearby);
        return pair;
    }

    private int RegisterPaper(out int nearby)
    {
        int found = 0;
        nearby = 0;
        foreach (var tag in Object.FindObjectsByType<Cloggable>(FindObjectsSortMode.None))
        {
            // 原版检测盒从命中的碰撞体取同一物体上的纸团，纸架和装饰物不计。
            if (!tag.TryGetComponent<PickUpInteractable>(out var item) || !Usable(item) ||
                !tag.TryGetComponent<Collider>(out var hit) || !hit.enabled ||
                (_bowls[0].ClogCheckMask.value & _bowls[1].ClogCheckMask.value & (1 << hit.gameObject.layer)) == 0 ||
                !_paper.TryAdd(item.NetworkObjectId, item))
                continue;
            found++;
            if (Near(item, _bowls[0]) || Near(item, _bowls[1]))
                nearby++;
        }
        return found;
    }

    // 开局只计洗手间附近的供给。开局后搬远的纸团仍可交付。
    private static bool Near(PickUpInteractable item, ClogToiletInteractable bowl)
    {
        var delta = item.transform.position - bowl.ClogCheckCollider.bounds.center;
        delta.y = 0;
        return delta.sqrMagnitude <= 36f;
    }

    internal bool TryTick()
    {
        int needed = _goal.Remaining;
        if (needed == 0)
            return true;
        if (Conflict(GameManager.instance) || !Ready(_bowls[0]) || !Ready(_bowls[1]))
            return false;
        if (_main && (GoalLock.Until > 0 || !ServiceTask.Revealed(ServiceTask.Toilets)))
            return false;

        // 补给检查限频。只把确实离场的纸算作缺失，抱走或暂时隐藏的仍属于本局。
        bool check = _main && ServiceGoals.ScanDue(ref _nextSupplyCheck);
        foreach (var entry in _paper)
        {
            var item = entry.Value;
            if (!item || !item.IsSpawned || item.NetworkObjectId != entry.Key || _goal.Delivered(entry.Key))
                continue;
            if (check && Usable(item))
                ToiletSupply.ReturnLost(item);
            needed--;
            if (needed == 0 && !check)
                break;
        }
        if (needed > 0)
        {
            if (!check)
                return false;
            // 首次揭晓时暂不可见的纸可能已经归位。先认回已有纸团，再按缺额申请替补。
            needed -= RegisterPaper(out _);
            if (needed > 0 && !ToiletSupply.Recover(needed, _paper))
                return false;
        }

        foreach (var bowl in _bowls)
            if (_goal.Needs(bowl.IsMaleToilet))
                CheckDrops(bowl);
        return true;
    }

    private void CheckDrops(ClogToiletInteractable bowl)
    {
        int count = PhysicsExtensions.OverlapBoxNonAlloc(bowl.ClogCheckCollider, _hits, bowl.ClogCheckMask);
        for (int i = 0; i < count && _goal.Needs(bowl.IsMaleToilet); i++)
        {
            var hit = _hits[i];
            if (!hit || !hit.TryGetComponent<PickUpInteractable>(out var item) || !Usable(item) ||
                !item.IsOwner || item.HeldBy || !item.LastHeldBy || item.LastHeldBy is not RatController rat ||
                !_paper.TryGetValue(item.NetworkObjectId, out var original) || original != item)
                continue;
            if (Drop(bowl.IsMaleToilet, item))
            {
                LastDropper = rat;
                Delivered?.Invoke(bowl);
            }
        }
    }

    private bool Drop(bool male, PickUpInteractable item) =>
        _goal.TryDrop(male, item.NetworkObjectId, () =>
        {
            item.DespawnServerRpc();
            return !item || !item.IsSpawned;
        });
}
