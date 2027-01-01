using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal sealed partial class ServiceTask
{
    // 房主在抽签前、客机在 InitGoals 时各取一次。局中注销不改变原版已经缓存的对象。
    private static SortedDictionary<GameGoal, ServiceTask> _external = new();
    private static readonly string[] FireGroup = { "ratlab.fire" };
    private readonly TaskEntry _entry;
    private TaskLogic _logic;
    private int _slot;
    private int _original;
    private bool _failed, _checking, _nearestFailed;

    private ServiceTask(TaskEntry entry) : this(entry.Goal) => _entry = entry;

    internal static TaskEntry External(GameGoal goal) =>
        _external.TryGetValue(goal, out var card) ? card._entry : null;

    private static void SnapshotExternal()
    {
        var cards = new SortedDictionary<GameGoal, ServiceTask>();
        foreach (var entry in Tasks.All)
            cards.Add(entry.Goal, new ServiceTask(entry));
        _external = cards;
    }

    // 备用位也会揭晓。只比较明确声明的互斥组，不根据机关或物品猜测冲突。
    private static bool Conflicts(GameGoal candidate, GameGoal[] hand, int replaced = -1)
    {
        static IReadOnlyList<string> Groups(GameGoal goal) => goal is Relight or Napkins
            ? FireGroup : External(goal)?.ExclusiveGroups ?? Array.Empty<string>();

        var groups = Groups(candidate);
        if (groups.Count == 0)
            return false;
        for (int i = 0; i < hand.Length; i++)
        {
            if (i == replaced)
                continue;
            foreach (var group in Groups(hand[i]))
                if (groups.Contains(group, StringComparer.Ordinal))
                    return true;
        }
        return false;
    }

    private bool CanOfferExternal(GameManager game)
    {
        try
        {
            if (!_entry.Plugin || !_entry.Plugin.isActiveAndEnabled || !_entry.Enabled.Value)
                return false;
            if (!Panel.TaskSetMatches(_entry.Guid, _entry.Plugin.Info.Metadata.Version.ToString()))
            {
                Debug.Log($"[RatLab] Task {_entry.Id} skipped because the installed task sets do not match.");
                return false;
            }
            return _entry.CanOffer == null || _entry.CanOffer(game);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Report(nameof(_entry.CanOffer), error);
            return false;
        }
    }

    private static bool OfferExternal(GameManager game, GameGoal[] hand, List<int> slots, Action<GameGoal, bool, bool> offer)
    {
        var cards = _external;
        var previous = (GameGoal[])hand.Clone();
        foreach (var card in cards.Values)
        {
            bool available = !Conflicts(card.GameGoal, hand) && card.CanOfferExternal(game);
            if (cards != _external || !Round.Active)
                return false;
            offer(card.GameGoal, available, false);
        }

        // 只构造最终入选的规则。其他槽可能已占用旧任务的组，回退时再核对一次。
        for (int i = 0; i < hand.Length; i++)
        {
            if (!cards.TryGetValue(hand[i], out var card))
                continue;
            card._slot = slots[i];
            card._original = game.ChosenGoals[card._slot];
            try
            {
                card._logic = card._entry.Logic() ?? throw new InvalidOperationException("Task logic is null.");
                card._logic.IsLive = card.LiveExternal;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                card.Report(nameof(card._entry.Logic), error);
                hand[i] = Conflicts(previous[i], hand, i) ? (GameGoal)card._original : previous[i];
            }
            // 作者的回调可能同步结束对局。返回的实例还未被上一局的清理访问。
            if (cards != _external || !Round.Active)
            {
                card.EndExternal();
                return false;
            }
        }
        return true;
    }

    // 事件监听与轮询共用此条件。_checking 只防轮询重入，作者在 TryComplete 中仍可查询。
    private bool LiveExternal() => _logic != null && !_finished && !_failed && _goals != null &&
        Round.Active && _external.TryGetValue(GameGoal, out var current) && ReferenceEquals(current, this) &&
        GoalLock.Until == 0 && Revealed(GameGoal);

    private bool TryExternal(out PlayerController actor)
    {
        actor = null;
        _checking = true;
        try
        {
            return _logic.TryComplete(GameManager.instance, out actor) && LiveExternal();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _failed = true;
            Report(nameof(TaskLogic.TryComplete), error);
            return false;
        }
        finally
        {
            _checking = false;
        }
    }

    private static bool TickExternal()
    {
        var cards = _external;
        var game = GameManager.instance;
        foreach (var card in cards.Values)
        {
            if (card._logic == null || card._checking)
                continue;
            if (card.LiveExternal())
                card.Observe();
            if (cards != _external || !Round.Active)
                return false;

            // 世界牌也可能代为完成。以原版已扣星为准，仍保留缓存对象和完成者。
            if (!game.GoalCompleted(card.GameGoal))
            {
                if (!card._failed)
                    continue;
                // 不在原版遍历中修改清单。判定出错只还原本槽的原版任务，不扣星也不记分。
                var chosen = game.ChosenGoals;
                if (chosen != null && card._slot < chosen.Count && chosen[card._slot] == (int)card.GameGoal)
                    chosen[card._slot] = card._original;
            }
            card.EndExternal();
            if (cards != _external || !Round.Active)
                return false;
        }
        return true;
    }

    private Component NearestExternal(Vector3 origin)
    {
        if (_nearestFailed || _entry.Nearest == null)
            return null;
        try
        {
            return _entry.Nearest(origin);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _nearestFailed = true;
            Report(nameof(_entry.Nearest), error);
            return null;
        }
    }

    private static void ResetExternal()
    {
        if (_external.Count == 0)
            return;
        var cards = _external;
        _external = new();
        foreach (var card in cards.Values)
        {
            card._finished = false;
            card.CompletedBy = null;
            card.EndExternal();
        }
    }

    private void EndExternal()
    {
        var logic = _logic;
        if (logic == null)
            return;
        _logic = null;
        logic.IsLive = null;
        try
        {
            logic.Dispose();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Report(nameof(TaskLogic.Dispose), error);
        }
    }

    private void Report(string operation, Exception error) =>
        Debug.LogException(new InvalidOperationException($"[RatLab] Task {_entry.Id} failed in {operation}.", error));
}
