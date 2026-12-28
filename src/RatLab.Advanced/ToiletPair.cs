using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// 只借原版落物判定和消耗。手塞会分别发送销毁和加数请求，不能用它接管未开放的主线。
internal sealed class ToiletPair
{
    private readonly ToiletGoal _goal = new();
    private readonly Collider[] _hits = new Collider[100];
    private readonly ClogToiletInteractable[] _bowls;
    private readonly Dictionary<ulong, PickUpInteractable> _paper;

    private ToiletPair(ClogToiletInteractable[] bowls, Dictionary<ulong, PickUpInteractable> paper)
    {
        _bowls = bowls;
        _paper = paper;
    }

    internal OvenProgress State => _goal.State;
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

    // 主线已由整局任务池抽取。只在入池时查附近供给，揭晓时纸团可能已经被搬远。
    internal static ToiletPair Find(bool requireNearby) => Draw(false, null, requireNearby);

    internal static ToiletPair Draw(bool ovensReady, System.Func<int, int> pick, bool requireNearby = true)
    {
        var game = GameManager.instance;
        if (Conflict(game))
            return null;
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        if (bowls.Length != 2 || !Ready(bowls[0]) || !Ready(bowls[1]) ||
            bowls[0].IsMaleToilet == bowls[1].IsMaleToilet)
            return null;

        int nearby = 0;
        var paper = new Dictionary<ulong, PickUpInteractable>();
        foreach (var tag in Object.FindObjectsByType<Cloggable>(FindObjectsSortMode.None))
        {
            // 原版检测盒从命中的碰撞体取同一物体上的纸团，纸架和装饰物不计。
            if (!tag.TryGetComponent<PickUpInteractable>(out var item) || !Usable(item) ||
                !tag.TryGetComponent<Collider>(out var hit) || !hit.enabled ||
                (bowls[0].ClogCheckMask.value & bowls[1].ClogCheckMask.value & (1 << hit.gameObject.layer)) == 0 ||
                !paper.TryAdd(item.NetworkObjectId, item))
                continue;
            if (!requireNearby || Near(item, bowls[0]) || Near(item, bowls[1]))
                nearby++;
        }
        return ToiletGoal.Draw(false, nearby, ovensReady, pick)
            ? new ToiletPair(bowls, paper) : null;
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

        foreach (var entry in _paper)
        {
            if (Usable(entry.Value) && entry.Value.NetworkObjectId == entry.Key)
                needed--;
            if (needed == 0)
                break;
        }
        if (needed > 0)
            return false;

        foreach (var bowl in _bowls)
            if (_goal.Needs(bowl.IsMaleToilet))
                CheckDrops(bowl);
        return true;
    }

    private void CheckDrops(ClogToiletInteractable bowl)
    {
        int count = PhysicsExtensions.OverlapBoxNonAlloc(bowl.ClogCheckCollider, _hits, bowl.ClogCheckMask);
        for (int i = 0; i < count; i++)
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
                break;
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
