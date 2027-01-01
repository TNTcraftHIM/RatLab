using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// 只借原版落物判定和消耗。手塞会分别发送销毁和加数请求，不能用它接管未开放的主线。
internal sealed class ToiletPair
{
    private const int Needed = 2 * TaskProgress.PerToilet;
    private readonly ToiletGoal _goal = new();
    private readonly Collider[] _hits = new Collider[100];
    private readonly ClogToiletInteractable[] _bowls;
    private readonly Dictionary<ulong, PickUpInteractable> _paper = new();
    private readonly List<ulong> _lost = new();
    private readonly bool _main;
    private float _nextSupplyCheck;

    private ToiletPair(ClogToiletInteractable[] bowls, bool main)
    {
        _bowls = bowls;
        _main = main;
    }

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
    internal static bool CanOffer() => Inspect(true, out int nearby) != null && ToiletSupply.CanSupply(Needed - nearby);

    internal static bool Prepare()
    {
        if (Inspect(true, out int nearby) == null)
            return false;
        return ToiletSupply.Ensure(System.Math.Max(0, Needed - nearby));
    }

    // 投纸课自行提供纸团。正式揭晓时保留搬远的纸，丢失的纸由 TryTick 按实际缺额补回。
    internal static ToiletPair Find(bool requireNearby)
    {
        var pair = Inspect(!requireNearby, out int nearby);
        return requireNearby && nearby < Needed ? null : pair;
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
        foreach (var tag in Object.FindObjectsByType<Cloggable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // 揭晓前已被拿走或暂时隐藏的联网纸仍算存量。开局附近数量只认能实际投放的纸团。
            if (!tag.TryGetComponent<PickUpInteractable>(out var item) || !item.IsSpawned ||
                !item.HoldableByRat || item.ItemId != "paper" || _goal.Delivered(item.NetworkObjectId) ||
                !tag.TryGetComponent<Collider>(out var hit) ||
                (_bowls[0].ClogCheckMask.value & _bowls[1].ClogCheckMask.value & (1 << hit.gameObject.layer)) == 0 ||
                !_paper.TryAdd(item.NetworkObjectId, item))
                continue;
            found++;
            if (hit.enabled && item.isActiveAndEnabled && (Near(item, _bowls[0]) || Near(item, _bowls[1])))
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
        int remaining = _goal.Remaining;
        if (remaining == 0)
            return true;
        if (Conflict(GameManager.instance) || !Ready(_bowls[0]) || !Ready(_bowls[1]))
            return false;
        if (_main && (GoalLock.Until > 0 || !ServiceTask.Revealed(ServiceTask.Toilets)))
            return false;

        // 补给检查限频。只把确实离场的纸算作缺失，抱走或暂时隐藏的仍属于本局。
        if (!_main || ServiceGoals.ScanDue(ref _nextSupplyCheck))
        {
            int live = 0;
            _lost.Clear();
            foreach (var entry in _paper)
            {
                if (_goal.Delivered(entry.Key))
                    continue;
                var item = entry.Value;
                if (!item || !item.IsSpawned || item.NetworkObjectId != entry.Key)
                {
                    _lost.Add(entry.Key);
                    continue;
                }
                if (_main && Usable(item))
                    ToiletSupply.ReturnLost(item);
                live++;
            }
            foreach (ulong id in _lost)
                _paper.Remove(id);
            if (!_main && live < remaining)
                return false;
            // 先认回其他来源的纸团。暂时没有安全落点时，仍允许交付手边的纸。
            if (live < remaining)
            {
                live += RegisterPaper(out _);
                if (live < remaining)
                    ToiletSupply.Recover(remaining, live, _paper);
            }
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
                !item.IsOwner || item.HeldBy || !item.LastHeldBy || item.LastHeldBy is not RatController rat)
                continue;
            // 纸够用时不会重扫全场。双厕揭晓后抽出的新纸也能直接交付，仍按实物核对。
            if (_paper.TryGetValue(item.NetworkObjectId, out var original) ? original != item : !ToiletSupply.IsDispensed(item))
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
